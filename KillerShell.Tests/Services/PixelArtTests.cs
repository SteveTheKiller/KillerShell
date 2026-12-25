using System;
using System.Collections.Generic;
using System.Linq;
using System.Resources;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The Killer icons are drawn pixel for pixel at every size and scale. Opens no window.</summary>
public sealed class PixelArtTests
{
    [Fact]
    public Task AnIconIsItsDrawingPixelForPixel() => RuntimeComponentProcess.Run(nameof(PixelArtScenario), 120000);

    [Theory]
    [InlineData(16, 16, 1)]
    [InlineData(18, 16, 1)]
    [InlineData(25, 24, 1)]
    [InlineData(50, 48, 1)]
    [InlineData(60, 30, 2)]
    [InlineData(64, 32, 2)]
    [InlineData(96, 48, 2)]
    [InlineData(120, 40, 3)]
    [InlineData(256, 32, 8)]
    public void EachSizeIsADrawingTimesAWholeNumber(int pixels, int drawn, int times)
        => Assert.Equal((drawn, times), PixelArt.Fit(pixels));

    /// <summary>Every icon has a drawing in each size, the usual one and 98SE's, or a list would quietly show the large one, shrunk.
    /// The colors have no pictures of their own, only what puts them on, and without that an icon would quietly stay black.</summary>
    [Fact]
    public void EveryIconIsDrawnInEverySize()
    {
        var assembly = typeof(PixelArt).Assembly;
        using var reader = new ResourceReader(assembly.GetManifestResourceStream(assembly.GetName().Name + ".g.resources")!);
        var files = new HashSet<string>();
        for (var each = reader.GetEnumerator(); each.MoveNext();) files.Add((string)each.Key);
        const string Folder = "resources/icons/";
        string[] all = [.. files.Where(file => file.StartsWith(Folder, StringComparison.Ordinal) && file.IndexOf('/', Folder.Length) < 0).Select(file => file.Substring(Folder.Length).Replace(".png", ""))];
        Assert.Equal(65, all.Length);
        var wanted = all.SelectMany(name => new[] { "98/" + name, "small/" + name }).Concat(FolderColors.Icons.Select(name => "color/" + name)).SelectMany(name => PixelArt.Drawn.Select(size => $"{Folder}{name}_{size}.png"))
            .Concat(FolderColors.Icons.Select(name => $"{Folder}color/{name}.png")).ToArray();
        Assert.Equal("", string.Join(" ", wanted.Where(file => !files.Contains(file))));
        Assert.Equal(65 + wanted.Length, files.Count(file => file.StartsWith(Folder, StringComparison.Ordinal) && file.EndsWith(".png", StringComparison.Ordinal)));
        // The pictures from before were one size for all.
        Assert.DoesNotContain(files, file => file.StartsWith(Folder + "98/small_", StringComparison.Ordinal) || file == Folder + "98/folder_icon.png");
    }
}

public static class PixelArtScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            // It starts on a whole pixel wherever it lies: between two, in a scaled app, from right to left, and after it moved.
            foreach (string icon in new[] { "98/folder_icon", "blue_folder_icon" })
            foreach (var (scale, zoom, way) in new[] { (1.0, 1.0, FlowDirection.LeftToRight), (1.25, 1.0, FlowDirection.LeftToRight), (1.5, 1.0, FlowDirection.LeftToRight), (2.0, 1.0, FlowDirection.LeftToRight),
                (1.0, 1.1, FlowDirection.LeftToRight), (1.25, 1.1, FlowDirection.LeftToRight), (1.25, 1.0, FlowDirection.RightToLeft), (1.5, 1.25, FlowDirection.RightToLeft) })
            {
                var part = new PixelImage { Source = PixelArt.Picture(icon, 16), Width = 16, Height = 16, SnapsToDevicePixels = true };
                var page = new Canvas { Width = 40, Height = 30, SnapsToDevicePixels = true, FlowDirection = way, LayoutTransform = new ScaleTransform(zoom, zoom) };
                page.Children.Add(part);
                var all = new Border { Child = page };
                VisualTreeHelper.SetRootDpi(all, new DpiScale(scale, scale));
                foreach (var (x, y) in new[] { (3.3, 5.9), (10.45, 2.2), (4.0, 4.0), (0.6, 7.7) })
                {
                    Canvas.SetLeft(part, x);
                    Canvas.SetTop(part, y);
                    int found = Times((BitmapSource)PixelArt.Picture(icon, (int)Math.Round(16 * scale * zoom))!, Shoot(all, scale));
                    Assert.True(found == 1, $"{icon}: {found} times at {scale} x {zoom}, {way}, {x} and {y}");
                }
            }
        }
        finally { app.Shutdown(); }
    }

    private static BitmapSource Shoot(FrameworkElement all, double scale)
    {
        all.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        all.Arrange(new Rect(all.DesiredSize));
        all.UpdateLayout();
        var shot = new RenderTargetBitmap((int)Math.Ceiling(all.ActualWidth * scale), (int)Math.Ceiling(all.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        shot.Render(all);
        return shot;
    }

    /// <summary>How often a picture is in another, pixel for pixel.</summary>
    private static int Times(BitmapSource picture, BitmapSource all)
    {
        int size = picture.PixelWidth, wide = all.PixelWidth, found = 0;
        int[] part = Pixels(picture), whole = Pixels(all);
        for (int y = 0; y + size <= all.PixelHeight; y++)
            for (int x = 0; x + size <= wide; x++)
                if (Enumerable.Range(0, size * size).All(i => whole[(y + i / size) * wide + x + i % size] == part[i])) found++;
        return found;
    }

    private static int[] Pixels(BitmapSource picture)
    {
        var all = new int[picture.PixelWidth * picture.PixelHeight];
        new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0).CopyPixels(all, picture.PixelWidth * 4, 0);
        return all;
    }
}
