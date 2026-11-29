using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The divider between the Performance panel columns moves live and stops at each column's floor,
/// and a card's bottom grip grows or shrinks its graphs. Both are saved in the layout setting.
/// Replayed through the control's own drag steps on this machine's own hardware.
/// </summary>
[Trait("Category", "Window")]
public sealed class PerformanceResizeTests
{
    [Fact]
    public Task DividerAndCardHeightsResizeLiveWithLimitsAndAreSaved()
        => RuntimeComponentProcess.Run(nameof(PerformanceResizeScenario));
}

public static class PerformanceResizeScenario
{
    public static void Run()
    {
        ThemeManager.ApplyAccent(Theme.TrashPolka, Accent.Red);
        ThemeManager.Apply(Theme.TrashPolka);
        ThemeManager.SetSetting("PerformanceLayout", "");
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 900;
        var pane = (FilePane)window.FindName("LeftPane");
        window.FocusPane(pane);
        window.OpenPerformanceMonitor();
        ShellWindowFixture.PumpUntil(() => pane.Active?.Perf != null);
        var perf = pane.Active!.Perf!;
        ShellWindowFixture.PumpUntil(() => perf.TestCardBounds("cpu") != null && perf.TestColumnWidths().Length == 2);
        Settle(window, 1500);

        // Every grip owns the middle of the gap it sits on, so the gap the eye aims at is the handle.
        Assert.Empty(perf.TestGripMisses());

        // The divider, dragged right, widens the left column and narrows the right, live.
        var before = perf.TestColumnWidths();
        double total = before.Sum();
        perf.TestDragSplit(0, before[0] + 80);
        Settle(window, 200);
        var after = perf.TestColumnWidths();
        Assert.Equal(before[0] + 80, after[0], 1);
        Assert.Equal(total, after.Sum(), 1);
        Assert.Contains("split.2=", ThemeManager.GetSetting("PerformanceLayout") ?? "");

        // Dragged past either end, it stops at the column's floor.
        perf.TestDragSplit(0, total + 500);
        Settle(window, 200);
        Assert.Equal(PerformanceMonitorControl.SplitFloor, perf.TestColumnWidths()[1], 1);
        perf.TestDragSplit(0, -500);
        Settle(window, 200);
        Assert.Equal(PerformanceMonitorControl.SplitFloor, perf.TestColumnWidths()[0], 1);

        // The CPU card's grip: down 60 makes its graph 60 taller, and up past half stops at half.
        double designed = perf.TestGraphHeights("cpu").Sum();
        perf.TestDragHeight("cpu", 60);
        Settle(window, 200);
        Assert.Equal(designed + 60, perf.TestGraphHeights("cpu").Sum(), 1);
        Assert.Contains("height=cpu:60", ThemeManager.GetSetting("PerformanceLayout") ?? "");
        perf.TestDragHeight("cpu", -5000);
        Settle(window, 200);
        Assert.Equal(designed / 2, perf.TestGraphHeights("cpu").Sum(), 1);
    }

    private static void Settle(Window window, int ms = 900)
    {
        var until = DateTime.UtcNow.AddMilliseconds(ms);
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
}
