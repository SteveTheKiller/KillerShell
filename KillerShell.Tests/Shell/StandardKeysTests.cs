using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Models;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The function keys do what they do everywhere else in Windows, and the tools sit on Shift.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class StandardKeysTests
{
    [Fact]
    public Task FunctionKeysMeanWhatTheyMeanInWindows()
        => RuntimeComponentProcess.Run(nameof(StandardKeysScenario), 90000);

    [Fact]
    public Task TheKeysEveryKillerAppHasWorkHereToo() => RuntimeComponentProcess.Run(nameof(SharedKeysScenario), 90000);
}

public static class SharedKeysScenario
{
    private const ModifierKeys Ctrl = ModifierKeys.Control, Shift = ModifierKeys.Shift, Alt = ModifierKeys.Alt;

    public static void Run()
    {
        foreach (var (label, listed) in new[]
                 {
                     ("Str_Ks_Theme", new[] { "Global Alt+Shift+K" }), ("Str_Ks_Language", ["Global Alt+Shift+J"]),
                     ("Str_KS_ReleaseNotes", ["Global Shift+F12"]), ("Str_Tray_Exit", ["Global Ctrl+Q"]),
                     ("Str_Ks_RedoFiles", ["Files Ctrl+Y / Ctrl+Shift+Z"]), ("Str_Ed_Redo", ["Editor Ctrl+Y / Ctrl+Shift+Z"]),
                 })
            Assert.Equal(listed, KeyPresses.Listed(label));

        System.Runtime.CompilerServices.RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // the tests start a plain application
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = window.Pane;
        ShellWindowFixture.PumpUntil(() => pane.Active.IsBrowsing);
        pane.ResultsList.Focus();
        Open(window);
        Assert.True(PaneKeyboardScenario.Raise(window, Key.Z, Ctrl | Shift).Handled);

        // The tooltips name the keys, and a screen reader still hears the plain name.
        foreach (var (name, key, says) in new[] { ("ThemeButton", "K", "Theme"), ("LangButton", "J", "Language") })
        {
            var button = (Button)window.FindName(name);
            string tip = new System.Windows.Documents.TextRange(((TextBlock)button.ToolTip).ContentStart, ((TextBlock)button.ToolTip).ContentEnd).Text;
            Assert.Equal((says + "  (Alt+Shift+" + key + ")", says), (tip, System.Windows.Automation.AutomationProperties.GetName(button)));
        }

        // Ctrl+Shift+Z does in a box and in a document what Ctrl+Y does.
        PaneKeyboardScenario.Raise(window, Key.F4, ModifierKeys.None);
        ShellWindowFixture.PumpUntil(() => pane.AddressBox.IsVisible);
        pane.RecentsMenu.IsOpen = false;
        pane.AddressBox.SelectAll();
        pane.AddressBox.SelectedText = "typed";
        Assert.True(pane.AddressBox.Undo());
        Assert.NotEqual("typed", pane.AddressBox.Text);
        Redo(pane.AddressBox);
        Assert.Equal("typed", pane.AddressBox.Text);

        ShellWindowFixture.Click(window, "NewDocRailBtn");
        var editor = pane.Active.Editor!;
        editor.Document.Insert(0, "typed");
        editor.Undo();
        Assert.Equal("", editor.Text);
        editor.TextArea.Focus();
        Assert.False(PaneKeyboardScenario.Raise(editor.TextArea, Key.Z, Ctrl | Shift).Handled, "The window took the document's redo.");
        Redo(editor.TextArea);
        Assert.Equal("typed", editor.Text);
        editor.IsModified = false;
        Open(editor.TextArea);

        // A focused shell keeps Ctrl+Q and Ctrl+Shift+Z for the program in it.
        var shell = new SearchTab("Terminal") { Term = new TerminalControl(TerminalSkin.Default) };
        pane.Tabs.Add(shell);
        typeof(MainWindow).GetMethod("SwitchToTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(window, [shell]);
        shell.Term!.Focus();
        ShellWindowFixture.PumpUntil(() => shell.Term!.IsKeyboardFocusWithin);
        Open(shell.Term!);
        shell.Term!.Focus();
        ShellWindowFixture.PumpUntil(() => shell.Term!.IsKeyboardFocusWithin);
        bool closing = false;
        window.Closing += (_, _) => closing = true;
        PaneKeyboardScenario.Raise(shell.Term!, Key.Q, Ctrl);
        PaneKeyboardScenario.Raise(shell.Term!, Key.Z, Ctrl | Shift);
        ShellWindowFixture.PumpUntil(() => true);
        Assert.True(window.IsVisible && window.IsEnabled && !closing, "Ctrl+Q in a shell closed KillerShell.");

        // So the keyboard map doesn't promise Exit on a terminal's tab.
        PaneKeyboardScenario.Raise(shell.Term!, Key.F1, ModifierKeys.None);
        ShellWindowFixture.Click(window, "KsViewKeyboardBtn");
        PaneKeyboardScenario.Raise(window, Key.LeftCtrl, Ctrl);
        var lit = ((System.Collections.IDictionary)GpuAttributionScenario.Field(window, "_kbLit")).Keys.Cast<string>().ToArray();
        Assert.Contains("W", lit);
        Assert.DoesNotContain("Q", lit);

        // The theme menu, the language menu and the release notes, from wherever the keyboard is.
        void Open(UIElement from)
        {
            foreach (var (key, menu) in new[] { (Key.K, window.ThemeFlyout), (Key.J, window.LangMenu) })
            {
                Assert.True(PaneKeyboardScenario.Raise(from, key, Alt | Shift).Handled, from.GetType().Name + " " + key);
                Assert.True(menu.IsOpen, from.GetType().Name + " " + key);
                menu.IsOpen = false;
                ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
            }
            var opened = new System.Collections.Generic.List<string>();
            var browser = KillerShell.Services.WebLink.Start;
            KillerShell.Services.WebLink.Start = opened.Add;
            try { Assert.True(PaneKeyboardScenario.Raise(from, Key.F12, Shift).Handled); }
            finally { KillerShell.Services.WebLink.Start = browser; }
            Assert.Contains("/releases/", Assert.Single(opened));
            Assert.NotEqual(Visibility.Visible, window.AboutOverlay.Visibility);
        }

        static void Redo(UIElement box)
            => Assert.True(ReviewKeys.Raise(box, Key.Z, Keyboard.KeyDownEvent, ReviewKeys.Control, ReviewKeys.LeftControl, ReviewKeys.Shift, ReviewKeys.LeftShift).Handled);
    }
}

public static class StandardKeysScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = window.Pane;
        ShellWindowFixture.PumpUntil(() => pane.Active.IsBrowsing);
        window.RecordRecent(fixture.Root);

