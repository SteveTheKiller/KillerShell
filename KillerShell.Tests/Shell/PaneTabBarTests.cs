using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class PaneTabBarRuleTests
{
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(7, true)]
    public void OnlyTwoTabsOrMoreShowAStrip(int tabs, bool shown)
        => Assert.Equal(shown, MainWindow.ShowsTabBar(tabs));
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PaneTabBarTests
{
    [Fact]
    public Task ALoneTabHasAGripInsteadOfAStripWhileTheWindowIsSplit()
        => RuntimeComponentProcess.Run(nameof(PaneTabBarScenario));

    [Fact]
    public Task ClosingADocumentShowsTheRemainingPerformanceTab()
        => RuntimeComponentProcess.Run(nameof(CloseDocumentScenario));

    // One process per way of closing: the fixture's Application can only exist once per process.
    [Theory]
    [InlineData(nameof(CloseFromFocusedPaneScenario))]
    [InlineData(nameof(CloseDocumentBeforePerformanceScenario))]
    [InlineData(nameof(CloseWithEditorFocusedScenario))]
    [InlineData(nameof(CloseInLeftPaneFromRightScenario))]
    [InlineData(nameof(CloseInFocusedLeftPaneScenario))]
    public Task ClosingADocumentShowsTheRemainingPerformanceTabEveryWay(string scenario)
        => RuntimeComponentProcess.Run(scenario);

    // The left pane's ONLY tab closing closes that pane and gives the right one the window, the
    // same as dragging that tab out does, instead of opening a blank tab there.
    [Theory]
    [InlineData(nameof(CloseLastLeftTabFromLeftScenario))]
    [InlineData(nameof(CloseLastLeftTabFromRightScenario))]
    public Task ClosingTheLeftPanesLastTabKeepsTheRightPanesTabs(string scenario)
        => RuntimeComponentProcess.Run(scenario);

    // A right-pane tab still fading out when the left pane closes still closes.
    [Fact]
    public Task AFadingTabClosesAfterItsNeighborPaneDoes()
        => RuntimeComponentProcess.Run(nameof(CloseDuringFoldScenario));

    // Every right tab mid-fade when the left pane's last tab closes: nothing comes back.
    [Fact]
    public Task ClosingEverythingDuringTheFadesLeavesOneFreshTab()
        => RuntimeComponentProcess.Run(nameof(CloseAllDuringFoldScenario));
}

public static class CloseAllDuringFoldScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        window.FocusPane(right);
        var folder = right.Active;
        window.OpenPerformanceMonitor();
        var perf = right.Active;
        var leftTab = left.Tabs[0];
        window.UpdateLayout();
        ShellWindowFixture.PumpUntil(() => right.TabStrip.ItemContainerGenerator.ContainerFromItem(perf) is FrameworkElement
                                        && right.TabStrip.ItemContainerGenerator.ContainerFromItem(folder) is FrameworkElement);

        window.CloseTab_Click(new Button { Tag = perf }, new RoutedEventArgs(Button.ClickEvent));
        window.CloseTab_Click(new Button { Tag = folder }, new RoutedEventArgs(Button.ClickEvent));
        Assert.Equal(2, right.Tabs.Count);   // both still in their fades
        window.CloseTab_Click(new Button { Tag = leftTab }, new RoutedEventArgs(Button.ClickEvent));

        var old = new[] { perf, folder, leftTab };
        ShellWindowFixture.PumpUntil(() => !window.Tiled && window.Pane.Tabs.Count == 1 && !System.Linq.Enumerable.Contains(old, window.Pane.Tabs[0]),
            diagnostic: () => "tiled=" + window.Tiled + "; left=" + string.Join(",", System.Linq.Enumerable.Select(left.Tabs, t => t.Title))
                              + "; right=" + string.Join(",", System.Linq.Enumerable.Select(right.Tabs, t => t.Title)));
        // And it stays that way once the fades would have ended.
        TrashPolkaTabSeamScenario.Settle(window, 500);
        Assert.Equal(1, left.Tabs.Count + right.Tabs.Count);
        Assert.Single(window.Pane.Tabs);
    }
}

