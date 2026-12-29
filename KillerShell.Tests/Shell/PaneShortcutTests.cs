using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PaneShortcutTests
{
    [Fact]
    public Task SplitAndMoveChordsWorkFromAListingAndAShell()
        => RuntimeComponentProcess.Run(nameof(PaneShortcutScenario));
}

public static class PaneShortcutScenario
{
    private const ModifierKeys CtrlAlt = ModifierKeys.Control | ModifierKeys.Alt;
    private const ModifierKeys CtrlShift = ModifierKeys.Control | ModifierKeys.Shift;
    private const ModifierKeys CtrlAltShift = CtrlAlt | ModifierKeys.Shift;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1600;
        window.Height = 900;
        var tiles = (PaneTiles)window.FindName("PaneHost");
        var first = window.Pane;
        ShellWindowFixture.PumpUntil(() => first.Active?.IsBrowsing == true);
        string folder = first.Active!.CurrentFolder;

        // A second file browser, on the same folder, to the right.
        first.ResultsList.Focus();
        Assert.True(PaneKeyboardScenario.Raise(first.ResultsList, Key.P, CtrlShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 2 && window.Pane.Active?.IsBrowsing == true);
        var second = window.Pane;
        Assert.NotSame(first, second);
        Assert.Same(second, tiles.Tree.Panes[1]);
        Assert.Equal(folder, second.Active!.CurrentFolder);

        // Its only tab moves left, and the pane it emptied closes.
        var moved = second.Active;
        Assert.True(PaneKeyboardScenario.Raise(second.ResultsList, Key.Left, CtrlAltShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 1);
        Assert.Same(moved, window.Pane.Active);
        Assert.Equal(2, window.Pane.Tabs.Count);

        // With no pane to the right, the same chord the other way makes one.
        var whole = window.Pane;
        Assert.True(PaneKeyboardScenario.Raise(whole.ResultsList, Key.Right, CtrlAltShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 2);
        Assert.Same(moved, window.Pane.Active);
        Assert.Same(window.Pane, tiles.Tree.Panes[1]);
        Assert.Single(whole.Tabs);

        // A shell in a new pane to the right: that pane holds the shell and nothing else.
        window.FocusPane(whole);
        var stays = whole.Active;
        Assert.True(PaneKeyboardScenario.Raise(whole.ResultsList, Key.F8, ModifierKeys.Alt).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 3 && window.Pane.Active?.Term != null);
        var shell = window.Pane;
        var tab = shell.Active!;
        Assert.Single(shell.Tabs);
        Assert.Same(stays, Assert.Single(whole.Tabs));
        Assert.Same(shell, tiles.Tree.Panes[1]);
        ShellWindowFixture.PumpUntil(() => tab.Term!.IsKeyboardFocusWithin);

        // The chords are the window's from inside the shell, and focus goes with the shell so they repeat.
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.Left, CtrlAltShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 2 && ReferenceEquals(window.Pane, whole) && tab.Term!.IsKeyboardFocusWithin);
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.Down, CtrlAltShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 3 && ReferenceEquals(window.Pane.Active, tab) && tab.Term!.IsKeyboardFocusWithin);
        var below = window.Pane;
        Assert.NotSame(whole, below);
        Assert.True(below.TranslatePoint(new Point(), tiles).Y > whole.TranslatePoint(new Point(), tiles).Y);

        // Ctrl+Alt+arrow goes to the pane on that side, from inside the shell and back into it.
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.Up, CtrlAlt).Handled);
        ShellWindowFixture.PumpUntil(() => ReferenceEquals(window.Pane, whole) && whole.ResultsList.IsKeyboardFocusWithin);
        Assert.True(PaneKeyboardScenario.Raise(whole.ResultsList, Key.Down, CtrlAlt).Handled);
        ShellWindowFixture.PumpUntil(() => ReferenceEquals(window.Pane, below) && tab.Term!.IsKeyboardFocusWithin);

        // The only tab of a pane at the edge has nowhere to go.
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.Down, CtrlAltShift).Handled);
        Assert.Equal(3, tiles.Tree.Count);
        Assert.Same(below, window.Pane);
        Assert.Equal(new[] { tab }, below.Tabs.ToArray());

        // Both splits from inside a shell, on the folder the shell is in.
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.P, CtrlShift).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 4 && window.Pane.Active?.IsBrowsing == true);
        Assert.Equal(tab.CurrentFolder, window.Pane.Active!.CurrentFolder);
        window.FocusPane(below);
        ShellWindowFixture.PumpUntil(() => ReferenceEquals(window.Pane, below));
        Assert.True(PaneKeyboardScenario.Raise(tab.Term!, Key.F8, ModifierKeys.Alt).Handled);
        ShellWindowFixture.PumpUntil(() => tiles.Tree.Count == 5 && window.Pane.Active?.Term != null);
        Assert.NotSame(tab, window.Pane.Active);

        // In a mirrored window the arrows still mean what is on screen.
        LayoutDirection.Install();
        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        window.FocusPane(whole);
        window.UpdateLayout();
        whole.ResultsList.Focus();
        PaneKeyboardScenario.Raise(whole.ResultsList, Key.T, ModifierKeys.Control);
        ShellWindowFixture.PumpUntil(() => whole.Tabs.Count == 2);
        var mirrored = whole.Active!;
        double from = whole.PointToScreen(new Point()).X;
        Assert.True(PaneKeyboardScenario.Raise(whole.ResultsList, Key.Left, CtrlAltShift).Handled);
        ShellWindowFixture.PumpUntil(() => ReferenceEquals(window.Pane.Active, mirrored) && !ReferenceEquals(window.Pane, whole));
        window.UpdateLayout();
        Assert.True(window.Pane.PointToScreen(new Point()).X < from);
        LocaleManager.Apply(Locale.EnUS);
    }
}
