using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The tiled panes in a real window. The arithmetic of the layout itself is PaneTreeTests.
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PaneTilingTests
{
    [Fact]
    public Task DroppingTabsOnEdgesMakesQuartersAndThreeOverOne()
        => RuntimeComponentProcess.Run(nameof(PaneDropScenario), timeoutMilliseconds: 180000);

    [Fact]
    public Task ADraggedTabShowsWhereItIsReallyGoing()
        => RuntimeComponentProcess.Run(nameof(LiveDragPreviewScenario), timeoutMilliseconds: 180000);

    [Fact]
    public Task TheKeyboardSplitsAndTurnsPanes()
        => RuntimeComponentProcess.Run(nameof(PaneSplitKeysScenario));

    [Fact]
    public Task SplittingTurningAndClosingPreserveTheWindowSize()
        => RuntimeComponentProcess.Run(nameof(PaneSizeScenario), timeoutMilliseconds: 180000);

    [Fact]
    public Task AFolderLandsInItsOwnPaneAfterFocusMovesOn()
        => RuntimeComponentProcess.Run(nameof(PaneListingScenario));
}

internal static class PaneTiling
{
    /// <summary>Where a pane stands among the panes, with any slide finished.</summary>
    internal static Rect Place(MainWindow window, FilePane pane)
    {
        var tiles = ShellWindowFixture.Tiles(window);
        return pane.TransformToAncestor(tiles).TransformBounds(new Rect(pane.RenderSize));
    }

    internal static void Settle(MainWindow window)
    {
        ShellWindowFixture.Tiles(window).Land();
        TrashPolkaTabSeamScenario.Settle(window, 250);
    }

