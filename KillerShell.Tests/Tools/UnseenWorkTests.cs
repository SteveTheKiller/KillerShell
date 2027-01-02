using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Services;
using KillerShell.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Nothing is read or drawn for a window that nobody can see, and it is up to date at once when somebody can.</summary>
[Trait("Category", "Window")]
public sealed class UnseenWorkTests
{
    [Fact]
    public Task TheProcessListRestsWhileNobodyCanSeeIt() => RuntimeComponentProcess.Run(nameof(UnseenProcessListScenario), 90000);

    [Fact]
    public Task PerformanceDrawsNothingWhileNobodyCanSeeItAndHasNoGapAfterward() => RuntimeComponentProcess.Run(nameof(UnseenPerformanceScenario), 90000);

    [Fact]
    public Task ATerminalWithoutTheKeyboardIsNotDrawnForItsCursor() => RuntimeComponentProcess.Run(nameof(RestingCursorScenario), 60000);
}

public static class UnseenProcessListScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        bool seen = true;
        SeenWatch.CanBeSeen = _ => seen;
        var list = new ProcessListControl();
        var window = Shown(list);
        try
        {
            PerformanceCutScenario.Pump(4000);
            Assert.True(list.Refreshes > 0, "The list never refreshed.");
            foreach (var (name, hide, show) in new (string, Action, Action)[]
            {
                ("covered", () => seen = false, () => seen = true),
                ("minimized", () => window.WindowState = WindowState.Minimized, () => window.WindowState = WindowState.Normal),
                ("in the tray", window.Hide, window.Show),
            })
            {
                hide();
                PerformanceCutScenario.Pump(300);
                int before = list.Refreshes;
                PerformanceCutScenario.Pump(4000);
                Assert.True(list.Refreshes == before, $"{name}: the list refreshed {list.Refreshes - before} times.");
                show();
                PerformanceCutScenario.Pump(900);
                Assert.True(list.Refreshes > before, name + ": the list didn't refresh when it could be seen again.");
            }
        }
        finally { list.Shutdown(); window.Close(); app.Shutdown(); }
    }

    internal static Window Shown(UIElement content)
    {
        var window = new Window { Content = content, Width = 900, Height = 700, ShowInTaskbar = false, WindowStyle = WindowStyle.None };
        window.Show();
        return window;
    }
}

public static class UnseenPerformanceScenario
{
    private const BindingFlags Inside = PerformanceCutScenario.Inside;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        bool seen = true;
        SeenWatch.CanBeSeen = _ => seen;
        var hardware = new PerformanceHardwareInfo("Demo processor", "Demo memory", "-", "-", 32, 8, 16, 3600,
            [new PerformanceDiskInfo("0 C:", "Demo disk", ["C:"])], [], ["Demo adapter"]);
        var counting = new Counting();
        var page = new PerformanceMonitorControl(_ => Task.FromResult(hardware), null, counting);
        var window = UnseenProcessListScenario.Shown(page);
        try
        {
            PerformanceCutScenario.Pump(3500);
            object tile = typeof(PerformanceMonitorControl).GetField("_sumCpu", Inside)!.GetValue(page)!;
            object trace = tile.GetType().GetField("Trace", Inside)!.GetValue(tile)!;
            int Points() => ((MetricHistory)trace.GetType().GetField("_history", Inside)!.GetValue(trace)!).Series[0].Count;
            foreach (var (name, hide, show) in new (string, Action, Action)[]
            {
                ("covered", () => seen = false, () => seen = true),
                ("minimized", () => window.WindowState = WindowState.Minimized, () => window.WindowState = WindowState.Normal),
            })
            {
                hide();
                PerformanceCutScenario.Pump(1500);   // what was on its way lands
                int layouts = 0, read = counting.Count, points = Points();
                void Laid(object? sender, EventArgs e) => layouts++;
                page.LayoutUpdated += Laid;
                PerformanceCutScenario.Pump(3500);
                page.LayoutUpdated -= Laid;
                Assert.True(counting.Count >= read + 3, name + ": nothing was read.");
                Assert.True(Points() == points && layouts == 0, $"{name}: {Points() - points} new points, laid out {layouts} times.");
                show();
                PerformanceCutScenario.Pump(700);
                int missing = counting.Count - Points();
                Assert.True(missing is >= 0 and <= 1, $"{name}: {missing} of {counting.Count} readings are missing from the graph.");
            }
        }
        finally { page.Shutdown(); window.Close(); app.Shutdown(); }
    }

    private sealed class Counting : IPerformanceSource
    {
        private readonly PerformanceCutScenario.Waves _waves = new();
        internal volatile int Count;
        public string? Error => null;
        public PerformanceReading? Read() { var read = _waves.Read(); Count++; return read; }
        public void Dispose() => _waves.Dispose();
    }
}

public static class RestingCursorScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var terminal = new TerminalControl(TerminalProfile.PowerShell().Skin);
        var button = new Button { Content = "Elsewhere", Height = 30 };
        var panel = new DockPanel();
        DockPanel.SetDock(button, Dock.Bottom);
        panel.Children.Add(button);
        panel.Children.Add(terminal);
        var window = UnseenProcessListScenario.Shown(panel);
        try
        {
            terminal.StartDemo("C:\\>");
            window.Activate();
            Assert.True(terminal.Focus() && terminal.IsKeyboardFocusWithin, "The terminal didn't get the keyboard.");
            PerformanceCutScenario.Pump(800);
            Assert.True(Drawn() >= 3, "The cursor doesn't blink in the terminal with the keyboard.");
            button.Focus();
            PerformanceCutScenario.Pump(800);
            int drawn = Drawn();
            Assert.True(drawn == 0, $"Without the keyboard the terminal was drawn {drawn} times in 3 seconds.");
        }
        finally { window.Close(); app.Shutdown(); }

        // Drawing a control again is a layout pass.
        int Drawn()
        {
            int count = 0;
            void Laid(object? sender, EventArgs e) => count++;
            terminal.LayoutUpdated += Laid;
            PerformanceCutScenario.Pump(3000);
            terminal.LayoutUpdated -= Laid;
            return count;
        }
    }
}