public static class CloseDuringFoldScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        window.FocusPane(right);
        var folder = right.Active;
        window.OpenPerformanceMonitor();
        var perf = right.Active;
        window.UpdateLayout();
        ShellWindowFixture.PumpUntil(() => right.TabStrip.ItemContainerGenerator.ContainerFromItem(perf) is FrameworkElement);

        // The right tab starts its fade, and the left pane's only tab closes before it ends.
        window.CloseTab_Click(new Button { Tag = perf }, new RoutedEventArgs(Button.ClickEvent));
        Assert.Contains(perf, right.Tabs);
        window.CloseTab_Click(new Button { Tag = left.Tabs[0] }, new RoutedEventArgs(Button.ClickEvent));

        ShellWindowFixture.PumpUntil(() => !window.Tiled
                                        && ReferenceEquals(window.Pane, right)
                                        && right.Tabs.Count == 1
                                        && ReferenceEquals(right.Active, folder)
                                        && left.Tabs.Count == 0,
            diagnostic: () => "tiled=" + window.Tiled + "; left=" + string.Join(",", System.Linq.Enumerable.Select(left.Tabs, t => t.Title))
                              + "; right=" + right.Tabs.Count);
    }
}

public static class PaneTabBarScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");

        // Alone, one tab needs no strip.
        Assert.Equal(Visibility.Collapsed, left.TabBar.Visibility);

        // Nor a grip, with nowhere to go.
        Rest(window, left, new Point(left.ResultsPane.ActualWidth / 2, 4));
        Assert.Equal(Visibility.Collapsed, left.LoneTabGrip.Visibility);

        // Beside another pane it still has no strip, and the pointer resting on its edge brings the grip out.
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        PaneTiling.Settle(window);
        Assert.Single(left.Tabs);
        Assert.Single(right.Tabs);
        Assert.Equal(Visibility.Collapsed, left.TabBar.Visibility);
        Assert.Equal(Visibility.Collapsed, right.TabBar.Visibility);
        // The pointer up there is the pane's, not the window caption's, which ends where the title bar does.
        foreach (var theme in new[] { Theme.SE98, Theme.Dark })
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            Assert.Equal(HitClient, HitTest(window, left.ResultsPane, 1));
            Assert.Equal(HitCaption, HitTest(window, (FrameworkElement)window.FindName("TitleContextHost"), 10));
        }
        double wide = left.ResultsPane.ActualWidth;
        Rect page = Place(window, left.ResultsPane);
        foreach (bool bottom in new[] { false, true })
        {
            window.SetTabPlacement(bottom, persist: false);
            PaneTiling.Settle(window);
            double Down(double fromEdge) => bottom ? left.ResultsPane.ActualHeight - fromEdge : fromEdge;
            Rest(window, left, new Point(wide / 2, Down(100)));
            Assert.Equal(Visibility.Collapsed, left.LoneTabGrip.Visibility);
            Rest(window, left, new Point(20, Down(4)));
            Assert.Equal(Visibility.Visible, left.LoneTabGrip.Visibility);
            Assert.Equal(Visibility.Collapsed, right.LoneTabGrip.Visibility);
            window.UpdateLayout();
            Rect lip = Place(window, left.LoneTabGrip);
            Assert.Equal(page, Place(window, left.ResultsPane));   // it lies over the pane and moves nothing
            Assert.InRange(lip.Left + lip.Width / 2 - page.Left - page.Width / 2, -1, 1);
            Assert.InRange(bottom ? lip.Bottom - page.Bottom : lip.Top - page.Top, -1, 1);

            // Its right click opens the card of the pane's tab.
            var card = left.LoneTabGrip.ContextMenu;
            card.PlacementTarget = left.LoneTabGrip;
            window.TabPlacementMenu_Opened(card, new RoutedEventArgs());
            Assert.NotNull(CardMenus.TileButton(card, "otherpane"));

            window.FollowGripPointer(left, new Point(wide / 2, Down(60)));
            Assert.Equal(Visibility.Collapsed, left.LoneTabGrip.Visibility);
        }
        window.SetTabPlacement(false, persist: false);

        // Compact, the pane starts a small gap below the window's top, and the window's resize border reaches over its
        // first few pixels. The pointer just below that border still brings the lip out.
        window.SetCompactMode(true, false);
        PaneTiling.Settle(window);
        double border = System.Windows.Shell.WindowChrome.GetWindowChrome(window).ResizeBorderThickness.Top;
        double paneTop = left.ResultsPane.TranslatePoint(new Point(0, 0), window).Y;
        Assert.True(paneTop < border,$"The pane starts {paneTop} down, clear of the {border} resize border.");
        Rest(window, left, new Point(wide / 2, border - paneTop + 6));
        Assert.Equal(Visibility.Visible, left.LoneTabGrip.Visibility);
        window.FollowGripPointer(left, new Point(wide / 2, 100));
        window.SetCompactMode(false, false);
        PaneTiling.Settle(window);

        // A second tab brings the strip, which takes the grip's place.
        window.FocusPane(left);
        Rest(window, left, new Point(wide / 2, 4));
        Assert.Equal(Visibility.Visible, left.LoneTabGrip.Visibility);
        left.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => left.Tabs.Count == 2);
        Assert.Equal(Visibility.Visible, left.TabBar.Visibility);
        Assert.Equal(Visibility.Collapsed, left.LoneTabGrip.Visibility);
        Assert.False(window.HasLoneTabGrip(left));

        // A middle click on the other pane's grip closes its tab, and the pane with it.
        Rest(window, right, new Point(right.ResultsPane.ActualWidth / 2, 4));
        Assert.Equal(Visibility.Visible, right.LoneTabGrip.Visibility);
        right.LoneTabGrip.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice,
            System.Environment.TickCount, System.Windows.Input.MouseButton.Middle) { RoutedEvent = UIElement.MouseDownEvent });
        ShellWindowFixture.PumpUntil(() => !window.Tiled);

        // One tab and one pane again: neither.
        window.CloseTab_Click(new Button { Tag = left.Active }, new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => left.TabBar.Visibility == Visibility.Collapsed && !window.HasLoneTabGrip(left),
            diagnostic: () => "left tabs=" + left.Tabs.Count + "; bar=" + left.TabBar.Visibility);
    }

    private const int HitClient = 1, HitCaption = 2;

    /// <summary>What Windows is told is under a point this far down a part of the window.</summary>
    private static int HitTest(MainWindow window, FrameworkElement part, double down)
    {
        Point at = part.PointToScreen(new Point(part.ActualWidth / 2, down));
        return SendMessage(new System.Windows.Interop.WindowInteropHelper(window).Handle, 0x0084, System.IntPtr.Zero,
            new System.IntPtr(((int)at.Y << 16) | ((int)at.X & 0xFFFF))).ToInt32();
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern System.IntPtr SendMessage(System.IntPtr window, int message, System.IntPtr w, System.IntPtr l);

    /// <summary>The pointer at a place on the pane's page, for long enough to be resting there.</summary>
    internal static void Rest(MainWindow window, FilePane pane, Point at)
    {
        window.FollowGripPointer(pane, at);
        TrashPolkaTabSeamScenario.Settle(window, 300);
    }

    private static Rect Place(MainWindow window, FrameworkElement part)
        => part.TransformToAncestor((System.Windows.Media.Visual)window.Content).TransformBounds(new Rect(part.RenderSize));
}

