using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Xml.Linq;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The keyboard map: what the list prints, what the key does and what the texts say about it.</summary>
public sealed class KeyMapTests
{
    [Fact]
    public Task ThePreviewPaneHasOneKey() => RuntimeComponentProcess.Run(nameof(PreviewPaneKeyScenario), 120000);

    [Fact]
    public void ThePreviewPaneHasOneNameInEveryLanguage()
    {
        var wrong = new List<string>();
        foreach (var (language, words) in KeyTexts.Languages())
        {
            string name = words["Str_Ks_DetailsPane"];
            foreach (string place in new[] { "Bottom", "Right", "Off" })
            {
                string label = words["Str_Layout_Details" + place];
                if (label.IndexOf(name, StringComparison.OrdinalIgnoreCase) < 0) wrong.Add(language + ": " + label);
                if (words["Str_TT_Details" + place] != label + " (Alt+P)") wrong.Add(language + ": " + words["Str_TT_Details" + place]);
            }
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public Task ToolsSitBesideTheKeyTheyBelongTo() => RuntimeComponentProcess.Run(nameof(ToolKeysScenario), 120000);

    [Fact]
    public void TooltipsNameTheToolKeysInEveryLanguage()
    {
        var wrong = new List<string>();
        foreach (var (language, words) in KeyTexts.Languages())
        {
            foreach (var (label, end) in new[] { ("Str_TT_Performance", "+F9)"), ("Str_TT_Storage", "+F3)") })
                if (!words[label].EndsWith(end)) wrong.Add(language + ": " + words[label]);
            foreach (string label in new[] { "Str_TT_Theme", "Str_TT_Language" })
                if (words[label].Contains("(") || words[label] != words[label].Trim()) wrong.Add(language + ": " + words[label]);
        }
        Assert.Empty(wrong);
    }

    [Fact]
    public Task CtrlAltArrowsGoToThePaneOnThatSide() => RuntimeComponentProcess.Run(nameof(PaneKeysScenario), 120000);
}

/// <summary>The words of every language, read from the files.</summary>
internal static class KeyTexts
{
    internal static IEnumerable<(string Language, Dictionary<string, string> Words)> Languages()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var files = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml");
        Assert.Equal(28, files.Length);
        return files.Select(file => (Path.GetFileNameWithoutExtension(file),
            XDocument.Load(file).Root!.Elements().ToDictionary(e => (string)e.Attribute(x + "Key")!, e => e.Value)));
    }

    internal static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
        throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
    }
}

/// <summary>Presses keys on a window that is never shown. Nothing in it has the keyboard, so what needs a focused list, shell or
/// document is tested in a real window.</summary>
internal sealed class KeyPresses(MainWindow window)
{
    [DllImport("user32.dll")] private static extern bool GetKeyboardState(byte[] state);
    [DllImport("user32.dll")] private static extern bool SetKeyboardState(byte[] state);

    internal const ModifierKeys Ctrl = ModifierKeys.Control, Shift = ModifierKeys.Shift, Alt = ModifierKeys.Alt;

    /// <summary>True when the window used the key. Alt chords and F10 arrive the way Windows sends them.</summary>
    internal bool Press(Key key, ModifierKeys held = ModifierKeys.None)
    {
        var original = new byte[256];
        Assert.True(GetKeyboardState(original));
        try
        {
            var state = new byte[256];
            if ((held & Ctrl) != 0) state[0x11] = state[0xA2] = 0x80;
            if ((held & Shift) != 0) state[0x10] = state[0xA0] = 0x80;
            if ((held & Alt) != 0) state[0x12] = state[0xA4] = 0x80;
            for (int attempt = 0; attempt < 5; attempt++)
            {
                Assert.True(SetKeyboardState(state));
                if (Keyboard.Modifiers == held) break;
            }
            Assert.Equal(held, Keyboard.Modifiers);
            var press = Make(key);
            if ((held & Alt) != 0 || key == Key.F10)
                typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(press, null);
            window.RaiseEvent(press);
            return press.Handled;
        }
        finally { Assert.True(SetKeyboardState(original)); }
    }

    internal static KeyEventArgs Make(Key key)
        => new(Keyboard.PrimaryDevice, new NoWindow(), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };

    /// <summary>What the shortcuts list prints for a label, one entry per row.</summary>
    internal static string[] Listed(string label)
    {
        var rows = (IEnumerable)typeof(MainWindow).GetField("KsAll", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
        return rows.Cast<object>().Where(row => (string)Part(row, "Label") == label && ((string)Part(row, "Keys")).Length > 0)
            .Select(row => Part(row, "Scope") + " " + Part(row, "Keys")).ToArray();
    }

    private static object Part(object row, string name) => row.GetType().GetProperty(name)?.GetValue(row) ?? row.GetType().GetField(name)!.GetValue(row)!;

    // A key has to come from somewhere.
    private sealed class NoWindow : PresentationSource
    {
        public override Visual? RootVisual { get; set; }
        public override bool IsDisposed => false;
        protected override CompositionTarget? GetCompositionTargetCore() => null;
    }
}

public static class ToolKeysScenario
{
    // The list comes first: with an old key still in place, pressing it here could ask for an administrator.
    public static void Run()
    {
        using var shell = new RailWindow([]);
        var keys = new KeyPresses(shell.Window);
        var pane = shell.Window.Pane;

        foreach (var (label, listed) in new[]
                 {
                     ("Str_Ks_Performance", "Global Shift+F9"), ("Str_Ks_Storage", "Global Shift+F3"), ("Str_Ks_StorageAdmin", "Global Ctrl+Shift+F3"),
                     ("Str_Menu_AnalyzeStorage", "Files Shift+F3"), ("Str_Ks_ShellAdmin", "Global Ctrl+F8"),
                 })
            Assert.Equal([listed], KeyPresses.Listed(label));
        // Looks and files you choose once are in the menus, without a key.
        foreach (string menuOnly in new[] { "Str_Ks_Theme", "Str_Ks_Language", "Str_Layout_TabsTop", "Str_Layout_TabsBottom", "Str_Prof_Edit" })
            Assert.Empty(KeyPresses.Listed(menuOnly));

        var card = new System.Windows.Controls.ContextMenu();
        shell.Window.FillSystemToolsCard(card, admin: false);
        Assert.Equal("Shift+F9", Shown(card, "performance"));
        Assert.Equal("Shift+F3", Shown(card, "storage"));
        shell.Window.FillSystemToolsCard(card, admin: true);
        Assert.Equal("Ctrl+Shift+F3", Shown(card, "storageadmin"));

        Assert.True(keys.Press(Key.F9, KeyPresses.Shift));
        Assert.True(pane.Active.IsPerformanceMonitor);
        Assert.True(keys.Press(Key.F3, KeyPresses.Shift));
        Assert.True(pane.Active.IsStorageAnalyzer);
        int tabs = pane.Tabs.Count;

        foreach (var (key, held) in new[]
                 {
                     (Key.F11, KeyPresses.Shift), (Key.F4, KeyPresses.Shift), (Key.F4, KeyPresses.Ctrl | KeyPresses.Shift),
                     (Key.OemTilde, KeyPresses.Ctrl | KeyPresses.Alt), (Key.OemTilde, KeyPresses.Ctrl | KeyPresses.Shift),
                     (Key.OemTilde, KeyPresses.Ctrl | KeyPresses.Alt | KeyPresses.Shift), (Key.W, KeyPresses.Ctrl | KeyPresses.Shift),
                     (Key.OemComma, KeyPresses.Ctrl | KeyPresses.Alt), (Key.T, KeyPresses.Alt), (Key.L, KeyPresses.Alt),
                     (Key.Down, KeyPresses.Alt | KeyPresses.Shift), (Key.Up, KeyPresses.Alt | KeyPresses.Shift),
                 })
            Assert.False(keys.Press(key, held), held + " " + key);
        Assert.Equal(tabs, pane.Tabs.Count);
        Assert.False(shell.Window.TabsAtBottom);
    }

    private static string Shown(System.Windows.Controls.ContextMenu card, string id)
        => System.Windows.Automation.AutomationProperties.GetAcceleratorKey(KillerShell.Controls.CardMenus.TileButton(card, id)!);
}

public static class PaneKeysScenario
{
    private const ModifierKeys CtrlAlt = KeyPresses.Ctrl | KeyPresses.Alt;

