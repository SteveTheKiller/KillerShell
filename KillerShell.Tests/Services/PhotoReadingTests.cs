using System;
using System.Collections.Generic;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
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
                VisualTreeHelper.SetRootDpi(row, new DpiScale(2, 2));
                TileArt.SetIsDirectory(row, true);
                TileArt.SetSize(row, 16);
                TileArt.SetPath(row, @"C:\a\b");
                Assert.Same(small, row.Source);
            }
            finally { app.Shutdown(); }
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
