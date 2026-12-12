using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class PaneTabBarRuleTests
{
    [Theory]
    [InlineData(0, false, false)]
    [InlineData(1, false, false)]
    [InlineData(2, false, true)]
    [InlineData(7, false, true)]
    [InlineData(1, true, true)]
    [InlineData(2, true, true)]
    public void ALoneTabShowsItsStripOnlyBesideAnotherPane(int tabs, bool tiled, bool shown)
        => Assert.Equal(shown, MainWindow.ShowsTabBar(tabs, tiled));
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PaneTabBarTests
{
    [Fact]
    public Task EveryPaneShowsItsStripWhileTheWindowIsSplit()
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

        // Beside another pane it does: the strip is what the tab is picked up by.
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.Active.IsBrowsing);
        Assert.Single(left.Tabs);
        Assert.Single(right.Tabs);
        Assert.Equal(Visibility.Visible, left.TabBar.Visibility);
        Assert.Equal(Visibility.Visible, right.TabBar.Visibility);

        // One pane again, and its strip goes.
        ShellWindowFixture.ClosePane(window, right);
        ShellWindowFixture.PumpUntil(() => left.TabBar.Visibility == Visibility.Collapsed,
            diagnostic: () => "left tabs=" + left.Tabs.Count + "; bar=" + left.TabBar.Visibility);
    }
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
