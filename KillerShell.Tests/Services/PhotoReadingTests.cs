using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Terminal;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal
{
    /// <summary>98SE draws small folders with art of their own, and a row must match the tree beside it at every scale.</summary>
    public static class SmallFolderScenario
    {
        public static void Run()
        {
            var app = RuntimeComponentProcess.StartApplication();
            try
            {
                app.Resources["UseDialogCaption"] = true;
                var small = IconCache.For(@"C:\a\b", 16, isDirectory: true);
                Assert.NotSame(small, IconCache.For(@"C:\a\b", 32, isDirectory: true));
                var row = new Image();
                foreach (double scale in new[] { 1, 1.25, 1.5, 2, 3 })
                {
                    row = Row(scale);
                    Fill(row, @"C:\a\b", folder: true);
                    Assert.Same(small, row.Source);
                    var tree = new PixelImage { Source = small };   // MainWindow.xaml
                    VisualTreeHelper.SetRootDpi(tree, new DpiScale(scale, scale));
                    Assert.True(Drawn(tree, scale).SequenceEqual(Drawn(row, scale)), $"at {scale:P0} a folder in a row isn't drawn as the tree draws it");
                }

                // A row is handed another file as the list scrolls, and that file's icon is smoothed as before.
                Fill(row, @"C:\a\file.zip", folder: false);
                Assert.Equal(BitmapScalingMode.HighQuality, RenderOptions.GetBitmapScalingMode(row));

                // A file KillerShell opens gets a page from the same pack, and a tile gets the large one. Here the
                // program is PowerShell, which opens .psc1 files.
                Assert.Equal(16, ((BitmapSource)IconCache.For("page.psc1", 16)!).PixelWidth);
                Assert.Equal(96, ((BitmapSource)IconCache.For("page.psc1", 96)!).PixelWidth);
            }
            finally { app.Shutdown(); }
        }

        /// <summary>A row's icon as the list makes it (FilePane.xaml), on a monitor at this scale.</summary>
        private static Image Row(double scale)
        {
            var icon = new FrameworkElementFactory(typeof(PixelImage));
            icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            var template = new DataTemplate { VisualTree = icon };
            template.Seal();
            var row = (Image)template.LoadContent();
            VisualTreeHelper.SetRootDpi(row, new DpiScale(scale, scale));
            return row;
        }

        private static void Fill(Image row, string path, bool folder)
        {
            TileArt.SetIsDirectory(row, folder);
            TileArt.SetSize(row, 16);
            TileArt.SetPath(row, path);
        }

        private static byte[] Drawn(Image image, double scale)
        {
            image.Width = image.Height = 16;
            image.Measure(new Size(16, 16));
            image.Arrange(new Rect(0, 0, 16, 16));
            int side = (int)(16 * scale);
            var picture = new RenderTargetBitmap(side, side, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
            picture.Render(image);
            var pixels = new byte[side * side * 4];
            picture.CopyPixels(pixels, side * 4, 0);
            Assert.Contains(pixels, b => b != 0);
            return pixels;
        }
    }
}

namespace KillerShell.Tests.Services
{
/// <summary>How many photos are kept, and when the details pane's picture is read again.</summary>
public sealed class PhotoReadingTests
{
    [Fact]
    public System.Threading.Tasks.Task ASmallFolderIsTheSameInTheListAsInTheTree()
        => RuntimeComponentProcess.Run(nameof(SmallFolderScenario));

    private static BitmapSource Picture(int side)
    {
        var picture = BitmapSource.Create(side, side, 96, 96, PixelFormats.Gray8, null, new byte[side * side], side);
        picture.Freeze();
        return picture;
    }

    [Fact]
    public void ThePhotoUsedLongestAgoGoesWhenTheCacheIsFull()
    {
        var cache = new PhotoCache(100_000);   // room for two of 40,000 bytes
        cache.Add("a", 100, 1, Picture(100));
        cache.Add("b", 100, 1, Picture(100));
        Assert.True(cache.TryGet("a", 100, 1, out _));
        cache.Add("c", 100, 1, Picture(100));

        Assert.True(cache.TryGet("a", 100, 1, out _));
        Assert.False(cache.TryGet("b", 100, 1, out _));
        Assert.True(cache.TryGet("c", 100, 1, out _));
    }

    [Fact]
    public void APhotoIsKeptPerSizeAndPerSaveAndTheLargestCanStandIn()
    {
        var cache = new PhotoCache(1_000_000);
        var large = Picture(200);
        cache.Add(@"C:\a.png", 200, 1, large);
        cache.Add(@"C:\a.png", 100, 1, Picture(100));
        cache.Add(@"C:\broken.png", 100, 1, null);

        Assert.False(cache.TryGet(@"C:\a.png", 150, 1, out _));
        Assert.False(cache.TryGet(@"C:\a.png", 200, 2, out _));
        Assert.Same(large, cache.Largest(@"c:\A.png", 1));
        Assert.Null(cache.Largest(@"C:\a.png", 2));
        Assert.True(cache.TryGet(@"C:\broken.png", 100, 1, out var none));
        Assert.Null(none);
    }

    [Fact]
    public void ThePictureStandingInWhileAPhotoIsReadIsNeverReadItself()
    {
        string file = Path.Combine(Path.GetTempPath(), "ks-photo-" + Guid.NewGuid().ToString("N") + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Picture(300)));
        using (var to = File.Create(file)) encoder.Save(to);
        try
        {
            Assert.Same(IconCache.For("missing.png", 128), IconCache.StandIn(file, 128));
            var tile = IconCache.For(file, 96);
            Assert.Same(tile, IconCache.StandIn(file, 128));
        }
        finally { File.Delete(file); }
    }

    /// <summary>Photos used to be read by the interface thread as their rows scrolled in, so a folder of them stood still
    /// for seconds.</summary>
    [Fact]
    public void ARowThatScrollsInShowsAnIconUntilItsPhotoIsRead()
    {
        string first = PhotoFile(), second = PhotoFile();
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var row = new Image();
                VisualTreeHelper.SetRootDpi(row, new DpiScale(1, 1));
                TileArt.SetSize(row, 64);
                var icon = IconCache.For("missing.png", 64);
                TileArt.SetPath(row, first);
                Assert.Same(icon, row.Source);

                // The row is handed another file before the first one is ready, and only the last one may show.
                TileArt.SetPath(row, second);
                Assert.Same(icon, row.Source);
                var until = DateTime.UtcNow.AddSeconds(10);
                while (ReferenceEquals(row.Source, icon) && DateTime.UtcNow < until)
                    Dispatcher.CurrentDispatcher.Invoke(() => Thread.Sleep(5), DispatcherPriority.Background);
                Assert.Same(IconCache.For(second, 64), row.Source);
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Same(IconCache.For(second, 64), row.Source);

                // One that has been read shows at once.
                var again = new Image();
                VisualTreeHelper.SetRootDpi(again, new DpiScale(1, 1));
                TileArt.SetSize(again, 64);
                TileArt.SetPath(again, second);
                Assert.Same(row.Source, again.Source);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        File.Delete(first);
        File.Delete(second);
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static string PhotoFile()
    {
        string file = Path.Combine(Path.GetTempPath(), "ks-photo-" + Guid.NewGuid().ToString("N") + ".png");
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(Picture(300)));
        using var to = File.Create(file);
        encoder.Save(to);
        return file;
    }

    // The details strip can be dragged much larger than it opens, and its picture grows with it.
    [Theory]
    [InlineData(0, 0, 1, 220)]          // before the first layout
    [InlineData(200, 140, 1, 220)]
    [InlineData(200, 140, 1.5, 330)]
    [InlineData(221, 158, 1, 330)]      // in steps, so a drag doesn't read it at every pixel
    [InlineData(330, 236, 1, 330)]
    [InlineData(300, 700, 1.25, 963)]   // the strip at the side is higher than wide
    public void ADetailsPictureIsReadAtTheSizeItIsDrawn(double width, double height, double scale, int pixels)
        => Assert.Equal(pixels, ScaledPicture.PixelsFor(new Size(width, height), 220, scale));

    [Fact]
    public void ThePictureIsReadOncePerScaleAndALateAnswerIsDropped()
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var asked = new List<(int Pixels, Action<BitmapSource?> Answer)>();
                var shown = new List<int>();
                var image = new Image();
                VisualTreeHelper.SetRootDpi(image, new DpiScale(1, 1));
                var picture = new ScaledPicture(image, scale => (int)(220 * scale), (px, answer) => asked.Add((px, answer)), p => shown.Add(p.PixelWidth));
                image.DpiChanged += (_, _) => picture.Refresh();
                picture.Refresh();
                image.Measure(new Size(300, 300));   // raises DpiChanged with the same scale
                Assert.Single(asked);

                VisualTreeHelper.SetRootDpi(image, new DpiScale(1.5, 1.5));   // before the first one was ready
                Assert.Equal(330, asked[1].Pixels);
                asked[1].Answer(Picture(330));
                asked[0].Answer(Picture(220));
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Assert.Equal([330], shown);
                Assert.Equal(2, asked.Count);
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }
}
}
