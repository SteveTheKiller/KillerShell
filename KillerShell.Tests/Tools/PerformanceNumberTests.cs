using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The number in a tile on top of Performance has the room of its widest reading and stands at the end of it, so neither
/// the decimal point nor the unit moves as digits come and go. The page is laid out without a window.
/// </summary>
public sealed class PerformanceNumberTests
{
    [Fact]
    public Task TheUnitStaysWhereItIsWhateverTheNumber() => RuntimeComponentProcess.Run(nameof(PerformanceNumberScenario), 120000);
}

public static class PerformanceNumberScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var wrong = new List<string>();
        foreach (var (theme, font) in new[] { (Theme.Dark, ""), (Theme.SE98, ""), (Theme.Dark, "Corbel") })   // Corbel's digits differ in width
        {
            ThemeManager.Apply(theme);
            if (font.Length > 0) app.Resources["MonoFont"] = new FontFamily(font);
            foreach (double scale in new[] { 1, 1.25, 1.5 })
                foreach (var mode in new[] { TextFormattingMode.Display, TextFormattingMode.Ideal })   // as it is, and at another app size
                    foreach (var way in new[] { FlowDirection.LeftToRight, FlowDirection.RightToLeft })
                        foreach (double width in new[] { 900.0, 640 })   // at 640 the numbers are smaller
                            Check(theme, font, scale, mode, way, width);
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong.Take(20)));

        void Check(Theme theme, string font, double scale, TextFormattingMode mode, FlowDirection way, double width)
        {
            var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000, [new PerformanceDiskInfo("0 C:", "Disk", ["C:"])], [], ["Adapter"]);
            var page = new PerformanceMonitorControl(_ => Task.FromResult(hardware)) { FlowDirection = way, UseLayoutRounding = true };
            VisualTreeHelper.SetRootDpi(page, new DpiScale(scale, scale));
            TextOptions.SetTextFormattingMode(page, mode);
            typeof(PerformanceMonitorControl).GetMethod("BuildTiles", Inside)!.Invoke(page, [hardware]);
            string where = $"{theme} {font} {scale * 100}% {mode} {way} {width}";
            foreach (var (tile, readings) in new[]
            {
                ("_sumNet", new[] { "3.9 KB/s", "1.1 KB/s", "41.9 KB/s", "999.9 KB/s" }),
                ("_sumCpu", ["5 %", "42 %", "11 %", "100 %"]), ("_sumRam", ["5 %", "42 %", "100 %"]), ("_sumDisk", ["5 %", "42 %", "100 %"]),
            })
            {
                object shown = typeof(PerformanceMonitorControl).GetField(tile, Inside)!.GetValue(page)!;
                object header = shown.GetType().GetField("Header", Inside)!.GetValue(shown)!;
                var value = (TextBlock)shown.GetType().GetField("Value", Inside)!.GetValue(shown)!;
                var icon = (FrameworkElement)header.GetType().GetField("_icon", Inside)!.GetValue(header)!;
                var at = new List<(double Point, double Unit, double Icon, double Width)>();
                foreach (string reading in readings)
                {
                    header.GetType().GetMethod("Show", Inside)!.Invoke(header, [reading]);
                    page.Measure(new Size(width, 900));
                    page.Arrange(new Rect(0, 0, width, 900));
                    page.UpdateLayout();
                    var runs = value.Inlines.OfType<Run>().ToArray();
                    Assert.Equal(reading, runs[0].Text + runs[1].Text);
                    int point = runs[0].Text.IndexOf('.');
                    at.Add((point < 0 ? 0 : Left(runs[0], point), Left(runs[1], 0), icon.TranslatePoint(new Point(), page).X, ((FrameworkElement)header).ActualWidth));
                }
                foreach (var (what, places) in new[] { ("point", at.Select(x => x.Point)), ("unit", at.Select(x => x.Unit)), ("icon", at.Select(x => x.Icon)), ("width", at.Select(x => x.Width)) })
                    if (places.Max() - places.Min() > 0.05) wrong.Add($"{where} {tile} {what}: {string.Join(", ", readings.Zip(places, (reading, x) => $"{reading} {x:0.00}"))}");

                double Left(Run run, int letter)
                    => value.TranslatePoint(run.ContentStart.GetPositionAtOffset(letter).GetCharacterRect(LogicalDirection.Forward).TopLeft, (UIElement)header).X;
            }
            var cut = PerformanceFit.Clipped(page, skip: part => part is TextBlock text && !text.Inlines.OfType<Run>().Skip(1).Any());
            if (cut.Count > 0) wrong.Add(where + " cut: " + string.Join(", ", cut));
        }
    }
}