    // The list comes first: pressing an old key here would start a shell.
    public static void Run()
    {
        using var shell = new RailWindow([]);
        var window = shell.Window;
        var keys = new KeyPresses(window);

        foreach (var (label, listed) in new[]
                 {
                     ("Str_Ks_SplitShell", "Global Alt+F8"), ("Str_Ks_GoPaneSide", "Global Ctrl+Alt+Arrows"),
                     ("Str_Ks_MoveTabSide", "Global Ctrl+Alt+Shift+Arrows"), ("Str_Ks_SplitPane", "Global Ctrl+Shift+P"),
                 })
            Assert.Equal([listed], KeyPresses.Listed(label));
        foreach (string menuOnly in new[] { "Str_Layout_LeftRight", "Str_Layout_TopBottom" }) Assert.Empty(KeyPresses.Listed(menuOnly));
        foreach (var gone in new[] { Key.F, Key.T }) Assert.False(keys.Press(gone, CtrlAlt), gone.ToString());

        shell.Room = new Size(1600, 900);
        shell.Settle(300);
        var first = window.Pane;
        Assert.True(keys.Press(Key.P, KeyPresses.Ctrl | KeyPresses.Shift));
        shell.Settle(600);
        var second = window.Pane;
        Assert.NotSame(first, second);

        Go(Key.Left, first);
        Go(Key.Left, first);   // nothing further that way
        Go(Key.Up, first);
        Go(Key.Right, second);
        Assert.Equal(2, window.PaneHost.Tree.Count);

        // A mirrored window goes by what is on screen.
        window.FlowDirection = FlowDirection.RightToLeft;
        shell.Settle(300);
        Go(Key.Right, first);
        Go(Key.Left, second);
        window.FlowDirection = FlowDirection.LeftToRight;

        // A focused document keeps block selection and "find previous", and gives up the rest.
        Assert.False(ToWindow(Key.Left, KeyPresses.Alt | KeyPresses.Shift));
        Assert.False(ToWindow(Key.F3, KeyPresses.Shift));
        Assert.True(ToWindow(Key.Left, CtrlAlt | KeyPresses.Shift));
        Assert.True(ToWindow(Key.Left, CtrlAlt));
        Assert.True(ToWindow(Key.P, KeyPresses.Ctrl | KeyPresses.Shift));
        Assert.False(ToWindow(Key.P, KeyPresses.Ctrl));
        Assert.True(ToWindow(Key.F8, KeyPresses.Alt));
        static bool ToWindow(Key key, ModifierKeys held) => MainWindow.IsEditorChord(KeyPresses.Make(key),
            (held & KeyPresses.Ctrl) != 0, (held & KeyPresses.Shift) != 0, (held & KeyPresses.Alt) != 0);

        // The menu of a pane's bar turns the panes, which had a key before.
        var menu = (System.Windows.Controls.ContextMenu)first.ScopeBar.FindResource("BarMenu");
        Turn("stacked");
        Go(Key.Up, first);
        Go(Key.Down, second);
        Turn("sidebyside");
        Go(Key.Left, first);
        Assert.Equal(2, window.PaneHost.Tree.Count);

        void Go(Key key, FilePane to, [System.Runtime.CompilerServices.CallerLineNumber] int line = 0)
        {
            Assert.True(keys.Press(key, CtrlAlt), "line " + line);
            Assert.True(ReferenceEquals(to, window.Pane), $"line {line}: {key} went to slot {window.Pane.Slot}");
        }

        void Turn(string tile)
        {
            menu.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.ContextMenu.OpenedEvent));
            KillerShell.Controls.CardMenus.TileButton(menu, tile)!.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            shell.Settle(600);
        }
    }
}

public static class PreviewPaneKeyScenario
{
    public static void Run()
    {
        using var shell = new RailWindow([]);
        var keys = new KeyPresses(shell.Window);
        var pane = shell.Window.Pane;

        Assert.False(pane.DetailsPaneOpen);
        foreach (var key in new[] { Key.D0, Key.NumPad0 }) Assert.False(keys.Press(key, KeyPresses.Ctrl | KeyPresses.Alt));
        foreach (var key in new[] { Key.Down, Key.Right })
        {
            keys.Press(key, KeyPresses.Ctrl | KeyPresses.Alt);
            Assert.False(pane.DetailsPaneOpen);
        }
        Assert.True(keys.Press(Key.P, KeyPresses.Alt));
        Assert.True(pane.DetailsPaneOpen);

        Assert.Equal(["Global Alt+P"], KeyPresses.Listed("Str_Ks_DetailsPane"));
        foreach (string gone in new[] { "Str_Layout_DetailsBottom", "Str_Layout_DetailsRight", "Str_Layout_DetailsOff" })
            Assert.Empty(KeyPresses.Listed(gone));
    }
}