    /// <summary>Lets go of a tab at a share of the way across and down a pane's page, as the mouse would.</summary>
    internal static void Drop(MainWindow window, SearchTab tab, FilePane onto, double across, double down, string? picture = null)
    {
        var tiles = ShellWindowFixture.Tiles(window);
        var source = tiles.Tree.Panes.Single(pane => pane.Tabs.Contains(tab));
        window.FocusPane(source);
        var page = onto.ResultsPane.TransformToVisual(tiles).TransformBounds(new Rect(onto.ResultsPane.RenderSize));
        var drop = window.DropAt(source, new Point(page.X + page.Width * across, page.Y + page.Height * down));
        Assert.NotNull(drop);
        if (picture != null)
        {
            var layer = (UIElement)window.FindName("DragLayer");
            layer.Visibility = Visibility.Visible;
            window.ShowDropPreview(drop!.Preview);
            RightToLeftWindowScenario.Capture(window, picture);
            ((UIElement)window.FindName("TabDropPreview")).Visibility = Visibility.Collapsed;
            layer.Visibility = Visibility.Collapsed;
        }
        window.DropTab(tab, drop!, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount));
        Settle(window);
        // The preview promised the exact place the tab's pane then took.
        var home = tiles.Tree.Panes.Single(pane => pane.Tabs.Contains(tab));
        if (drop!.Side != null) AssertRect(drop.Preview, Place(window, home));
        Assert.Same(home, window.Pane);
        Assert.Same(tab, home.Active);
    }

    /// <summary>Drags the four arms of the cross and then its middle, as the mouse would, one divider in the hand all the
    /// way through. An arm moves the two panes beside it and nothing else.</summary>
    internal static void DragEachEdgeOfQuarters(MainWindow window)
    {
        var tiles = ShellWindowFixture.Tiles(window);
        double middleX = tiles.ActualWidth / 2, middleY = tiles.ActualHeight / 2;
        foreach (var (name, at, by) in new[]
        {
            ("right", new Point(middleX * 1.5, middleY), new Vector(0, 90)),
            ("top", new Point(middleX, middleY * 0.5), new Vector(-120, 0)),
            ("left", new Point(middleX * 0.5, middleY), new Vector(0, -90)),
            ("bottom", new Point(middleX, middleY * 1.5), new Vector(120, 0)),
        })
        {
            var before = tiles.Tree.Panes.ToDictionary(pane => pane, pane => Place(window, pane));
            var held = At(at);
            Drag(held, by / 3);
            Drag(held, by - by / 3);   // the pieces changed under it in between
            foreach (var pair in before)
            {
                var near = pair.Value;
                near.Inflate(PaneTiles.Gap, PaneTiles.Gap);
                var now = Place(window, pair.Key);
                if (!near.Contains(at)) { AssertRect(pair.Value, now); continue; }
                double grown = by.X != 0 ? Math.Abs(now.Width - pair.Value.Width) : Math.Abs(now.Height - pair.Value.Height);
                Assert.InRange(grown, by.Length - 1.5, by.Length + 1.5);
            }
            RightToLeftWindowScenario.Capture(window, "tiles-edge-" + name);
            // Back to a few pixels short of level, and it goes the rest of the way.
            Drag(held, by * (4 / by.Length) - by);
            foreach (var pair in before) AssertRect(pair.Value, Place(window, pair.Key));
            Assert.Equal(5, tiles.Dividers.Count);
        }

        var cross = At(new Point(middleX, middleY));
        Drag(cross, new Vector(60, 50));
        var corner = tiles.Tree.Panes.Select(pane => Place(window, pane)).Single(place => place.X < 1 && place.Y < 1);
        AssertRect(new Rect(0, 0, middleX - PaneTiles.Gap / 2 + 60, middleY - PaneTiles.Gap / 2 + 50), corner);
        Drag(cross, new Vector(-60, -50));

        System.Windows.Controls.Primitives.Thumb At(Point point) => tiles.Dividers.Single(divider =>
            divider.TransformToAncestor(tiles).TransformBounds(new Rect(divider.RenderSize)).Contains(point));

        void Drag(System.Windows.Controls.Primitives.Thumb divider, Vector way)
        {
            divider.RaiseEvent(new System.Windows.Controls.Primitives.DragDeltaEventArgs(way.X, way.Y)
                { RoutedEvent = System.Windows.Controls.Primitives.Thumb.DragDeltaEvent });
            window.UpdateLayout();
            Assert.Contains(divider, tiles.Dividers);
        }
    }

    internal static void AssertRect(Rect expected, Rect actual)
    {
        Assert.True(Math.Abs(expected.X - actual.X) <= 1 && Math.Abs(expected.Y - actual.Y) <= 1
            && Math.Abs(expected.Width - actual.Width) <= 1.5 && Math.Abs(expected.Height - actual.Height) <= 1.5,
            "Expected " + expected + " but the pane is at " + actual);
    }
}