public static class CloseDocumentScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        string file = Path.Combine(fixture.Root, "notes.txt");
        File.WriteAllText(file, "notes");

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        window.FocusPane(right);
        window.OpenPerformanceMonitor();
        window.OpenForEditing(file);
        ShellWindowFixture.PumpUntil(() => right.Active.Editor != null);

        // Closed from its own x while the OTHER pane has focus, which is the background close.
        window.FocusPane(left);
        var editorTab = right.Active;
        window.CloseTab_Click(new Button { Tag = editorTab }, new RoutedEventArgs(Button.ClickEvent));

        ShellWindowFixture.PumpUntil(() => !right.Tabs.Contains(editorTab)
                                        && right.Active.IsPerformanceMonitor
                                        && right.PerformanceHost.Visibility == Visibility.Visible
                                        && right.EditorHost.Visibility == Visibility.Collapsed,
            diagnostic: () => "tabs=" + right.Tabs.Count + "; perf=" + right.PerformanceHost.Visibility
                              + "; editor=" + right.EditorHost.Visibility);
    }
}

public static class CloseFromFocusedPaneScenario { public static void Run() => CloseDocumentVariants.Variant("foreground"); }
public static class CloseDocumentBeforePerformanceScenario { public static void Run() => CloseDocumentVariants.Variant("editor-first"); }
public static class CloseWithEditorFocusedScenario { public static void Run() => CloseDocumentVariants.Variant("editor-focused"); }
public static class CloseInLeftPaneFromRightScenario { public static void Run() => CloseDocumentVariants.Variant("left-background"); }
public static class CloseInFocusedLeftPaneScenario { public static void Run() => CloseDocumentVariants.Variant("left-foreground"); }

