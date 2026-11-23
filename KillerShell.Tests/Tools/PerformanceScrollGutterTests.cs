using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The Performance panels' scrollbar lies over the cards' 8px right gutter, so the cards end where the summary
/// strip's tiles end instead of 12px short of them. 98SE has no gutter and keeps its Win98 bar in a column.
/// </summary>
[Trait("Category", "Window")]
public sealed class PerformanceScrollGutterTests
{
    [Fact]
    public Task PanelsScrollBarSitsInTheGutterSoCardsLineUpWithTheStrip()
        => RuntimeComponentProcess.Run(nameof(PerformanceScrollGutterScenario));
}

public static class PerformanceScrollGutterScenario
{
    private const BindingFlags Any = BindingFlags.NonPublic | BindingFlags.Instance;

    public static void Run()
    {
        ThemeManager.ApplyAccent(Theme.TrashPolka, Accent.Red);
        ThemeManager.Apply(Theme.TrashPolka);
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1100;
        window.Height = 520;
        var pane = (FilePane)window.FindName("LeftPane");
        window.FocusPane(pane);
        window.OpenPerformanceMonitor();
        ShellWindowFixture.PumpUntil(() => pane.Active?.Perf != null);
        var perf = pane.Active!.Perf!;
        var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000, [], ["Adapter"], []);
        typeof(PerformanceMonitorControl).GetMethod("BuildTiles", Any)!.Invoke(perf, new object[] { hardware });
        Settle(window);

        var scroller = (ScrollViewer)typeof(PerformanceMonitorControl).GetField("_panelsScroller", Any)!.GetValue(perf)!;
        var strip = (FrameworkElement)typeof(PerformanceMonitorControl).GetField("_summaryStrip", Any)!.GetValue(perf)!;
        var panels = (FrameworkElement)typeof(PerformanceMonitorControl).GetField("_panels", Any)!.GetValue(perf)!;
        Assert.True(scroller.ScrollableHeight > 0, "the panels do not scroll at this height, so the bar is not shown");
        var bar = (ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar", scroller);

        // Trash Polka: the bar is 8 wide at the scroller's right edge, and the cards end where the strip's tiles end.
        Assert.Equal(Visibility.Visible, bar.Visibility);
        Assert.Equal(8, bar.ActualWidth, 1);
        Assert.Equal(Right(scroller, perf), Right(bar, perf), 1);
        Assert.Equal(RightmostCell(strip, perf), RightmostCell(panels, perf), 1);
        var thumb = Descendants(bar).OfType<Border>().First(b => b.Name == "thumbBorder");
        Assert.Equal(4, thumb.ActualWidth, 1);

        // 98SE: no gutter to lie in, so its 16px bar keeps its own column beside the cards.
        ThemeManager.Apply(Theme.SE98);
        Settle(window);
        bar = (ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar", scroller);
        Assert.Equal(1, Grid.GetColumn(bar));
        Assert.Equal(16, bar.ActualWidth, 1);
        Assert.True(RightmostCell(panels, perf) <= Right(bar, perf) - bar.ActualWidth + 0.5, "98SE cards run under the bar");

        // And back: the gutter placement returns with the theme.
        ThemeManager.Apply(Theme.TrashPolka);
        Settle(window);
        bar = (ScrollBar)scroller.Template.FindName("PART_VerticalScrollBar", scroller);
        Assert.Equal(0, Grid.GetColumn(bar));
        Assert.Equal(8, bar.ActualWidth, 1);
    }

    private static double Right(FrameworkElement e, Visual root)
        => e.TransformToAncestor(root).TransformBounds(new Rect(e.RenderSize)).Right;

    private static double RightmostCell(FrameworkElement container, Visual root)
        => Descendants(container).OfType<Border>()
            .Where(b => ThemeMotif.GetCell(b) && b.IsVisible && b.ActualWidth > 40 && b.ActualHeight > 40)
            .Max(b => Right(b, root));

    private static void Settle(Window window)
    {
        var until = DateTime.UtcNow.AddMilliseconds(900);
        while (DateTime.UtcNow < until)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            System.Threading.Thread.Sleep(20);
        }
        window.UpdateLayout();
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var d in Descendants(child)) yield return d;
        }
    }
}