        // F4: the address box, with the recent folders dropped under it. Escape leaves the box to type in.
        pane.ResultsList.Focus();
        Assert.True(Press(Key.F4));
        ShellWindowFixture.PumpUntil(() => pane.RecentsMenu.IsOpen);
        Assert.True(pane.AddressBox.IsVisible);
        Assert.Contains(pane.RecentsMenu.Items.OfType<MenuItem>(), item => fixture.Root.Equals(item.ToolTip));
        RightToLeftWindowScenario.Capture(window, "f4-address-box");
        Views.Save(pane.RecentsMenu, "f4-recent-folders");
        pane.RecentsMenu.IsOpen = false;
        ShellWindowFixture.PumpUntil(() => pane.AddressBox.IsKeyboardFocusWithin);

        // Choosing a recent folder goes there and puts the box away.
        Press(Key.F4);
        ShellWindowFixture.PumpUntil(() => pane.RecentsMenu.IsOpen);
        pane.RecentsMenu.Items.OfType<MenuItem>().First(item => fixture.Root.Equals(item.ToolTip))
            .RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        pane.RecentsMenu.IsOpen = false;
        ShellWindowFixture.PumpUntil(() => string.Equals(pane.Active.CurrentFolder, fixture.Root, StringComparison.OrdinalIgnoreCase));
        Assert.False(pane.AddressBox.IsVisible);

