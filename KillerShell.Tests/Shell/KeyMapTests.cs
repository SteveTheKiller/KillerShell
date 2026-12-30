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

    [Fact]
    public Task FileTabsHaveTheirOwnKeys() => RuntimeComponentProcess.Run(nameof(FileKeysScenario), 120000);

    [Fact]
    public Task CtrlShiftTReopensTheLastClosedTab() => RuntimeComponentProcess.Run(nameof(ReopenTabScenario), 120000);

    [Fact]
    public void TheFolderTooltipNamesItsNewKeyInEveryLanguage()
        => Assert.Empty(KeyTexts.Languages().Where(it => !it.Words["Str_TT_TermFolder"].EndsWith("+K)")).Select(it => it.Language));

    [Fact]
    public void TooltipsNameTheSearchAndExportKeysInEveryLanguage()
    {
        var wrong = new List<string>();
        foreach (var (language, words) in KeyTexts.Languages())
        {
            string control = words["Str_TT_TermClear"].Contains("(Strg+") ? "Strg" : "Ctrl";
            if (!words["Str_TT_SearchPanel"].EndsWith("(" + control + "+E)")) wrong.Add(language + ": " + words["Str_TT_SearchPanel"]);
            string export = words["Str_Btn_Export"];
            if (export.Contains("Alt") || !export.Contains("(" + control + "+S)") || !export.Contains("CSV")) wrong.Add(language + ": " + export);
        }
        Assert.Empty(wrong);
    }
}

