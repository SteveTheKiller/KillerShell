using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A disk's figure is how much of the time it was busy, however many requests waited for it at once.</summary>
public sealed class DiskActiveTimeTests
{
    [Fact]
    public async Task ManyRequestsAtOnceNeverCountAsMoreThanTheWholeTime()
    {
        const FileOptions unbuffered = (FileOptions)0x20000000;   // FILE_FLAG_NO_BUFFERING, so each read reaches the disk
        string file = Path.Combine(Path.GetTempPath(), "KillerShell-disk-" + Guid.NewGuid().ToString("N"));
        const int size = 64 << 20, block = 1 << 20;
        File.WriteAllBytes(file, new byte[size]);
        using var stop = new CancellationTokenSource();
        var readers = Enumerable.Range(0, 24).Select(index => Task.Factory.StartNew(() =>
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read, block, unbuffered);
            var bytes = new byte[block];
            stream.Position = index * 2L * block;
            while (!stop.IsCancellationRequested) if (stream.Read(bytes, 0, block) == 0) stream.Position = 0;
        }, TaskCreationOptions.LongRunning)).ToArray();
        try
        {
            using var source = new PerformanceQuery();
            source.Read();
            var busiest = new List<double>();
            for (int i = 0; i < 3; i++)
            {
                await Task.Delay(700);
                var active = source.Read()!.All(PerformanceMetric.DiskActive);
                Assert.NotEmpty(active);
                Assert.All(active, disk => Assert.InRange(disk.Value, 0, 100));
                busiest.Add(active.Values.Max());
            }
            Assert.True(busiest.Max() > 30, "busiest disk: " + string.Join(", ", busiest));
        }
        finally
        {
            stop.Cancel();
            await Task.WhenAll(readers);
            File.Delete(file);
        }
    }
}

/// <summary>The disk box at the top and the disk's own graph below show the same seconds.</summary>
[Trait("Category", "Window")]
public sealed class PerformanceDiskGraphTests
{
    [Fact]
    public Task TheTwoDiskGraphsStayInStepAndTheTopOneSaysWhatItShows()
        => RuntimeComponentProcess.Run(nameof(PerformanceDiskGraphScenario));
}

public static class PerformanceDiskGraphScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;
    private const double Megabyte = 1024 * 1024;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        PerformanceMonitorControl.CanBeSeen = _ => true;
        var hardware = new PerformanceHardwareInfo("-", "-", "-", "-", 32, 8, 16, 3000,
            [new PerformanceDiskInfo("0 C:", "Demo disk", ["C:"])], [], []);
        var control = new PerformanceMonitorControl(_ => Task.FromResult(hardware), null, new CountingDisk());
        var window = new Window { Content = control, Width = 1000, Height = 650, ShowInTaskbar = false, ShowActivated = false, WindowStyle = WindowStyle.None };
        try
        {
            window.Show();
            Pump(6500);
            var top = Samples(Field(Field(control, "_sumDisk"), "Trace"), 0);
            var tile = ((IEnumerable)Field(control, "_diskTiles")).Cast<object>().Single();
            var graph = ((Array)Field(tile, "BigGraphs")).GetValue(0)!;
            var reads = Samples(graph, 0);
            Assert.True(top.Count > 4, top.Count + " samples");
            // The third reading has no figure for the disk, and every later one still stands under its own second.
            Assert.Equal(top.Select(percent => percent / 10), reads.Select(bytes => bytes / Megabyte));

            var note = (TextBlock)Field(Field(Field(control, "_sumDisk"), "Header"), "_note");
            Assert.EndsWith((string)app.FindResource("Str_Perf_ActiveTime"), new System.Windows.Documents.TextRange(note.ContentStart, note.ContentEnd).Text);
            Assert.True(note.IsVisible && note.ActualWidth > 0);
            app.Resources["Str_Perf_ActiveTime"] = new string('a', 60);   // no room for both, and the name alone stays whole
            Pump(300);
            Assert.False(note.IsVisible);
        }
        finally { control.Shutdown(); window.Close(); app.Shutdown(); }
    }

    private static List<double> Samples(object sparkline, int series) => [.. ((List<double>[])Field(sparkline, "_seriesSamples"))[series]];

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

    private sealed class CountingDisk : IPerformanceSource
    {
        private int _reads;
        public string? Error => null;
        public PerformanceReading? Read()
        {
            var reading = new PerformanceReading();
            if (++_reads == 3) return reading;
            reading.Set(PerformanceMetric.DiskActive, "0 C:", _reads * 10);
            reading.Set(PerformanceMetric.DiskRead, "0 C:", _reads * Megabyte);
            reading.Set(PerformanceMetric.DiskWrite, "0 C:", 0);
            return reading;
        }
        public void Dispose() { }
    }
}
