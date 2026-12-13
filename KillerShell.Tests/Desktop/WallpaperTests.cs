using System.Windows;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>How Windows' six ways to fit a picture come out on a 1920 x 1080 screen, in real pixels from its corner.</summary>
public sealed class WallpaperTests
{
    private static readonly Rect Screen = new(0, 0, 1920, 1080);

    private static Rect Place(WallpaperFit fit, double width, double height) => Wallpaper.Place(fit, new Size(width, height), Screen, Screen);

    [Fact]
    public void FillCoversTheScreenAndCutsWhatHangsOver()
        => Assert.Equal(new Rect(-240, 0, 2400, 1080), Place(WallpaperFit.Fill, 2000, 900));

    [Fact]
    public void FitShowsTheWholePicture()
        => Assert.Equal(new Rect(420, 0, 1080, 1080), Place(WallpaperFit.Fit, 500, 500));

    [Fact]
    public void StretchIsTheScreen()
        => Assert.Equal(Screen, Place(WallpaperFit.Stretch, 300, 900));

    [Fact]
    public void CenterKeepsThePicturesOwnSize()
    {
        Assert.Equal(new Rect(860, 490, 200, 100), Place(WallpaperFit.Center, 200, 100));
        Assert.Equal(new Rect(-960, -540, 3840, 2160), Place(WallpaperFit.Center, 3840, 2160));
    }

    [Fact]
    public void ATileStartsInTheCorner()
        => Assert.Equal(new Rect(0, 0, 200, 100), Place(WallpaperFit.Tile, 200, 100));

    [Fact]
    public void SpanFillsAllTheScreensAndEachShowsItsPart()
    {
        // Two screens side by side, the main one on the right: 3840 x 1080 in all, starting left of zero.
        var all = new Rect(-1920, 0, 3840, 1080);
        Assert.Equal(new Rect(-1920, 0, 3840, 1080), Wallpaper.Place(WallpaperFit.Span, new Size(3840, 1080), Screen, all));
        Assert.Equal(new Rect(0, 0, 3840, 1080), Wallpaper.Place(WallpaperFit.Span, new Size(3840, 1080), new Rect(-1920, 0, 1920, 1080), all));
    }

    [Fact]
    public void AnEmptyPictureTakesNoRoom()
        => Assert.Equal(Rect.Empty, Place(WallpaperFit.Fill, 0, 0));
}
