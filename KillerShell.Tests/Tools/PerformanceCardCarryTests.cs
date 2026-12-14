using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// A Performance card carried over the page moves the others out of its way as it goes, the way a card menu's
/// tiles do: the page always shows where it will land. Replayed through the control's own carry steps, slowly,
/// across cards of different heights, so a pair of cards that trade places back and forth shows up here.
/// </summary>
[Trait("Category", "Window")]
public sealed class PerformanceCardCarryTests
{
    [Fact]
    public Task CarriedCardRearrangesThePageLiveAndKeepsItOnDrop()
        => RuntimeComponentProcess.Run(nameof(PerformanceCardCarryScenario));
}

public static class PerformanceCardCarryScenario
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
        // This machine's own hardware: every machine has a CPU and memory card. Waited for until the page stops
        // changing, so the scan finishing cannot rebuild it under the carry.
        ShellWindowFixture.PumpUntil(() => perf.TestCardBounds("cpu") != null && perf.TestCardBounds("ram") != null);
        Settle(window, 1500);
        perf.IsHitTestVisible = false;   // the real pointer, if it rests here, has no button down and would call the carry off

        string start = perf.TestPanelPicture();
        var ram = perf.TestCardBounds("ram")!.Value;
        var cpu = perf.TestCardBounds("cpu")!.Value;
        Assert.True(cpu.Height > 0 && ram.Height > 0, "the cards were not laid out");
        Assert.True(ram.Left > cpu.Left, "memory does not start beside the CPU");

        // Called off: memory carried onto the CPU card, then Escape. The page goes back as it was and nothing is saved.
        perf.TestPickUp("ram", new Point(ram.Left + 40, ram.Top + 12));
        perf.TestCarryTo(new Point(cpu.Left + 40, cpu.Top + 10));
        Settle(window, 250);
        Assert.NotEqual(start, perf.TestPanelPicture());
        perf.TestDrop(commit: false);
        Settle(window, 250);
        Assert.Equal(start, perf.TestPanelPicture());
        Assert.True(string.IsNullOrEmpty(ThemeManager.GetSetting("PerformanceLayout")), "a called-off carry saved a layout");

        // A slow carry from memory's header to the top of the CPU card, two points a step, reading the page after
        // every step. Each picture it shows is new: none comes back after another has been shown.
        var from = new Point(ram.Left + 40, ram.Top + 12);
        var to = new Point(cpu.Left + 40, cpu.Top + 10);
        perf.TestPickUp("ram", from);
        var shown = new List<string> { perf.TestPanelPicture() };
        int steps = (int)Math.Ceiling((to - from).Length / 2);
        for (int i = 1; i <= steps; i++)
        {
            var at = from + (to - from) * ((double)i / steps);
            perf.TestCarryTo(at);
            window.UpdateLayout();
            string now = perf.TestPanelPicture();
            if (now != shown[shown.Count - 1]) shown.Add(now);
        }
        Assert.True(shown.Count >= 2, "the page never moved while the card was carried");
        Assert.Equal(shown.Count, shown.Distinct().Count());

        // Dropped: the page stays as it was last shown, and that is what is saved.
        string carried = perf.TestPanelPicture();
        perf.TestDrop(commit: true);
        Settle(window, 250);
        Assert.Equal(carried, perf.TestPanelPicture());
        string saved = ThemeManager.GetSetting("PerformanceLayout") ?? "";
        Assert.Contains("order.panels=ram", saved);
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
