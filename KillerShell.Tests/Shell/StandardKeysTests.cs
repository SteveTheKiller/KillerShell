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
