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
            var press = new KeyEventArgs(Keyboard.PrimaryDevice, new NoWindow(), Environment.TickCount, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
            if ((held & Alt) != 0 || key == Key.F10)
                typeof(KeyEventArgs).GetMethod("MarkSystem", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(press, null);
            window.RaiseEvent(press);
            return press.Handled;
        }
        finally { Assert.True(SetKeyboardState(original)); }
    }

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
