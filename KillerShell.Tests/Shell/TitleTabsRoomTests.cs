using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Three panes across a maximized window on a screen 1920 wide keep their tabs in the title bar up to 125% app zoom. At
/// 150% the last one has 207 units left beside the window's buttons, less than a tab, the arrow and the new tab button need,
/// and the tabs of all three go back above their panes. The window is laid out in a native window that is never shown.</summary>
[Trait("Category", "Window")]
[Collection(NativeAccessibilityCollection.Name)]
public sealed class TitleTabsRoomTests
{
    [Fact]
    public Task TheTabsLeaveTheTitleBarWhenAStripWouldBeTooNarrow() => RuntimeComponentProcess.Run(nameof(TitleTabsRoomScenario), 240000);
}

public static class TitleTabsRoomScenario
{
    // A tab at its narrowest, the arrow and the new tab button.
    private const double Least = 160 + 26 + 26;

    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "1" });
        var window = it.Window;
        for (int i = 0; i < 5; i++) window.NewTab_Click(window, new RoutedEventArgs());
        using var screen = new HwndSource(new HwndSourceParameters("TitleTabsRoomTests") { Width = 1920, Height = 1040, WindowStyle = 0 });
        screen.RootVisual = it.Content;
        window.WindowState = WindowState.Maximized;
        PaneTiling.Settle(window);
        var first = window.Pane;
        var tabs = first.Tabs.ToArray();
        var second = Beside(first, 1);
        var third = Beside(second, 2);

        foreach (double zoom in new[] { 1.0, 1.1, 1.25, 1.5, 1.25 })
        {
            window.ApplyAppScale(zoom);
            PaneTiling.Settle(window);
            Assert.Equal(zoom < 1.5, window.TabsInTitleBar);
            Rect title = Place((FrameworkElement)window.CaptionPanel.Parent), buttons = Place(window.CaptionPanel);
            foreach (var pane in new[] { first, second, third })
            {
                Rect strip = Place(pane.TabBar), page = Place(pane.ResultsPane);
                string where = $"{zoom:P0}: strip {strip}, title bar {title}, buttons {buttons}, page {page}";
                Assert.True(pane.TabBar.ActualWidth >= Least, where);
                Assert.True(Math.Abs(page.Top - strip.Bottom) <= 4, where);
                if (zoom < 1.5) Assert.True(strip.Bottom <= title.Bottom + 0.6 && strip.Right <= buttons.Left, where);
                else Assert.True(strip.Top >= title.Bottom - 2, where);
            }
        }

        FilePane Beside(FilePane pane, int tab)
        {
            PaneTiling.Drop(window, tabs[tab], pane, 0.95, 0.5);
            window.NewTab_Click(window, new RoutedEventArgs());
            PaneTiling.Settle(window);
            return window.Pane;
        }

        Rect Place(FrameworkElement part) => part.TransformToAncestor(window.RootGrid).TransformBounds(new Rect(part.RenderSize));
    }
}
