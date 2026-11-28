using System;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Shell;

// The active tab's foot curves (Controls/TabSurfaceBorder.cs), laid out and rendered off-screen at 125%. No window is
// created. The same checks guard KillerPDF's RetroTabBorder (KillerPDF.Tests/RetroTabBorderTests.cs).
public sealed class TabFootCurveTests
{
    [Fact]
    public void TheSideStopsWhereTheFootsCurveStartsAtEveryAppSize() => OnSta(() =>
    {
        // Steve 2026-11-27: off 100% the outline's straight side ran on down past the row where the foot's curve
        // leaves it, a straight line beside the curve. The side ends where the curve starts, which carries it on.
        var bitmap = Render(new Thickness(0));
        Color At(int x, int y)
        {
            var pixel = new byte[4];
            bitmap.CopyPixels(new Int32Rect(x, y, 1, 1), pixel, 4, 0);
            return Color.FromArgb(pixel[3], pixel[2], pixel[1], pixel[0]);
        }

        // Radius 8 on a 30-row tab: the curve leaves each side at row 22 and is clear of the side column from row 26,
        // device row 32.5 at 125%. Below that the side's columns (device 0-1 on the left, 248-249 on the right) are
        // the face, with none of the outline left.
        for (int y = 33; y <= 36; y++)
            foreach (int x in new[] { 1, 248, 249 })
            {
                Color c = At(x, y);
                Assert.True(c.B - c.R < 24, $"The side runs on below the curve's start at device ({x}, {y}): {c}.");
            }
        // Above the curve the side is still drawn.
        Assert.True(At(249, 20).B > 200, $"The side above the curve is {At(249, 20)}.");
    });

    [Fact]
    public void BelowTheCurvesStartTheSideIsTheFaceWithNoSeamOffAWholePixel() => OnSta(() =>
    {
        // Steve 2026-11-27: the side column and the stretch beside it were filled apart. Where they met mid-pixel the
        // strip showed through, a dark line straight down beside the curve. Nudged half a device pixel at 125%, the
        // right side column ends on device 250.5, so that pixel is half side column and half beside it.
        var bitmap = Render(new Thickness(0.4, 0, 0, 0));
        var pixel = new byte[4];
        // Device rows 34-36 are below where the curve leaves the side and clear of the curve at device column 250.
        for (int y = 34; y <= 36; y++)
        {
            bitmap.CopyPixels(new Int32Rect(250, y, 1, 1), pixel, 4, 0);
            Assert.True(pixel[0] >= 235 && pixel[1] >= 235 && pixel[2] >= 235,
                $"The face beside the side at device (250, {y}) is ({pixel[2]}, {pixel[1]}, {pixel[0]}), not white.");
        }
    });

    // A 200-wide white tab with 8px tops and a blue outline on a black strip, at 125%.
    private static RenderTargetBitmap Render(Thickness margin)
    {
        var tab = new TabSurfaceBorder
        {
            CornerRadius = new CornerRadius(8, 8, 0, 0),
            BorderThickness = new Thickness(1, 1, 1, 0),
            Padding = new Thickness(12, 3, 5, 3),
            Background = Brushes.White,
            BorderBrush = new SolidColorBrush(Color.FromRgb(0, 0, 255)),
            Width = 200,
            Margin = margin,
            HorizontalAlignment = HorizontalAlignment.Left,
            Child = new Grid(),
        };
        var host = new Grid { Width = 220, Height = 30, Background = Brushes.Black, LayoutTransform = new ScaleTransform(1.25, 1.25) };
        host.Children.Add(tab);
        host.Measure(new Size(275, 37.5));
        host.Arrange(new Rect(0, 0, 275, 37.5));
        var bitmap = new RenderTargetBitmap(275, 38, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(host);
        return bitmap;
    }

    private static void OnSta(Action test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try { test(); }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The STA test timed out.");
        if (failure is not null)
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