/// <summary>A tab on the move shows where it would land: over another strip that strip's tabs part and the tab sits in
/// the gap, and over a place of its own the tab grows into it with its page in it, live.</summary>
public static class LiveDragPreviewScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var tiles = ShellWindowFixture.Tiles(window);
        window.Left = SystemParameters.WorkArea.Left;
        window.Top = SystemParameters.WorkArea.Top;
        window.Width = 1400;
        window.Height = 760;
        window.UpdateLayout();
        var left = window.Pane;
        var tabs = new List<SearchTab> { left.Active! };
        foreach (string name in new[] { "Music", "Photos", "Projects", "Scripts" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "one.txt", "two.log", "three.csv" }) File.WriteAllText(Path.Combine(folder, name + "-" + file), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => left.Active?.Title == name && left.Active.Results.Count == 3);
            tabs.Add(left.Active!);
        }
        PaneTiling.Drop(window, tabs[1], left, 0.97, 0.5);
        var right = window.Pane;
        Assert.NotSame(left, right);
        PaneTiling.Drop(window, tabs[2], right, 0.5, 0.5);
        Assert.Equal(2, right.Tabs.Count);
        PaneTiling.Settle(window);

        window.FocusPane(left);
        var moving = left.Active!;
        var ghost = (FrameworkElement)window.FindName("TabDragGhost");
        var area = (FrameworkElement)window.FindName("TabDropPreview");
        double Moved(SearchTab tab) => right.TabStrip.ItemContainerGenerator.ContainerFromItem(tab) is FrameworkElement { RenderTransform: TranslateTransform move } ? move.X : 0;

        // Over the front of the other strip: both of its tabs move along to make room, and the tab sits there.
        var strip = right.TabStrip.TranslatePoint(new Point(4, right.TabBar.ActualHeight / 2), tiles);
        Assert.True(window.ShowDragAt(left, moving, strip));
        TrashPolkaTabSeamScenario.Settle(window, 300);
        Assert.All(right.Tabs, tab => Assert.True(Moved(tab) > 10, tab.Title + " moved " + Moved(tab)));
        Assert.Equal(Visibility.Visible, ghost.Visibility);
        Assert.Equal(Visibility.Collapsed, area.Visibility);
        var slot = right.TabStrip.TranslatePoint(new Point(0, 0), (UIElement)window.FindName("DragLayer"));
        Assert.InRange(Canvas.GetLeft(ghost) - slot.X, -1, 1);        RightToLeftWindowScenario.Capture(window, "live-drag-strip");

        // Down at the other pane's bottom edge: the tab grows into the half it would take, showing its page.
        var page = right.ResultsPane.TransformToVisual(tiles).TransformBounds(new Rect(right.ResultsPane.RenderSize));
        Assert.True(window.ShowDragAt(left, moving, new Point(page.X + page.Width / 2, page.Bottom - 6)));
        TrashPolkaTabSeamScenario.Settle(window, 300);
        Assert.All(right.Tabs, tab => Assert.Equal(0, Moved(tab)));
        Assert.Equal(Visibility.Visible, area.Visibility);
        Assert.Equal(Visibility.Hidden, ghost.Visibility);
        Assert.IsType<VisualBrush>(((Border)window.FindName("TabDropLive")).Background);
        RightToLeftWindowScenario.Capture(window, "live-drag-split");
        window.EndDragPreview();

        // A tab its pane isn't showing has no page to draw, and its place must not show the one on screen instead.
        var bottom = new Point(page.X + page.Width / 2, page.Bottom - 6);
        Assert.True(window.ShowDragAt(left, left.Tabs.First(tab => tab != left.Active), bottom));
        TrashPolkaTabSeamScenario.Settle(window, 300);
        Assert.Equal((Visibility.Visible, null), (area.Visibility, ((Border)window.FindName("TabDropLive")).Background));
        RightToLeftWindowScenario.Capture(window, "live-drag-split-other");
        window.EndDragPreview();

        // With sliding off in App Settings everything is in its place at once.
        foreach (string level in new[] { Motion.Off, Motion.Subtle })
        {
            App.SetSetting(Motion.LevelSetting, level);
            Motion.Apply();
            try
            {
                Assert.True(window.ShowDragAt(left, moving, strip));
                Assert.All(right.Tabs, tab => Assert.True(Moved(tab) > 10, level + ": " + tab.Title + " moved " + Moved(tab)));
                Assert.True(window.ShowDragAt(left, moving, bottom));
                Assert.False(area.HasAnimatedProperties, level + ": the place the tab would take is still gliding.");
                window.EndDragPreview();

                window.SetMenuBar(left, hidden: true, animate: true, persist: false);
                Assert.Equal(Visibility.Collapsed, left.LocationRow.Visibility);
                window.SetMenuBar(left, hidden: false, animate: true, persist: false);
                Assert.Equal((Visibility.Visible, false), (left.LocationRow.Visibility, left.LocationRow.HasAnimatedProperties));
            }
            finally
            {
                App.SetSetting(Motion.LevelSetting, "");
                Motion.Apply();
            }
        }
        Assert.Equal(Visibility.Collapsed, ((UIElement)window.FindName("DragLayer")).Visibility);
        Assert.Equal(Visibility.Visible, ghost.Visibility);
    }
}

