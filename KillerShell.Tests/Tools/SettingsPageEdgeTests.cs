using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>98SE's settings page stands up from the window with the kit's raised edge. Laid out and drawn without a window.</summary>
public sealed class SettingsPageEdgeTests
{
    [Fact]
    public Task TheSettingsPageHasTheKitsRaisedEdge() => RuntimeComponentProcess.Run(nameof(SettingsPageEdgeScenario), 120000);
}

public static class SettingsPageEdgeScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var pc = new PretendPc();
            ThemeManager.LoadDict(Theme.SE98, Accent.Blue);
            string seen = "";
            bool raised = true;
            foreach (double scale in new[] { 1, 1.25, 1.5 })
            {
                var look = new SettingsLook("time");
                VisualTreeHelper.SetRootDpi((Visual)look.Dialog.Content, new DpiScale(scale, scale));
                foreach (var part in look.Parts<UIElement>()) part.InvalidateMeasure();
                look.Settle();
                var page = (Grid)look.Dialog.Body.Parent;
                var picture = Views.Picture(page, scale);
                Views.Write(picture, $"page-edge-{scale * 100:0}");
                seen += $"{scale * 100:0}: {Edge(picture)}; ";
                raised &= page.Children.OfType<RaisedEdge>().Any(edge => edge.Visibility == Visibility.Visible);
                look.Close();
            }
            Assert.True(raised, "the page has no raised edge of the kit's, and draws " + seen);
            // From the outer edge inwards: black, then dark gray at the foot, and white, then light gray at the left.
            Assert.Equal("100: 000000 808080, FFFFFF DFDFDF; 125: 000000 808080, FFFFFF DFDFDF; 150: 000000 808080 808080, FFFFFF FFFFFF DFDFDF DFDFDF; ", seen);

            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            var dark = new SettingsLook("time");
            Assert.Equal(Visibility.Collapsed, Assert.Single(((Grid)dark.Dialog.Body.Parent).Children.OfType<RaisedEdge>()).Visibility);
            dark.Close();
        }
        finally { app.Shutdown(); }
    }

    /// <summary>The colors of the foot and the left edge, from outside in, up to the page's own. The scroll bar covers the right one.</summary>
    private static string Edge(BitmapSource picture)
    {
        var bgra = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        return Line(back => new Int32Rect(10, bgra.PixelHeight - 1 - back, 1, 1)) + ", " + Line(back => new Int32Rect(back, bgra.PixelHeight / 2, 1, 1));

        string Line(Func<int, Int32Rect> at)
        {
            var colors = Enumerable.Range(0, 6).Select(back =>
            {
                var pixel = new byte[4];
                bgra.CopyPixels(at(back), pixel, 4, 0);
                return $"{pixel[2]:X2}{pixel[1]:X2}{pixel[0]:X2}";
            });
            return string.Join(" ", colors.TakeWhile(color => color != "C0C0C0"));
        }
    }
}
