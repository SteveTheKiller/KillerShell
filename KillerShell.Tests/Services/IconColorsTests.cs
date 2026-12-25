using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>An icon in a color is the black one with the color put on (Resources\icons\color\LAYERS.md). Opens no window.</summary>
public sealed class IconColorsTests
{
    [Fact]
    public Task EveryColorIsTheOneItsDotShows() => RuntimeComponentProcess.Run(nameof(IconColorsScenario), 120000);

    /// <summary>The icons were drawn in every color, and those drawings are what the app has to show. They are too large for this
    /// repository, so this runs where the icon set is.</summary>
    [IconSetFact]
    public Task EveryIconIsItsDrawingInEveryColorAndSize() => RuntimeComponentProcess.Run(nameof(IconDrawingsScenario), 300000);
}

internal static class IconSet
{
    internal static string Folder => Environment.GetEnvironmentVariable("KILLER_ICON_SET")
        ?? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "plans", "killervibes", "icon-handoff", "family-icons-killer");
}

public sealed class IconSetFactAttribute : FactAttribute
{
    public IconSetFactAttribute() { if (!Directory.Exists(Path.Combine(IconSet.Folder, "small-colors"))) Skip = "The Killer icon set isn't on this PC. KILLER_ICON_SET says where it is."; }
}

public static class IconColorsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            Assert.Equal((9, 52), (FolderColors.All.Length, FolderColors.Icons.Count));
            foreach (var (color, top, bottom) in FolderColors.All)
                foreach (string icon in FolderColors.Icons)
                {
                    string name = FolderColors.FileOf(icon, color);
                    foreach (int size in PixelArt.Drawn) Assert.Equal((name, size), (name, ((BitmapSource?)PixelArt.Picture(name, size))?.PixelWidth ?? 0));
                    var picture = (BitmapSource)PixelArt.Picture(name, 512)!;
                    Assert.Equal((name, 512, 512, true), (PixelArt.NameOf(picture)!, picture.PixelWidth, picture.PixelHeight, picture.IsFrozen));
                    // The color goes on once. After that a list that scrolls gets the same picture again.
                    Assert.Same(picture, PixelArt.Picture(name, 512));
                    Assert.Same(PixelArt.Picture(name, 16), PixelArt.Picture(name, 16));
                    // High and low on it, clear of the drips, the outline and what is drawn on it.
                    if (icon == "folder_icon")
                    {
                        Near(top, picture, 160, 109, name);
                        Near(bottom, picture, 320, 397, name);
                    }
                    else if (icon.EndsWith("_document_icon", StringComparison.Ordinal))
                    {
                        Near(top, picture, 154, 90, name);
                        Near(bottom, picture, 342, 442, name);
                    }
                }
            Assert.NotNull(IconColors.Make("small/teal_bin_full_icon_16"));
            // Drives and tools have no color, and neither has a name nobody drew.
            foreach (string name in new[] { "blue_drive_icon", "blue_nothing_icon", "small/blue_drive_icon_16" }) Assert.Null(IconColors.Make(name));
        }
        finally { app.Shutdown(); }
    }

    private static void Near(string wanted, BitmapSource picture, int x, int y, string file)
    {
        var bytes = new byte[4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bytes, 4, 0);
        var color = (Color)ColorConverter.ConvertFromString(wanted);
        int off = new[] { bytes[2] - color.R, bytes[1] - color.G, bytes[0] - color.B }.Max(Math.Abs);
        Assert.True(off <= 12, $"{file} is {bytes[2]},{bytes[1]},{bytes[0]} at {x},{y}, and its dot is {wanted}.");
    }
}

public static class IconDrawingsScenario
{
    // How far a pixel may be from the drawing, of 255: the furthest one, the share of 100 that is more than 4 off, and the average.
    // Measured when the layers were made. The drawings are at most 256 colors each, which put them as far from what was drawn.
    private static readonly Dictionary<int, (double Most, double Share, double Average)> Allowed = new()
    {
        [16] = (2, 0, .05), [20] = (2, 0, .05), [24] = (2, 0, .05), [30] = (17, .35, .60), [32] = (15, .28, .61),
        [36] = (13, .21, .58), [40] = (16, .33, .58), [48] = (15, .26, .57), [512] = (29, .78, .73),
    };

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var wrong = new List<string>();
            int compared = 0;
            foreach (int size in PixelArt.Drawn.Append(512))
            {
                double most = 0, sum = 0, share = 0, pixels = 0;
                string worst = "";
                foreach (var (color, _, _) in FolderColors.All)
                    foreach (string icon in FolderColors.Icons)
                    {
                        string name = FolderColors.FileOf(icon, color), folder = (size == 512 ? color == FolderColors.Black ? "pictures" : "colors" : color == FolderColors.Black ? "small" : "small-colors");
                        var drawn = BitmapFrame.Create(new Uri(Path.Combine(IconSet.Folder, folder, name + (size == 512 ? "" : "_" + size) + ".png")), BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
                        double[] off = Off(Pixels((BitmapSource)PixelArt.Picture(name, size)!, size), Pixels(drawn, size));
                        compared++;
                        if (color == FolderColors.Black && off.Any(each => each > 0)) wrong.Add($"{name} at {size} isn't the file");
                        if (color == FolderColors.Black) continue;
                        double furthest = off.Max();
                        if (furthest > most) (most, worst) = (furthest, name);
                        sum += off.Sum();
                        share += off.Count(each => each > 4.5);
                        pixels += off.Length;
                    }
                var (atMost, atMostShare, average) = Allowed[size];
                string found = $"{size} px: at most {most:0} ({worst}), {100 * share / pixels:0.000} of 100 pixels more than 4 off, {sum / pixels:0.000} on average";
                Console.WriteLine(found);
                if (Math.Round(most) > atMost || 100 * share / pixels > atMostShare || sum / pixels > average) wrong.Add(found);
            }
            Assert.Equal("", string.Join("\n", wrong));
            Assert.Equal(52 * 9 * 9, compared);
        }
        finally { app.Shutdown(); }
    }

    private static byte[] Pixels(BitmapSource picture, int size)
    {
        Assert.Equal((size, size), (picture.PixelWidth, picture.PixelHeight));
        var bytes = new byte[size * size * 4];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(bytes, size * 4, 0);
        return bytes;
    }

    /// <summary>How far each pixel is off, as it shows on black or on white, whichever is more.</summary>
    private static double[] Off(byte[] made, byte[] drawn)
    {
        var off = new double[made.Length / 4];
        for (int i = 0; i < off.Length; i++)
            for (int color = i * 4, alpha = color + 3; color < alpha; color++)
            {
                double onBlack = (made[color] * made[alpha] - drawn[color] * drawn[alpha]) / 255.0;
                off[i] = Math.Max(off[i], Math.Max(Math.Abs(onBlack), Math.Abs(onBlack - made[alpha] + drawn[alpha])));
            }
        return off;
    }
}