public static class PaneDropScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var tiles = ShellWindowFixture.Tiles(window);
        window.Left = SystemParameters.WorkArea.Left;
        window.Top = SystemParameters.WorkArea.Top;
        window.Width = 1500;
        window.Height = 800;
        window.UpdateLayout();
        var first = window.Pane;
        var tabs = new List<SearchTab> { first.Active! };
        foreach (string name in new[] { "Music", "Photos", "Projects", "Scripts", "Archive" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "one.txt", "two.log", "three.csv" }) File.WriteAllText(Path.Combine(folder, name + "-" + file), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => first.Active?.Title == name && first.Active.Results.Count == 3);
            tabs.Add(first.Active!);
        }

        // Nothing to split off and nowhere to go: the middle of a tab's own pane is not a drop.
        Assert.Null(window.DropAt(first, new Point(tiles.ActualWidth / 2, tiles.ActualHeight / 2)));

        // Bottom half, then each half again: quarters.
        PaneTiling.Drop(window, tabs[1], first, 0.5, 0.95, "drop-preview-bottom-half");
        var lower = window.Pane;
        Assert.NotSame(first, lower);
        PaneTiling.Drop(window, tabs[2], lower, 0.75, 0.1, "drop-preview-quarter");   // just below its tabs, on the way to the side
        PaneTiling.Drop(window, tabs[3], first, 0.9, 0.5);
        RightToLeftWindowScenario.Capture(window, "tiles-quarters");
        Assert.Equal(4, tiles.Tree.Count);
        double half = (tiles.ActualWidth - PaneTiles.Gap) / 2, tall = (tiles.ActualHeight - PaneTiles.Gap) / 2;
        foreach (var pane in tiles.Tree.Panes)
        {
            var place = PaneTiling.Place(window, pane);
            Assert.InRange(place.Width, half - 1.5, half + 1.5);
            Assert.InRange(place.Height, tall - 1.5, tall + 1.5);
        }
        // Each is a working pane with its own rows. A single tab has a grip instead of a strip.
        foreach (var pane in tiles.Tree.Panes)
        {
            Assert.Equal(ReferenceEquals(pane, first), pane.TabBar.Visibility == Visibility.Visible);
            Assert.Equal(!ReferenceEquals(pane, first), window.HasLoneTabGrip(pane));
            Assert.Same(pane.Active!.Results, pane.ResultsList.ItemsSource);
        }
        Assert.Equal(5, tiles.Dividers.Count);   // both lines in two pieces, and their crossing

        // A grid again after each drag, so every one starts from quarters.
        PaneTiling.DragEachEdgeOfQuarters(window);

        // A third one on top, beside the other two: real thirds.
        PaneTiling.Drop(window, tabs[4], first, 0.1, 0.5);
        var top = tiles.Tree.Panes.Where(pane => PaneTiling.Place(window, pane).Y < 1).ToArray();
        Assert.Equal(3, top.Length);
        double third = (tiles.ActualWidth - 2 * PaneTiles.Gap) / 3;
        Assert.All(top, pane => Assert.InRange(PaneTiling.Place(window, pane).Width, third - 1.5, third + 1.5));

        // The two below become one: a tab dropped in the middle of a pane joins it, and the pane it emptied goes.
        var below = tiles.Tree.Panes.Except(top).ToArray();
        Assert.Equal(2, below.Length);
        PaneTiling.Drop(window, below[1].Active!, below[0], 0.5, 0.5);
        Assert.Equal(4, tiles.Tree.Count);
        Assert.Equal(2, below[0].Tabs.Count);
        Assert.InRange(PaneTiling.Place(window, below[0]).Width, tiles.ActualWidth - 1.5, tiles.ActualWidth + 1.5);
        foreach (var theme in new[] { Theme.Dark, Theme.TrashPolka, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            RightToLeftWindowScenario.Capture(window, "tiles-three-over-one-" + theme);
        }
        window.SetTabPlacement(true, persist: false);
        ThemeManager.Apply(Theme.Dark);
        PaneTiling.Settle(window);
        RightToLeftWindowScenario.Capture(window, "tiles-three-over-one-bottom-tabs");
        window.SetTabPlacement(false, persist: false);

        // The window's own edge: the tab takes that whole side, whatever stood along it.
        var spare = first.Tabs.First(tab => !ReferenceEquals(tab, first.Active));
        var edge = tiles.Tree.Panes.Single(pane => ReferenceEquals(pane, below[0]));
        var page = edge.ResultsPane.TransformToVisual(tiles).TransformBounds(new Rect(edge.ResultsPane.RenderSize));
        var whole = window.DropAt(first, new Point(page.X + page.Width / 2, page.Bottom - 5));
        Assert.NotNull(whole);
        Assert.Null(whole!.Pane);
        Assert.Equal(PaneSide.Bottom, whole.Side);
        window.FocusPane(first);
        window.DropTab(spare, whole, new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount));
        PaneTiling.Settle(window);
        Assert.InRange(PaneTiling.Place(window, window.Pane).Width, tiles.ActualWidth - 1.5, tiles.ActualWidth + 1.5);
        Assert.InRange(PaneTiling.Place(window, window.Pane).Bottom, tiles.ActualHeight - 1.5, tiles.ActualHeight + 1.5);
        Assert.Equal(5, tiles.Tree.Count);

        // Every tab is still in exactly one pane.
        Assert.Equal(tabs.OrderBy(tab => tab.Title), tiles.Tree.Panes.SelectMany(pane => pane.Tabs).OrderBy(tab => tab.Title));

        // Closing them all but one gives that one the window, and a lone tab loses its strip again.
        while (tiles.Tree.Count > 1) ShellWindowFixture.ClosePane(window, tiles.Tree.Panes[tiles.Tree.Count - 1]);
        PaneTiling.Settle(window);
        PaneTiling.AssertRect(new Rect(tiles.RenderSize), PaneTiling.Place(window, window.Pane));
        Assert.Empty(tiles.Dividers);
    }
}

