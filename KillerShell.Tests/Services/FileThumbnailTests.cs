using System;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>Pictures of videos and documents come from another process, and whatever that process does, the
/// caller gets an answer. The pretend ones here are small PowerShell programs with no window.</summary>
public sealed class FileThumbnailTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-thumbs-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Theory]
    [InlineData(@"C:\a\paper.pdf", false, 96, true)]
    [InlineData(@"C:\a\paper.PDF", false, 48, true)]
    [InlineData(@"C:\a\paper.pdf", false, 32, false)]     // too small to tell one page from another
    [InlineData(@"C:\a\folder.pdf", true, 96, false)]
    [InlineData(@"C:\a\photo.jpg", false, 96, false)]     // the window draws pictures itself
    [InlineData(@"C:\a\program.lnk", false, 96, false)]
    [InlineData(@"C:\a\none.ks-no-such-type", false, 96, false)]
    [InlineData(@"C:\a\LICENSE", false, 96, false)]
    [InlineData("", false, 96, false)]
    public void OnlyFilesWithAPictureToShowAreAskedFor(string path, bool folder, int px, bool wanted)
        => Assert.Equal(wanted, FileThumbnails.Wanted(path, folder, px));

    [Theory]
    [InlineData(48, 1.0, 96)]
    [InlineData(96, 1.0, 96)]
    [InlineData(96, 1.25, 256)]
    [InlineData(220, 1.0, 256)]
    [InlineData(256, 1.5, 512)]
    [InlineData(256, 3.0, 512)]
    public void SizesAreSharedSoZoomingDoesNotAskForEachOne(int px, double scale, int expected)
        => Assert.Equal(expected, FileThumbnails.Bucket(px, scale));

    [Fact]
    public void APictureWithNoTransparencyAtAllIsSolid()
    {
        var picture = FileThumbnails.Picture(1, 1, [10, 20, 30, 0])!;
        Assert.Equal(PixelFormats.Bgr32, picture.Format);
        Assert.True(picture.IsFrozen);
    }

    [Fact]
    public void TransparencyIsKeptWhicheverWayItWasStored()
    {
        Assert.Equal(PixelFormats.Pbgra32, FileThumbnails.Picture(1, 2, [10, 20, 30, 128, 0, 0, 0, 0])!.Format);
        Assert.Equal(PixelFormats.Bgra32, FileThumbnails.Picture(1, 1, [200, 20, 30, 128])!.Format);
    }

    [Theory]
    [InlineData(0, 4)]
    [InlineData(5000, 1)]
    [InlineData(-1, 1)]
    public void ASizeThatMakesNoSenseIsNotAPicture(int width, int height)
        => Assert.Null(FileThumbnails.Picture(width, height, [1, 2, 3, 4]));

    [Fact]
    public void AnAnswerIsDrawnAndRemembered()
    {
        int started = 0;
        using var thumbnails = Pretend(() => started++, Answer);
        string file = Make("a.pdf");
        Assert.Equal(2, Ask(thumbnails, file)!.PixelWidth);
        Assert.NotNull(thumbnails.Cached(file, 96));
        Assert.NotNull(Ask(thumbnails, file));
        Assert.Equal(1, started);
    }

    [Fact]
    public void AHelperThatHangsIsEndedAndTheNextFileGetsAFreshOne()
    {
        int started = 0;
        using var thumbnails = Pretend(() => started++, () => started == 1 ? "Start-Sleep 60" : Answer());
        var clock = Stopwatch.StartNew();
        Assert.Null(Ask(thumbnails, Make("stuck.pdf")));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(30), clock.Elapsed.ToString());
        Assert.NotNull(Ask(thumbnails, Make("fine.pdf")));
        Assert.Equal(2, started);
    }

    [Fact]
    public void ATypeThatKeepsBreakingTheHelperIsLeftAlone()
    {
        int started = 0;
        using var thumbnails = Pretend(() => started++, () => "exit 5");
        for (int file = 0; file < 4; file++) Assert.Null(Ask(thumbnails, Make($"bad{file}.pdf")));
        Assert.Equal(2, started);
    }

    [Fact]
    public void ARequestNobodyWantsAnyMoreIsNotRun()
    {
        int started = 0;
        using var thumbnails = Pretend(() => started++, Answer);
        using var answered = new ManualResetEventSlim();
        var ticket = thumbnails.Load(Make("first.pdf"), 96, _ => answered.Set());
        bool second = false;
        var dropped = thumbnails.Load(Make("second.pdf"), 96, _ => second = true);
        dropped.Cancel();
        Assert.True(answered.Wait(30000));
        Assert.NotNull(Ask(thumbnails, Make("third.pdf")));
        Assert.False(second);
        Assert.False(ticket.Cancelled);
    }

    [Fact]
    public void AFileThatIsNotThereNeverStartsTheHelper()
    {
        int started = 0;
        using var thumbnails = Pretend(() => started++, Answer);
        Assert.Null(Ask(thumbnails, Path.Combine(_folder, "gone.pdf")));
        Assert.Equal(0, started);
    }

    [Fact]
    public void ATileAsksForASharperPictureWhenItsScreensScaleGoesUp()
    {
        string file = Make("a.pdf");
        Exception? failure = null;
        var before = FileThumbnails.Shared;
        // Answers with a picture as wide as the size asked for.
        using var thumbnails = Pretend(() => { }, () => "$o.Write([int]$px); $o.Write([int]1); $o.Write((New-Object byte[] ($px*4))); $o.Flush()");
        var thread = new Thread(() =>
        {
            try
            {
                FileThumbnails.Shared = thumbnails;
                var tile = new Image();
                VisualTreeHelper.SetRootDpi(tile, new DpiScale(1, 1));
                TileArt.SetSize(tile, 96);
                TileArt.SetPath(tile, file);
                PumpUntil(() => tile.Source is BitmapSource { PixelWidth: 96, PixelHeight: 1 });

                VisualTreeHelper.SetRootDpi(tile, new DpiScale(1.5, 1.5));
                PumpUntil(() => tile.Source is BitmapSource { PixelWidth: 256, PixelHeight: 1 });
            }
            catch (Exception error) { failure = error; }
            finally { FileThumbnails.Shared = before; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());

        static void PumpUntil(Func<bool> met)
        {
            var clock = Stopwatch.StartNew();
            while (!met())
            {
                Assert.True(clock.Elapsed.TotalSeconds < 15, "the picture never came");
                Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
                Thread.Sleep(20);
            }
        }
    }

    [Fact]
    public void APhotoIsReadAtThePixelsItsTileCoversAndTheOldOneStaysUntilThen() => OnAWindowThread(() =>
    {
        string file = Photo("photo.png");
        var tile = new Image();
        VisualTreeHelper.SetRootDpi(tile, new DpiScale(1, 1));
        TileArt.SetSize(tile, 100);
        TileArt.SetPath(tile, file);
        PumpUntil(() => Wide(tile) == 100);

        VisualTreeHelper.SetRootDpi(tile, new DpiScale(1.5, 1.5));
        Assert.Equal(100, Wide(tile));
        PumpUntil(() => Wide(tile) == 150);

        TileArt.SetSize(tile, 200);
        Assert.Equal(150, Wide(tile));
        PumpUntil(() => Wide(tile) == 300);
    });

    // The app's own zoom draws a tile larger too, and the window hands it down to every picture in it. It moves in steps
    // of 2%, so a photo is read again only at every quarter. An icon has a drawing for its own size and keeps that.
    [Fact]
    public void APhotoIsReadLargerWhenTheAppIsZoomed() => OnAWindowThread(() =>
    {
        string file = Photo("photo.png");
        Image photo = new(), icon = new();
        var window = new Grid { Children = { photo, icon } };
        VisualTreeHelper.SetRootDpi(window, new DpiScale(1, 1));
        TileArt.SetZoom(window, 1.5);
        TileArt.SetSize(photo, 100);
        TileArt.SetPath(photo, file);
        TileArt.SetSize(icon, 32);
        TileArt.SetPath(icon, @"C:\a\file.txt");
        var drawing = icon.Source;
        PumpUntil(() => Wide(photo) == 150);

        TileArt.SetZoom(window, 1.98);
        Assert.Equal(150, Wide(photo));   // stays until the next is ready
        PumpUntil(() => Wide(photo) == 200);
        var shown = photo.Source;
        TileArt.SetZoom(window, 2);
        TileArt.SetZoom(window, 1.8);
        Assert.Same(shown, photo.Source);
        Assert.Same(drawing, icon.Source);

        // Smaller than 100% there is nothing to gain, and the photo stays as sharp as it was.
        TileArt.SetZoom(window, 0.7);
        PumpUntil(() => Wide(photo) == 100);
    });

    // A list that shows another folder lets its tiles go, and out of the window they have no zoom.
    [Fact]
    public void ATileThatLeavesAZoomedWindowReadsNothing() => OnAWindowThread(() =>
    {
        string file = Photo("photo.png");
        var tile = new Image();
        var window = new Grid { Children = { tile } };
        VisualTreeHelper.SetRootDpi(window, new DpiScale(1, 1));
        TileArt.SetZoom(window, 2);
        TileArt.SetSize(tile, 100);
        TileArt.SetPath(tile, file);
        PumpUntil(() => Wide(tile) == 200);
        var shown = tile.Source;
        File.Delete(file);   // read again, it could only be its type's icon

        window.Children.Clear();
        Assert.Same(shown, tile.Source);
    });

    [Fact]
    public void ATileHandedAnotherFileDropsThePhotoItWasWaitingFor() => OnAWindowThread(() =>
    {
        string first = Photo("first.png"), second = Photo("second.png");
        var tile = new Image();
        VisualTreeHelper.SetRootDpi(tile, new DpiScale(1, 1));
        TileArt.SetSize(tile, 100);
        TileArt.SetPath(tile, first);
        TileArt.SetSize(tile, 200);
        TileArt.SetPath(tile, second);
        PumpUntil(() => Wide(tile) == 200);
        var shown = IconCache.For(second, 200);
        Assert.Same(shown, tile.Source);

        var clock = Stopwatch.StartNew();
        PumpUntil(() => clock.ElapsedMilliseconds > 500);
        Assert.Same(shown, tile.Source);
    });

    // WPF raises DpiChanged on a picture's first measure, whether its scale changed or not.
    [Fact]
    public void ATilesFirstMeasureReadsNothingAgain() => OnAWindowThread(() =>
    {
        string file = Photo("photo.png");
        var tile = new Image();
        VisualTreeHelper.SetRootDpi(tile, new DpiScale(1, 1));
        TileArt.SetSize(tile, 100);
        TileArt.SetPath(tile, file);
        PumpUntil(() => Wide(tile) == 100);
        var shown = tile.Source;
        File.Delete(file);   // read again, it could only be its type's icon

        tile.Measure(new Size(100, 100));
        Assert.Same(shown, tile.Source);
    });

    // Windows has only small art for many types, in the middle of a large empty square. Cropped out of it, these
    // came back 34 by 44 and the like, and drew larger than their neighbors.
    [Fact]
    public void ASmallTilesIconKeepsItsOwnMarginsOnAScaledMonitor() => OnAWindowThread(() =>
    {
        foreach (string type in new[] { ".cer", ".cat", ".chm", ".msc", ".txt", ".zip" })
        {
            var tile = new Image();
            VisualTreeHelper.SetRootDpi(tile, new DpiScale(1.25, 1.25));
            TileArt.SetSize(tile, 48);
            TileArt.SetPath(tile, @"C:\a\file" + type);
            var icon = (BitmapSource)tile.Source;
            Assert.True(icon.PixelWidth == icon.PixelHeight && icon.PixelWidth >= 48, $"{type} is {icon.PixelWidth} by {icon.PixelHeight}");
        }
    });

    private static int Wide(Image tile) => ((BitmapSource)tile.Source).PixelWidth;

    private string Photo(string name)
    {
        string file = Path.Combine(_folder, name);
        var photo = new PngBitmapEncoder();
        photo.Frames.Add(BitmapFrame.Create(BitmapSource.Create(600, 300, 96, 96, PixelFormats.Gray8, null, new byte[600 * 300], 600)));
        using var to = File.Create(file);
        photo.Save(to);
        return file;
    }

    private static void OnAWindowThread(Action body)
    {
        Exception? failure = null;
        var thread = new Thread(() => { try { body(); } catch (Exception error) { failure = error; } });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }

    private static void PumpUntil(Func<bool> met)
    {
        var clock = Stopwatch.StartNew();
        while (!met())
        {
            Assert.True(clock.Elapsed.TotalSeconds < 15, "the picture never came");
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.Background);
            Thread.Sleep(20);
        }
    }

    private static string Answer() => "$o.Write([int]2); $o.Write([int]1); $o.Write([byte[]](1,2,3,255,4,5,6,255)); $o.Flush()";

    private FileThumbnails Pretend(Action starting, Func<string> afterEachRequest) => new(arguments =>
    {
        starting();
        string[] handles = arguments.Split(' ');
        string script = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".ps1");
        File.WriteAllText(script, $$"""
            $i=New-Object IO.BinaryReader (New-Object IO.Pipes.AnonymousPipeClientStream ([IO.Pipes.PipeDirection]::In,'{{handles[1]}}'))
            $o=New-Object IO.BinaryWriter (New-Object IO.Pipes.AnonymousPipeClientStream ([IO.Pipes.PipeDirection]::Out,'{{handles[2]}}'))
            $o.Write([byte]1); $o.Flush()
            while($true){ try { $px=$i.ReadInt32(); $path=$i.ReadString() } catch { exit 0 }
            {{afterEachRequest()}} }
            """);
        return new ProcessStartInfo("powershell.exe", $"-NoProfile -ExecutionPolicy Bypass -File \"{script}\"") { UseShellExecute = false, CreateNoWindow = true };
    }, TimeSpan.FromSeconds(3));

    private string Make(string name)
    {
        string path = Path.Combine(_folder, name);
        File.WriteAllText(path, "x");
        return path;
    }

    private static BitmapSource? Ask(FileThumbnails thumbnails, string path)
    {
        using var answered = new ManualResetEventSlim();
        BitmapSource? picture = null;
        thumbnails.Load(path, 96, result => { picture = result; answered.Set(); });
        Assert.True(answered.Wait(40000), "no answer at all");
        return picture;
    }
}