internal static class CloseDocumentVariants
{
    internal static void Variant(string variant)
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        string file = Path.Combine(fixture.Root, "notes.txt");
        File.WriteAllText(file, "notes");

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        var owner = variant.StartsWith("left") ? left : right;
        var other = owner == left ? right : left;
        window.FocusPane(owner);
        if (variant == "editor-first")
        {
            window.OpenForEditing(file);
            window.OpenPerformanceMonitor();
            window.OpenForEditing(file);   // switches back to the document
        }
        else
        {
            window.OpenPerformanceMonitor();
            window.OpenForEditing(file);
        }
        ShellWindowFixture.PumpUntil(() => owner.Active.Editor != null);
        var editorTab = owner.Active;
        window.UpdateLayout();
        ShellWindowFixture.PumpUntil(() => owner.TabStrip.ItemContainerGenerator.ContainerFromItem(editorTab) is FrameworkElement);

        if (variant == "editor-focused") editorTab.Editor!.TextArea.Focus();
        if (variant is "left-background" or "foreground" or "editor-first" or "editor-focused")
            window.FocusPane(variant == "left-background" ? other : owner);

        window.CloseTab_Click(new Button { Tag = editorTab }, new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => !owner.Tabs.Contains(editorTab)
                                        && owner.Active.IsPerformanceMonitor
                                        && owner.PerformanceHost.Visibility == Visibility.Visible
                                        && ReferenceEquals(owner.PerformanceSlot.Content, owner.Active.Perf)
                                        && owner.EditorHost.Visibility == Visibility.Collapsed
                                        && owner.TabFadeGhost.Visibility != Visibility.Visible,
            diagnostic: () => "active=" + owner.Active.Title + "; tabs=" + owner.Tabs.Count
                              + "; perf=" + owner.PerformanceHost.Visibility + "; editor=" + owner.EditorHost.Visibility
                              + "; ghost=" + owner.TabFadeGhost.Visibility + "; list=" + owner.ResultsList.Visibility);
    }
}

public static class CloseLastLeftTabFromLeftScenario { public static void Run() => CloseLastLeftTab.Run(focusLeft: true); }
public static class CloseLastLeftTabFromRightScenario { public static void Run() => CloseLastLeftTab.Run(focusLeft: false); }

internal static class CloseLastLeftTab
{
    internal static void Run(bool focusLeft)
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        string file = Path.Combine(fixture.Root, "notes.txt");
        File.WriteAllText(file, "notes");

        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);

        // Right: a folder and Performance, with Performance showing.
        window.FocusPane(right);
        window.OpenPerformanceMonitor();
        var perf = right.Active;
        Assert.True(perf.IsPerformanceMonitor);

        // Left: just the document.
        window.FocusPane(left);
        window.OpenForEditing(file);
        var editorTab = left.Active;
        window.CloseTab_Click(new Button { Tag = left.Tabs[0] }, new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => left.Tabs.Count == 1 && ReferenceEquals(left.Tabs[0], editorTab));

        if (!focusLeft) window.FocusPane(right);
        window.CloseTab_Click(new Button { Tag = editorTab }, new RoutedEventArgs(Button.ClickEvent));

        ShellWindowFixture.PumpUntil(() => !window.Tiled
                                        && ReferenceEquals(window.Pane, right)
                                        && ReferenceEquals(right.Active, perf)
                                        && right.Tabs.Count == 2
                                        && left.Tabs.Count == 0 && !left.IsVisible
                                        && right.PerformanceHost.Visibility == Visibility.Visible
                                        && ReferenceEquals(right.PerformanceSlot.Content, perf.Perf)
                                        && right.EditorHost.Visibility == Visibility.Collapsed,
            diagnostic: () => "tiled=" + window.Tiled + "; right=" + string.Join(",", System.Linq.Enumerable.Select(right.Tabs, t => t.Title))
                              + "; active=" + right.Active?.Title + "; left=" + left.Tabs.Count
                              + "; perf=" + right.PerformanceHost.Visibility + "; editor=" + right.EditorHost.Visibility);
    }
}