public static class PaneSplitKeysScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var tiles = ShellWindowFixture.Tiles(window);
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");

        // The footer no longer carries a layout switch.
        foreach (string gone in new[] { "PaneOneBtn", "PaneLeftRightBtn", "PaneTopBottomBtn", "PaneLayoutSwitch" })
            Assert.Null(window.FindName(gone));

        // Ctrl+Shift+P puts a second pane beside this one, on the same folder, and goes to it.
        Assert.True(PaneKeyboardScenario.Raise(window, Key.P, ModifierKeys.Control | ModifierKeys.Shift).Handled);
        ShellWindowFixture.PumpUntil(() => right.Active?.IsBrowsing == true);
        Assert.Same(right, window.Pane);
        Assert.Equal(left.Active!.CurrentFolder, right.Active!.CurrentFolder);
        var kept = right.Active;
        PaneTiling.Settle(window);
        SideBySide();

        // Ctrl+Alt+arrow goes to the pane on that side and changes no layout.
        PaneKeyboardScenario.Raise(window, Key.Left, ModifierKeys.Control | ModifierKeys.Alt);
        Assert.Same(left, window.Pane);
        PaneKeyboardScenario.Raise(window, Key.Right, ModifierKeys.Control | ModifierKeys.Alt);
        Assert.Same(right, window.Pane);
        SideBySide();

        // The layout entries turn the two without touching their tabs.
        window.SetPaneOrientation(sideBySide: false);
        PaneTiling.Settle(window);
        Assert.Equal(PaneTiling.Place(window, left).X, PaneTiling.Place(window, right).X, 0);
        Assert.True(PaneTiling.Place(window, right).Y > PaneTiling.Place(window, left).Bottom);
        window.SetPaneOrientation(sideBySide: true);
        PaneTiling.Settle(window);
        SideBySide();
        Assert.Same(kept, right.Active);

        // Another split takes the focused pane and closes nothing, even on top of an unfinished slide.
        window.SetPaneOrientation(sideBySide: false);
        window.SplitPane();
        Assert.Equal(3, tiles.Tree.Count);
        PaneTiling.Settle(window);
        Assert.All(tiles.Tree.Panes, pane => Assert.True(pane.IsVisible && pane.ActualWidth >= PaneTiles.LeastPane.Width - 1));
        Assert.Same(kept, right.Active);

        // F6 walks every pane in reading order and comes back round.
        var order = new List<FilePane>();
        for (int i = 0; i < 3; i++)
        {
            order.Add(window.Pane);
            PaneKeyboardScenario.Raise(window, Key.F6, ModifierKeys.None);
        }
        Assert.Equal(3, order.Distinct().Count());
        Assert.Same(order[0], window.Pane);

        // Shift+F6 takes the same walk backwards.
        foreach (int i in new[] { 2, 1, 0 })
        {
            PaneKeyboardScenario.Raise(window, Key.F6, ModifierKeys.Shift);
            Assert.Same(order[i], window.Pane);
        }

        void SideBySide()
        {
            Rect a = PaneTiling.Place(window, left), b = PaneTiling.Place(window, right);
            Assert.Equal(a.Y, b.Y, 0);
            Assert.InRange(b.X - a.Right, PaneTiles.Gap - 1, PaneTiles.Gap + 1);
            Assert.InRange(a.Width - b.Width, -1.5, 1.5);
        }
    }
}