/// <summary>The words of every language, read from the files.</summary>
internal static class KeyTexts
{
    internal static IEnumerable<(string Language, Dictionary<string, string> Words)> Languages()
    {
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        var files = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml");
        Assert.Equal(30, files.Length);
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

public static class ReopenTabScenario
{
    private const ModifierKeys CtrlShift = KeyPresses.Ctrl | KeyPresses.Shift;

    public static void Run()
    {
        using var shell = new RailWindow([]);
        var window = shell.Window;
        var keys = new KeyPresses(window);
        var tabs = window.Pane.Tabs;

        Assert.Equal(["Global Ctrl+Shift+T"], KeyPresses.Listed("Str_Ks_ReopenTab"));
        Assert.Equal(["Global Ctrl+Shift+K"], KeyPresses.Listed("Str_Term_OpenFolder"));

        // With nothing closed yet the key does nothing.
        Assert.True(keys.Press(Key.T, CtrlShift));
        Assert.Single(tabs);

        // Two folder tabs and a search, closed in that order, come back in the opposite one.
        Folder(@"C:\Music");
        Folder(@"C:\Photos");
        Folder(@"C:\Work");
        var search = window.Pane.Active;
        search.IsBrowsing = false;
        search.Groups[0].Terms[0].Pattern = "invoice";
        search.HasSearch = true;
        Assert.Equal(4, tabs.Count);
        Close(tabs[1]);
        Close(tabs[1]);
        Close(search);
        Assert.Single(tabs);

        Reopen(2);
        Assert.False(window.Pane.Active.IsBrowsing);
        Assert.Equal("invoice", window.Pane.Active.Groups[0].Terms[0].Pattern);
        Reopen(3);
        Assert.Equal(@"C:\Photos", window.Pane.Active.CurrentFolder);
        Assert.True(window.Pane.Active.IsBrowsing);
        Reopen(4);
        Assert.Equal(@"C:\Music", window.Pane.Active.CurrentFolder);
        Reopen(4);   // nothing left

        // A tool comes back too. A tab that went to another window did not close, so it doesn't.
        Assert.True(keys.Press(Key.F3, KeyPresses.Shift));
        Assert.True(window.Pane.Active.IsStorageAnalyzer);
        Close(window.Pane.Active);
        Assert.DoesNotContain(tabs, tab => tab.IsStorageAnalyzer);
        window.CloseTab(tabs[3], moved: true);
        shell.Settle(600);
        Assert.Equal(3, tabs.Count);
        Reopen(4);
        Assert.True(window.Pane.Active.IsStorageAnalyzer);
        Reopen(4);

        // A document opens again from its file, and one whose file is gone is passed over.
        string file = System.IO.Path.GetTempFileName();
        MainWindow.DemoMode = false;
        try
        {
            window.OpenForEditing(file);
            shell.Settle(300);
            Assert.Equal(file, window.Pane.Active.Editor?.FilePath);
            Close(window.Pane.Active);
            Reopen(5);
            Assert.Equal(file, window.Pane.Active.Editor?.FilePath);
            Close(window.Pane.Active);
            System.IO.File.Delete(file);
            Reopen(4);
        }
        finally
        {
            MainWindow.DemoMode = true;
            System.IO.File.Delete(file);
        }

        void Folder(string path)
        {
            Assert.True(keys.Press(Key.T, KeyPresses.Ctrl));
            window.Pane.Active.CurrentFolder = path;
            window.Pane.Active.IsBrowsing = true;
        }
        void Close(KillerShell.Models.SearchTab tab)
        {
            window.CloseTab(tab);
            shell.Settle(600);
            Assert.DoesNotContain(tab, tabs);
        }
        void Reopen(int count)
        {
            Assert.True(keys.Press(Key.T, CtrlShift));
            shell.Settle(300);
            Assert.Equal(count, tabs.Count);
        }
    }
}

public static class FileKeysScenario
{
    public static void Run()
    {
        using var shell = new RailWindow([]);
        var window = shell.Window;
        var keys = new KeyPresses(window);

        foreach (var (label, listed) in new[]
                 {
                     ("Str_Ks_ExportHtml", "Files Ctrl+S"), ("Str_Ks_ExportCsv", "Files Ctrl+Shift+S"), ("Str_Ks_SearchPanel", "Global Ctrl+E"),
                     ("Str_Ks_AddFilter", "Files Alt+F"), ("Str_Ks_CaseSensitive", "Files Alt+C"),
                     ("Str_Ks_ExpandAll", "Files Ctrl+Right"), ("Str_Ks_CollapseAll", "Files Ctrl+Left"),
                     ("Str_Ks_UndoFiles", "Files Ctrl+Z"), ("Str_Ks_RedoFiles", "Files Ctrl+Y"),
                     ("Str_Menu_OpenInNewTab", "Files Ctrl+Enter"), ("Str_Ks_OpenShift", "Files Shift+Enter"),
                     ("Str_Ks_FindNextPrevious", "Editor F3 / Shift+F3"), ("Str_Ks_DeleteLine", "Editor Ctrl+D"),
                     ("Str_Ks_IndentLines", "Editor Ctrl+I"), ("Str_Ks_BlockSelect", "Editor Alt+Shift+Arrows"),
                     ("Str_Term_Paste", "Terminal Ctrl+Shift+V / Ctrl+V / Shift+Insert"),
                 })
            Assert.Equal([listed], KeyPresses.Listed(label));

        // Ctrl+S and Ctrl+Shift+S save the results. With none there is nothing to ask about.
        // A window that is never shown has not gone to its first folder, so the tab is put in one.
        var tab = window.Pane.Active;
        tab.CurrentFolder = System.IO.Path.GetTempPath();
        tab.IsBrowsing = true;
        tab.Results.Clear();
        foreach (var held in new[] { KeyPresses.Ctrl, KeyPresses.Ctrl | KeyPresses.Shift })
        {
            tab.StatusKey = "";
            Assert.True(keys.Press(Key.S, held));
            Assert.Equal("Str_Status_NothingExport", tab.StatusKey);
        }
        foreach (var held in new[] { KeyPresses.Ctrl | KeyPresses.Alt, KeyPresses.Ctrl | KeyPresses.Alt | KeyPresses.Shift }) Assert.False(keys.Press(Key.E, held));

        int filters = tab.Filters.Count;
        Assert.False(keys.Press(Key.F7, KeyPresses.Shift));
        Assert.True(keys.Press(Key.F, KeyPresses.Alt));
        Assert.Equal(filters + 1, tab.Filters.Count);
        bool matching = window.CaseSensitiveCheck.IsChecked == true;
        Assert.True(keys.Press(Key.C, KeyPresses.Alt));
        Assert.Equal(!matching, window.CaseSensitiveCheck.IsChecked == true);

        // In a folder Ctrl+arrow moves without selecting, as in Explorer. In a search it opens and closes every result.
        Assert.False(keys.Press(Key.Right, KeyPresses.Ctrl));
        tab.IsBrowsing = false;
        Assert.True(keys.Press(Key.Right, KeyPresses.Ctrl));
        tab.IsBrowsing = true;

        foreach (var key in new[] { Key.Z, Key.Y }) Assert.True(keys.Press(key, KeyPresses.Ctrl));

        // Ctrl+Enter opens a folder in a new tab, and leaves this one where it is.
        var folder = new KillerShell.Models.SearchResult { FileName = "Music", FilePath = @"C:\Music", IsDirectory = true };
        tab.Results.Add(folder);
        window.Pane.ResultsList.SelectedItem = folder;
        Assert.Same(folder, window.Pane.ResultsList.SelectedItem);
        int tabs = window.Pane.Tabs.Count;
        window.MenuOpenNewTab_Click(window, new RoutedEventArgs());
        Assert.Equal(tabs + 1, window.Pane.Tabs.Count);
        Assert.NotSame(tab, window.Pane.Active);
        tab = window.Pane.Active;
        tab.CurrentFolder = System.IO.Path.GetTempPath();
        tab.IsBrowsing = true;

        // With nothing selected F3 searches the folder itself.
        tab.StatusKey = "";
        Assert.True(keys.Press(Key.F3));
        Assert.Equal(tab.CurrentFolder, tab.RootPath);
        Assert.Equal("on", window.SearchPanelBtn.Tag);

        // Esc has nothing left to close, and leaves the window alone.
        bool closing = false;
        window.Closing += (_, _) => closing = true;
        keys.Press(Key.Escape);
        keys.Press(Key.Escape);
        Assert.False(closing);

        // Another kind of tab keeps these keys for itself.
        Assert.True(keys.Press(Key.F3, KeyPresses.Shift));
        Assert.True(window.Pane.Active.IsStorageAnalyzer);
        foreach (var (key, held) in new[]
                 {
                     (Key.S, KeyPresses.Ctrl), (Key.S, KeyPresses.Ctrl | KeyPresses.Shift), (Key.Z, KeyPresses.Ctrl), (Key.Y, KeyPresses.Ctrl),
                     (Key.F, KeyPresses.Alt), (Key.C, KeyPresses.Alt), (Key.Right, KeyPresses.Ctrl), (Key.Left, KeyPresses.Ctrl),
                 })
            Assert.False(keys.Press(key, held), held + " " + key);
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
