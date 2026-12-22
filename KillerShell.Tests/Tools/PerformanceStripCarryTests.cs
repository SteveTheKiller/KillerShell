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
/// A top strip box carried along the strip and dropped leaves every box once, at full strength, with no
/// picture of the carried box left drawn over the page. Replayed through the control's own carry steps.
/// </summary>
[Trait("Category", "Window")]
public sealed class PerformanceStripCarryTests
{
    [Fact]
    public Task StripBoxCarriedAndDroppedLeavesEveryBoxOnce()
        => RuntimeComponentProcess.Run(nameof(PerformanceStripCarryScenario));
}

public static class PerformanceStripCarryScenario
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
        ShellWindowFixture.PumpUntil(() => perf.TestStripBounds("cpu") != null && perf.TestStripBounds("ram") != null);
        Settle(window, 1500);
        perf.IsHitTestVisible = false;   // the real pointer, if it rests here, has no button down and would call the carry off

        string start = perf.TestStripPicture();
        var ids = start.Split('|');
        Assert.Equal(ids.Length, ids.Distinct().Count());

        // Memory carried slowly to the left half of the CPU box, then dropped.
        var ram = perf.TestStripBounds("ram")!.Value;
        var cpu = perf.TestStripBounds("cpu")!.Value;
        var from = new Point(ram.Left + 30, ram.Top + 12);
        var to = new Point(cpu.Left + 10, cpu.Top + 12);
        perf.TestPickUp("ram", from, strip: true);
        // The box is second in the strip, so its picture must not be taken from the strip's start.
        var carried = (System.Windows.Media.Imaging.BitmapSource)perf.TestCarriedPicture!;
        var pixels = new byte[carried.PixelWidth * carried.PixelHeight * 4];
        carried.CopyPixels(pixels, carried.PixelWidth * 4, 0);
        int drawn = Enumerable.Range(0, pixels.Length / 4).Count(i => pixels[i * 4 + 3] > 0);
        Assert.True(drawn > pixels.Length / 4 * 0.9, $"{drawn} of {pixels.Length / 4} pixels of the carried box are drawn");
        int steps = (int)Math.Ceiling((to - from).Length / 2);
        for (int i = 1; i <= steps; i++)
        {
            perf.TestCarryTo(from + (to - from) * ((double)i / steps));
            window.UpdateLayout();
            var now = perf.TestStripPicture().Split('|');
            Assert.Equal(ids.Length, now.Length);
            Assert.Equal(now.Length, now.Distinct().Count());
        }
        perf.TestDrop(commit: true);
        Settle(window, 300);

        var after = perf.TestStripPicture().Split('|');
        Assert.Equal("ram", after[0]);
        Assert.Equal(ids.OrderBy(id => id), after.OrderBy(id => id));
        Assert.Equal((0, 0), perf.TestDragLeftovers());

        // And back again, by its right half: still once each, nothing left drawn.
        ram = perf.TestStripBounds("ram")!.Value;
        cpu = perf.TestStripBounds("cpu")!.Value;
        perf.TestPickUp("ram", new Point(ram.Left + 30, ram.Top + 12), strip: true);
        perf.TestCarryTo(new Point(cpu.Right - 10, cpu.Top + 12));
        perf.TestDrop(commit: true);
        Settle(window, 300);
        after = perf.TestStripPicture().Split('|');
        Assert.Equal(ids.OrderBy(id => id), after.OrderBy(id => id));
        Assert.Equal((0, 0), perf.TestDragLeftovers());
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
