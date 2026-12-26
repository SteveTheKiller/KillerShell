using System;
using System.Collections.Generic;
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

/// <summary>A gray button can be told from whatever it stands on, in every theme and with every accent. Draws the theme's
/// brushes into pictures, so no window opens.</summary>
public sealed class GrayButtonFaceTests
{
    [Fact]
    public Task AGrayButtonIsLighterThanWhateverItStandsOn() => RuntimeComponentProcess.Run(nameof(GrayButtonFaceScenario), 120000);
}

public static class GrayButtonFaceScenario
{
    // Steps of lightness (CIE L*), where 0 is black and 100 is white.
    private const double Apart = 8, HoverApart = 2.5;

    // The lowest contrast any theme's delete button has. On a face as light as the gray button's it would be lower.
    private const double RedWords = 3.58;

    // The window and the dialogs, cards and bars, panes and lists, flyouts and menus, About's panel, and the file picker.
    private static readonly string[] Surfaces =
    [
        "BackgroundBrush", "OverlayWindowBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush",
        "ContentPaneBrush", "ListPaneBrush", "MenuBackgroundBrush", "BgFlyout", "AboutPanelBrush", "FileDialogPaneBrush",
    ];

    private static readonly Dictionary<Brush, Color[]> Drawn = [];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        ThemeManager.GetSetting = key => key == "FilmGrain" ? "0" : null;
        var faults = new List<string>();
        try
        {
            var looks = from Theme theme in Enum.GetValues(typeof(Theme))
                        from Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null]
                        select (theme, accent);
            foreach (var (theme, accent) in looks)
            {
                ThemeManager.LoadDict(theme, accent);
                string name = $"{theme} {accent}";
                // 98SE's button is told apart by the bevel's black edge and Trash Polka's by its gray outline.
                string face = theme switch { Theme.SE98 => "BevelOuterDarkBrush", Theme.TrashPolka => "ChipEdgeBrush", _ => "ChipFaceBrush" };
                foreach (string surface in Surfaces)
                    AtLeast(Distance(face, surface), Apart, $"{name}: {face} on {surface}");

                // A delete button's red words, on the face that DangerPaint gives it.
                var delete = new Button();
                DangerPaint.Apply(delete);
                if (delete.Resources["OutlineFaceBrush"] is SolidColorBrush { Color.A: 255 } red)
                    AtLeast(Words("DangerRed", Pixels(red)), RedWords, $"{name}: the red words of a delete button");
                if (theme == Theme.SE98) continue;

                AtLeast(Words("TextBrush", Pixels(Of("ChipFaceBrush"))), 4.5, $"{name}: the words on it");
                if (theme == Theme.TrashPolka) continue;    // the pointer takes its artwork away and leaves a gray
                foreach (string other in new[] { "ButtonFaceBrush", "IconButtonFaceBrush" })
                    if (Pixels(Of(other))[0] != Pixels(Of("ChipFaceBrush"))[0]) faults.Add($"{name}: {other} isn't the gray button's");
                AtLeast(Distance("ChipHoverFaceBrush", "ChipFaceBrush"), HoverApart, $"{name}: the change under the pointer");
                AtLeast(Words("TextBrush", Pixels(Of("ChipHoverFaceBrush"))), 4.5, $"{name}: the words under the pointer");
            }
            Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults));
        }
        finally { app.Shutdown(); }

        void AtLeast(double is_, double least, string what)
        {
            if (is_ < least) faults.Add($"{what}: {is_:0.00}, and {least} is the least");
        }
    }

    private static Brush Of(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>How far apart two brushes are where they come closest. A gradient counts with every color it has.</summary>
    private static double Distance(string one, string other)
    {
        double[] others = [.. Pixels(Of(other)).Select(Lightness)];
        return Pixels(Of(one)).Select(Lightness).Min(l => others.Min(o => Math.Abs(l - o)));
    }

    private static double Words(string text, Color[] behind) => behind.Min(b => ColorContrast.Contrast(Pixels(Of(text))[0], b));

    private static double Lightness(Color c)
    {
        double y = ColorContrast.Luminance(c);
        return y > 216.0 / 24389 ? 116 * Math.Pow(y, 1.0 / 3) - 16 : y * 24389 / 27;
    }

    private static Color[] Pixels(Brush brush)
    {
        if (Drawn.TryGetValue(brush, out var known)) return known;
        const int size = 64;
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen()) draw.DrawRectangle(brush, null, new Rect(0, 0, size, size));
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[size * size * 4];
        picture.CopyPixels(pixels, size * 4, 0);
        return Drawn[brush] = [.. Enumerable.Range(0, size * size).Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4])).Distinct()];
    }
}
