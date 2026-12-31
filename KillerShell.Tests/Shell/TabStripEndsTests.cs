using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The first and the last tab of a full strip are whole: in 98SE the last one has its gray and its black right edge at
/// every window width and app zoom, and in the other themes the open one's shadow isn't cut off where the strip ends. The
/// window is built and never shown.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class TabStripEndsTests
{
    [Fact]
    public Task TheLast98SeTabHasItsRightEdgeAtEveryWidth() => RuntimeComponentProcess.Run(nameof(RetroStripEndScenario), 240000);

    [Fact]
    public Task TheOpenTabsShadowIsWholeAtBothEnds() => RuntimeComponentProcess.Run(nameof(ShadedStripEndsScenario), 240000);
}

/// <summary>A window with more tabs than fit.</summary>
internal static class FullStrip
{
    internal static void With(Theme theme, Action<RailWindow, FilePane, List<string>> test)
    {
        var faults = new List<string>();
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["Theme"] = theme.ToString() });
        for (int i = 0; i < 8; i++) it.Window.NewTab_Click(it.Window, new RoutedEventArgs());
        // Only a title that doesn't fit asks for its whole tab, down to the half pixel.
        foreach (var tab in it.Window.Pane.Tabs) tab.Title = "A folder whose name is longer than its tab";
        test(it, it.Window.Pane, faults);
        Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults.Take(40)));
    }

    /// <summary>The pane's pixels in its own units, which the app zoom doesn't blur.</summary>
    internal static Func<int, int, Color> Pixels(FilePane pane)
    {
        int wide = (int)Math.Ceiling(pane.ActualWidth), high = 60;
        var bitmap = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var pixels = new byte[wide * high * 4];
        bitmap.CopyPixels(pixels, wide * 4, 0);
        return (x, y) => Color.FromArgb(pixels[(y * wide + x) * 4 + 3], pixels[(y * wide + x) * 4 + 2], pixels[(y * wide + x) * 4 + 1], pixels[(y * wide + x) * 4]);
    }

    internal static Rect Place(FrameworkElement part, FilePane pane) => part.TransformToAncestor(pane).TransformBounds(new Rect(part.RenderSize));

    internal static Rect Tab(FilePane pane, bool last)
    {
        var shown = pane.Tabs.Where(tab => tab.IsStripVisible).ToList();
        return Place((FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(last ? shown.Last() : shown[0]), pane);
    }
}

public static class RetroStripEndScenario
{
    public static void Run() => FullStrip.With(Theme.SE98, (it, pane, faults) =>
    {
        int full = 0;
        foreach (double zoom in new[] { 1.0, 1.1, 1.25, 1.5 })
        {
            it.Window.ApplyAppScale(zoom);
            it.Room = new Size(900, 600);
            it.Settle(200);
            // From four tabs at their narrowest to four at their widest.
            double narrow = 900 + (694 - pane.ActualWidth) * zoom;
            for (int width = (int)narrow; width < narrow + 22 * zoom; width++)
            {
                it.Room = new Size(width, 600);
                it.Settle(100);
                Rect tab = FullStrip.Tab(pane, last: true), next = FullStrip.Place(pane.TabOverflowBtn, pane);
                if (tab.Right > next.Left - 10) full++;
                var at = FullStrip.Pixels(pane);
                int y = (int)(tab.Top + tab.Height / 2);
                var row = Enumerable.Range((int)tab.Right - 6, 12).Select(x => at(x, y)).ToList();
                int gray = row.FindIndex(color => color == Color.FromRgb(128, 128, 128));
                if (gray < 0 || row[gray + 1] != Colors.Black) faults.Add($"{zoom:P0}, {width} wide: the last tab ends at {tab.Right} and the next button starts at {next.Left}. There it is {string.Join(" ", row.Select(color => color.R))}");
                else if ((int)tab.Right - 6 + gray + 1 >= next.Left) faults.Add($"{zoom:P0}, {width} wide: the last tab's edge runs into the next button");
            }
        }
        Assert.True(full > 40, "The tabs hardly ever fill the strip: " + full);
    });
}

public static class ShadedStripEndsScenario
{
    public static void Run() => FullStrip.With(Theme.Light, (it, pane, faults) =>
    {
        it.Window.Resources["GrainOpacity"] = 0.0;
        foreach (double zoom in new[] { 1.0, 1.1 })
        {
            it.Window.ApplyAppScale(zoom);
            // The strip is full at these widths, so that nothing but the tab's own room is beside it.
            foreach (int width in new[] { 740, 792, 900 })
                foreach (bool last in new[] { false, true })
                {
                    it.Room = new Size(width, 600);
                    it.Settle(100);
                    it.Window.SwitchToTab(last ? pane.Tabs.Last(tab => tab.IsStripVisible) : pane.Tabs.First(tab => tab.IsStripVisible));
                    it.Settle(200);
                    Rect tab = FullStrip.Tab(pane, last);
                    // The shadow is darkest at the tab's foot.
                    int x = last ? (int)Math.Ceiling(tab.Right) + 2 : (int)tab.Left - 3, y = (int)(tab.Bottom - tab.Height / 4);
                    int with = Light(x, y, pane);
                    it.Window.Resources["PaneShadowOpacity"] = 0.0;
                    it.Settle(100);
                    int without = Light(x, y, pane);
                    it.Window.Resources.Remove("PaneShadowOpacity");
                    // A cut tab's edge leans, so at this height it can be a pixel or two away. Cut off, the shadow is 0 here.
                    if (without - with < 6) faults.Add($"{zoom:P0}, {width} wide: beside the {(last ? "last" : "first")} tab the light goes from {without} to {with}");
                }
        }
    });

    // From the window, because the first tab's shadow falls outside its pane.
    private static int Light(int x, int y, FilePane pane)
    {
        var host = (FrameworkElement)Window.GetWindow(pane).Content;
        var picture = Views.Picture(host);
        Point at = pane.TranslatePoint(new Point(x + 0.5, y + 0.5), host);
        var pixel = new byte[4];
        picture.CopyPixels(new Int32Rect((int)at.X, (int)at.Y, 1, 1), pixel, 4, 0);
        return pixel[1];
    }
}