        // Ctrl+Enter opens the selected folder in a new tab, from the list as from the folder tree.
        string inside = Directory.CreateDirectory(Path.Combine(fixture.Root, "Inside")).FullName;
        Assert.True(Press(Key.F5));
        SearchResult? row = null;
        ShellWindowFixture.PumpUntil(() => (row = pane.Active.Results.FirstOrDefault(result => result.FilePath == inside)) != null);
        pane.ResultsList.SelectedItem = row;
        pane.ResultsList.Focus();
        int before = pane.Tabs.Count;
        Assert.True(PaneKeyboardScenario.Raise(pane.ResultsList, Key.Enter, ModifierKeys.Control).Handled);
        Assert.Equal(before + 1, pane.Tabs.Count);
        ShellWindowFixture.PumpUntil(() => string.Equals(pane.Active.CurrentFolder, inside, StringComparison.OrdinalIgnoreCase));

        // F10 puts the pane's menu bar away and brings it back, and never splits the window.
        Assert.True(Press(Key.F10));
        Assert.True(pane.MenuBarHidden);
        Assert.Single(window.PaneHost.Tree.Panes);
        Assert.True(Press(Key.F10));
        Assert.False(pane.MenuBarHidden);

        // F11 is compact mode. Shift+F9 is Performance, beside F9 for Processes.
        Assert.True(Press(Key.F11));
        Assert.True(window.Compact);
        Assert.True(Press(Key.F11));
        Assert.False(window.Compact);
        Assert.True(Press(Key.F9, ModifierKeys.Shift));
        Assert.True(window.Pane.Active.IsPerformanceMonitor);

        // Ctrl+F4 closes the tab, from inside a tool's tab too.
        int tabs = pane.Tabs.Count;
        Assert.True(Press(Key.F4, ModifierKeys.Control));
        ShellWindowFixture.PumpUntil(() => pane.Tabs.Count == tabs - 1);
        Assert.DoesNotContain(pane.Tabs, tab => tab.IsPerformanceMonitor);

        // With no folder to work on, Shift+F3 opens Storage itself.
        Keyboard.ClearFocus();
        Assert.True(Press(Key.F3, ModifierKeys.Shift));
        Assert.True(window.Pane.Active.IsStorageAnalyzer);

        // A focused shell gives these up, and keeps bare F3, bare F4 and Ctrl+F6 for the program in it.
        var shell = new SearchTab("Terminal") { Term = new TerminalControl(TerminalSkin.Default) };
        pane.Tabs.Add(shell);
        typeof(MainWindow).GetMethod("SwitchToTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
            .Invoke(window, [shell]);
        shell.Term!.Focus();
        ShellWindowFixture.PumpUntil(() => shell.Term!.IsKeyboardFocusWithin);
        Assert.True(PaneKeyboardScenario.Raise(shell.Term!, Key.F6, ModifierKeys.None).Handled);
        Assert.True(PaneKeyboardScenario.Raise(shell.Term!, Key.F6, ModifierKeys.Shift).Handled);
        PaneKeyboardScenario.Raise(shell.Term!, Key.F4, ModifierKeys.None);
        Assert.False(pane.AddressBox.IsVisible);
        Assert.True(PaneKeyboardScenario.Raise(shell.Term!, Key.F3, ModifierKeys.Shift).Handled);
        Assert.True(window.Pane.Active.IsStorageAnalyzer);

        bool Press(Key key, ModifierKeys modifiers = ModifierKeys.None) => PaneKeyboardScenario.Raise(window, key, modifiers).Handled;
    }
}