public static class PaneSizeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var right = (FilePane)window.FindName("RightPane");
        window.Left = SystemParameters.WorkArea.Left + 32;
        window.UpdateLayout();
        TrashPolkaTabSeamScenario.Settle(window, 200);
        Rect before = new(window.Left, window.Top, window.ActualWidth, window.ActualHeight);
        double least = window.MinWidth;

        for (int cycle = 0; cycle < 4; cycle++)
        {
            window.SplitPane();
            if (cycle % 2 == 0) PaneTiling.Settle(window);   // and with the slides cut short
            window.SetPaneOrientation(sideBySide: false);
            if (cycle % 2 == 0) PaneTiling.Settle(window);
            window.SetPaneOrientation(sideBySide: true);
            PaneTiling.Settle(window);
            Assert.Equal(before, new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight));
            Assert.True(window.MinWidth > 2 * PaneTiles.LeastPane.Width);
            ShellWindowFixture.ClosePane(window, right);
            PaneTiling.Settle(window);
            Assert.Equal(before, new Rect(window.Left, window.Top, window.ActualWidth, window.ActualHeight));
            Assert.Equal(least, window.MinWidth);
        }
    }
}

public static class PaneListingScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        string busy = Path.Combine(fixture.Root, "busy");
        Directory.CreateDirectory(busy);
        for (int i = 0; i < 40; i++) File.WriteAllText(Path.Combine(busy, i + ".txt"), "");
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active?.IsBrowsing == true);

        // The left pane opens a folder and the user is already in the other pane when the files come back.
        window.FocusPane(left);
        TitlePathInputScenario.Invoke(window, "NavigateTo", busy, true, false, false);
        var tab = left.Active!;
        window.FocusPane(right);
        ShellWindowFixture.PumpUntil(() => tab.Results.Count == 40 && left.ResultsList.Items.Count == 40,
            diagnostic: () => "rows=" + tab.Results.Count + "; status=" + tab.StatusKey);
        Assert.Same(right, window.Pane);
        Assert.Equal(busy, tab.CurrentFolder);
        Assert.Equal(busy, left.ScopePathLabel.Text);
        Assert.Equal(fixture.Root, right.Active!.CurrentFolder);
        Assert.Equal(fixture.Root, right.ScopePathLabel.Text);
        Assert.Single(right.Active.Results);
    }
}
