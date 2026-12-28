using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Shell;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// A maximized window's top panes carry their tabs in the title bar. Three panes across need a screen about
/// 1400 wide, more than a session without a desktop gives, and there the scenario checks the fallback alone.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TitleTabsTests
{
    [Fact]
    public Task TopPanesPutTheirTabsInAMaximizedWindowsTitleBar()
        => RuntimeComponentProcess.Run(nameof(TitleTabsScenario), timeoutMilliseconds: 240000);
}

public static class TitleTabsScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var tiles = ShellWindowFixture.Tiles(window);
        LayoutDirection.Install();
        var first = window.Pane;
        var title = (FrameworkElement)window.FindName("TitleContextHost");
        var tag = (FrameworkElement)window.FindName("ElevatedTag");
        tag.Visibility = Visibility.Collapsed;

        // A lone tab has no strip, so there is nothing to carry up.
        window.WindowState = WindowState.Maximized;
        PaneTiling.Settle(window);
        Assert.False(window.TabsInTitleBar);
        window.WindowState = WindowState.Normal;

        foreach (string name in new[] { "Music", "Photos", "Projects", "Scripts" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "one.txt", "two.log", "three.csv" }) File.WriteAllText(Path.Combine(folder, name + "-" + file), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => first.Active?.Title == name && first.Active.Results.Count == 3);
        }
        var tabs = first.Tabs.ToArray();
        PaneTiling.Settle(window);
        Assert.False(window.TabsInTitleBar);
        double below = Place(window, first.TabBar).Top;
        Thickness margin = tiles.Margin;

        // Maximized, the strip is in the title bar and its page starts right under it.
        window.WindowState = WindowState.Maximized;
        PaneTiling.Settle(window);
        Check(window, first);
        Assert.Equal(Visibility.Hidden, title.Visibility);
        RightToLeftWindowScenario.Capture(window, "title-tabs-one-pane");

        // Restored, it goes back under the title bar exactly where it was.
        window.WindowState = WindowState.Normal;
        PaneTiling.Settle(window);
        Assert.False(window.TabsInTitleBar);
        Assert.Equal(below, Place(window, first.TabBar).Top, 1);
        Assert.Equal(margin, tiles.Margin);
        Assert.Equal(Visibility.Visible, title.Visibility);
        Assert.False(WindowChrome.GetIsHitTestVisibleInChrome(first.TabStripHost));

        // Two on top of one: only the top ones go up, and the bottom one keeps its strip.
        window.WindowState = WindowState.Maximized;
        PaneTiling.Settle(window);
        PaneTiling.Drop(window, tabs[1], first, 0.5, 0.95);
        var lower = window.Pane;
        PaneTiling.Drop(window, tabs[2], first, 0.95, 0.5);
        var second = window.Pane;
        // One with a single tab has no strip up there either, and its page still starts beside the others.
        Check(window, first);
        Assert.Equal(Visibility.Collapsed, second.TabBar.Visibility);
        Assert.Equal(Place(window, first.ResultsPane).Top, Place(window, second.ResultsPane).Top, 1);
        RightToLeftWindowScenario.Capture(window, "title-tabs-lone-tab-beside");
        AddTab(window, second);
        AddTab(window, lower);
        Check(window, first, second);
        Assert.True(Place(window, lower.TabBar).Top > Place(window, first).Bottom);

        // Tabs along the bottom stay there.
        window.SetTabPlacement(true, persist: false);
        PaneTiling.Settle(window);
        Assert.False(window.TabsInTitleBar);
        window.SetTabPlacement(false, persist: false);
        PaneTiling.Settle(window);
        Check(window, first, second);

        // Three on top, where the screen has room for them.
        PaneTiling.Drop(window, tabs[3], second, 0.95, 0.5);
        var third = window.Pane;
        AddTab(window, third);
        if (window.ActualWidth < 1400)
        {
            Assert.False(window.TabsInTitleBar);
            return;
        }
        Check(window, first, second, third);
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            Check(window, first, second, third);
            RightToLeftWindowScenario.Capture(window, "title-tabs-" + theme);
        }
        ThemeManager.Apply(Theme.Dark);

        // The sidebar, the administrator tag and the text size all move what the strips have to clear.
        ShellWindowFixture.Click(window, "SidebarToggleBtn");
        PaneTiling.Settle(window);
        Check(window, first, second, third);
        RightToLeftWindowScenario.Capture(window, "title-tabs-sidebar-switched");
        ShellWindowFixture.Click(window, "SidebarToggleBtn");
        ((TextBlock)tag).SetResourceReference(TextBlock.ForegroundProperty, "ElevatedTagBrush");   // Elevation.cs
        tag.Visibility = Visibility.Visible;
        PaneTiling.Settle(window);
        Check(window, first, second, third);
        RightToLeftWindowScenario.Capture(window, "title-tabs-admin");
        foreach (double scale in new[] { 1.1, 1.25, 1.5 })
        {
            window.ApplyAppScale(scale);
            PaneTiling.Settle(window);
            RightToLeftWindowScenario.Capture(window, "title-tabs-scale-" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
            // The larger the text, the less of the last pane's strip fits beside the window's buttons. With no room there
            // for a tab, the arrow and the new tab button the tabs go back below (TitleTabsRoomTests).
            double room = (Place(window, (FrameworkElement)window.FindName("CaptionPanel")).Left - Place(window, third).Left) / scale - 8;
            if (room >= 212) Check(window, first, second, third);
            else Assert.False(window.TabsInTitleBar);
        }
        window.ApplyAppScale(1);

        // The tool search box takes its room from the strip beside it and gives it back.
        PaneTiling.Settle(window);
        window.Activate();
        ToolSearchBox.Open(window);
        PaneTiling.Settle(window);
        Assert.True(window.TabsInTitleBar);
        Assert.True(Place(window, third.TabBar).Right <= Place(window, (FrameworkElement)window.FindName("ToolSearchBox")).Left + 1);
        RightToLeftWindowScenario.Capture(window, "title-tabs-tool-search");
        window.ToggleToolSearch();
        PaneTiling.Settle(window);
        Check(window, first, second, third);

        // More tabs than fit go to the arrow, up there as below.
        window.FocusPane(first);
        for (int i = 0; i < 6; i++) window.OpenFolderTabLeft(fixture.Root);
        foreach (var theme in new[] { Theme.SE98, Theme.Dark })
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            Assert.Equal(Visibility.Visible, first.TabOverflowBtn.Visibility);
            Check(window, first, second, third);
            Assert.True(InClient(window, Center(window, first.TabOverflowBtn)));
            RightToLeftWindowScenario.Capture(window, "title-tabs-overflow-" + theme);
        }

        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        PaneTiling.Settle(window);
        Check(window, first, second, third);
        RightToLeftWindowScenario.Capture(window, "title-tabs-arabic");
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void AddTab(MainWindow window, FilePane pane)
    {
        int expected = pane.Tabs.Count + 1;
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.Tabs.Count == expected && pane.Active.IsBrowsing);
        PaneTiling.Settle(window);
    }

    private static Rect Place(MainWindow window, FrameworkElement part)
        => part.TransformToAncestor((Visual)window.Content).TransformBounds(new Rect(part.RenderSize));

    /// <summary>Each pane's strip is up there, above its own pane, clear of everything else in the title bar.</summary>
    private static void Check(MainWindow window, params FilePane[] panes)
    {
        Assert.True(window.TabsInTitleBar);
        // The whole row: 98SE's tabs run on past the bar with their feet, over the page's edge.
        var bar = Place(window, (FrameworkElement)window.FindName("TitleBarGrid"));
        var logo = Place(window, (FrameworkElement)window.FindName("TitleLogoPanel"));
        var caption = Place(window, (FrameworkElement)window.FindName("CaptionPanel"));
        foreach (var pane in panes)
        {
            Rect strip = Place(window, pane.TabBar), page = Place(window, pane.ResultsPane);
            Assert.True(strip.Top >= bar.Top - 0.6 && strip.Bottom <= bar.Bottom + 0.6, "strip " + strip + " title bar " + bar);
            Assert.True(strip.Left >= logo.Right && strip.Right <= caption.Left, "strip " + strip + " between " + logo + " and " + caption);
            Assert.True(strip.Left >= page.Left - 2 && strip.Right <= page.Right + 2, "strip " + strip + " page " + page);
            Assert.True(Math.Abs(page.Top - strip.Bottom) <= 4, "strip " + strip + " page " + page);

            // A tab answers the mouse, and the empty part of its strip is still the window's caption.
            Assert.True(InClient(window, Center(window, (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active))));
            Assert.True(InClient(window, Center(window, pane.NewTabBtn)));
            double tabsEnd = Place(window, pane.TabStripHost).Right, buttons = Place(window, pane.NewTabBtn).Left;
            if (pane.TabOverflowBtn.Visibility != Visibility.Visible && buttons - tabsEnd > 20)Assert.False(InClient(window, new Point((tabsEnd + buttons) / 2, strip.Top + strip.Height / 2)));
        }
    }

    private static Point Center(MainWindow window, FrameworkElement part)
    {
        Rect at = Place(window, part);
        return new Point(at.X + at.Width / 2, at.Y + at.Height / 2);
    }

    // What WindowChrome asks before it calls a point the caption.
    private static bool InClient(MainWindow window, Point at)
        => ((UIElement)window.Content).InputHitTest(at) is DependencyObject hit && WindowChrome.GetIsHitTestVisibleInChrome((IInputElement)hit);
}
