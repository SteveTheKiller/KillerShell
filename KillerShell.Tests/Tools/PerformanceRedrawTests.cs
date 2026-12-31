using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>How often the Performance page draws in a second. Every number it changes lays the page out again, which costs far
/// more than moving a graph, so neither may follow the screen's refresh rate.</summary>
[Trait("Category", "Window")]
public sealed class PerformanceRedrawTests
{
    [Fact]
    public Task TheGraphsAndTheNumbersKeepTheirOwnPace()
        => RuntimeComponentProcess.Run(nameof(PerformanceRedrawScenario));
}

public static class PerformanceRedrawScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        PerformanceMonitorControl.GraphicsCard = true;
        PerformanceMonitorControl.CanBeSeen = _ => true;
        var control = new PerformanceMonitorControl(_ => Task.FromResult(PerformanceHardwareInfo.Empty), null, new BusySource());
        var window = new Window { Content = control, Width = 900, Height = 650, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            window.Show();
            Pump(3500);
            var tiles = ((IEnumerable)control.GetType().GetField("_tiles", Inside)!.GetValue(control)!).Cast<object>().ToList();
            var cpu = tiles[0];
            object state = Field(cpu, "State");
            var slide = (TranslateTransform)Field(Field(state, "AggregateGraph"), "_slide");
            var number = (TextBlock)Field(cpu, "TileSummaryText");

            int slides = 0, numbers = 0;
            slide.Changed += (_, _) => slides++;
            var text = DependencyPropertyDescriptor.FromProperty(TextBlock.TextProperty, typeof(TextBlock));
            text.AddValueChanged(number, (_, _) => numbers++);

            var watch = Stopwatch.StartNew();
            Pump(4000);
            double seconds = watch.Elapsed.TotalSeconds;
            Assert.InRange(slides / seconds, 12, 26);
            Assert.InRange(numbers / seconds, 4, 12);

            // Nobody looking: each reading lands once.
            PerformanceMonitorControl.CanBeSeen = _ => false;
            Pump(1500);
            slides = numbers = 0;
            watch.Restart();
            Pump(3000);
            seconds = watch.Elapsed.TotalSeconds;
            Assert.InRange(slides / seconds, 0, 1.5);
            Assert.InRange(numbers / seconds, 0, 1.5);
        }
        finally { control.Shutdown(); window.Close(); app.Shutdown(); }
    }

    private static object Field(object of, string name)
        => of.GetType().GetField(name, Inside)?.GetValue(of) ?? of.GetType().GetProperty(name, Inside)!.GetValue(of)!;

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    // Swings from one end to the other, so there is always a digit to change.
    private sealed class BusySource : IPerformanceSource
    {
        private bool _high;
        public string? Error => null;
        public PerformanceReading? Read()
        {
            _high = !_high;
            var reading = new PerformanceReading();
            reading.Set(PerformanceMetric.Processor, "_Total", _high ? 97 : 3);
            reading.Set(PerformanceMetric.MemoryAvailable, "", _high ? 20000 : 4000);
            return reading;
        }
        public void Dispose() { }
    }
}
