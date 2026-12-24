using System.Globalization;
using System.Threading;
using System.Windows;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// The size and place a new window opens at: the last window's, snapped size included.
public sealed class SavedWindowBoundsTests
{
    // What Windows reports for a 100% main screen with a 4K one at 150% to its upper left. An app drawn at one
    // scale, as 1.8.1 was, is told the 4K screen is 2560 x 1440.
    private static readonly SavedWindowBounds.Screen Main =
        new(new Rect(0, 0, 2560, 1080), new Rect(0, 0, 2560, 1080), new Rect(0, 0, 2560, 1048), 1);
    private static readonly SavedWindowBounds.Screen Large =
        new(new Rect(-3840, -1080, 2560, 1440), new Rect(-3840, -1080, 3840, 2160), new Rect(-3840, -1080, 3840, 2160), 1.5);
    private static readonly Size Minimum = new(480, 320);

    private static Rect Placed(string saved, double oldScale, params SavedWindowBounds.Screen[] screens)
    {
        Assert.True(SavedWindowBounds.TryPlace(saved, screens, oldScale, Minimum, out Rect place, out _));
        return place;
    }

    [Fact]
    public void AnOldPositionOnTheLargerScreenOpensWhereItWasAtTheSameSize()
        // 1.8.1 showed it a quarter of the way across and down that screen, 1000 x 700 at 150%.
        => Assert.Equal(new Rect(-2880, -540, 1500, 1050), Placed("-3200,-720,1000,700,0", 1, Main, Large));

    [Fact]
    public void AnOldPositionOnTheMainScreenDoesNotMove()
        => Assert.Equal(new Rect(300, 200, 1000, 700), Placed("300,200,1000,700,0", 1, Main, Large));

    [Fact]
    public void AnOldPositionIsReadAtTheScaleItWasSavedIn()
    {
        // One 150% screen: 1.8.1 saved 1.5-pixel units.
        var only = new SavedWindowBounds.Screen(new Rect(0, 0, 2880, 1800), new Rect(0, 0, 2880, 1800), new Rect(0, 0, 2880, 1728), 1.5);
        Assert.Equal(new Rect(150, 75, 1500, 900), Placed("100,50,1000,600,0", 1.5, only));
    }

    [Fact]
    public void ANewPositionComesBackToTheSamePixels()
    {
        string saved = SavedWindowBounds.Format(new Rect(-2880, -540, 1500, 1050), [Main, Large], maximized: false);
        Assert.Equal(new Rect(-2880, -540, 1500, 1050), Placed(saved, 1, Main, Large));
    }

    [Fact]
    public void AWindowAcrossTwoScreensComesBackOnTheOneThatHeldMostOfIt()
    {
        // 660 of its 1200 pixels are on the main screen. Sized for the 4K screen it would have more there.
        string saved = SavedWindowBounds.Format(new Rect(-540, 100, 1200, 700), [Main, Large], maximized: false);
        Assert.Equal(new Rect(0, 100, 1200, 700), Placed(saved, 1, Main, Large));
    }

    [Fact]
    public void ASnappedHalfScreenWindowComesBackAtThatSize()
    {
        var half = new Rect(-3840, -1080, 1920, 2160);
        Assert.Equal(half, Placed(SavedWindowBounds.Format(half, [Main, Large], maximized: false), 1, Main, Large));
        Assert.Equal(half, Placed("-3840,-1080,1280,1440,0", 1, Main, Large));   // the same half, saved by 1.8.1
    }

    [Theory]
    [InlineData("-3200,-720,1000,700,0")]          // saved by 1.8.1
    [InlineData("-2880,-540,1000,700,0,1.5")]
    public void AWindowWhoseScreenIsGoneOpensOnOneThatIsThere(string saved)
        => Assert.Equal(new Rect(0, 0, 1000, 700), Placed(saved, 1, Main));

    [Fact]
    public void AWindowKeepsItsSizeWhenItsScreensScaleChanged()
    {
        var at200 = Large with { Scale = 2 };
        Assert.Equal(new Rect(-2880, -540, 2000, 1400), Placed("-2880,-540,1000,700,0,1.5", 1, Main, at200));
    }

    [Fact]
    public void AWindowTooBigForItsScreenIsCutToTheWorkArea()
        => Assert.Equal(new Rect(0, 0, 2560, 1048), Placed("100,100,4000,3000,0,1", 1, Main, Large));

    [Fact]
    public void AMaximizedWindowSaysSo()
    {
        string saved = SavedWindowBounds.Format(new Rect(10, 20, 900, 600), [Main], maximized: true);
        Assert.True(SavedWindowBounds.TryPlace(saved, [Main], 1, Minimum, out Rect place, out bool maximized));
        Assert.True(maximized);
        Assert.Equal(new Rect(10, 20, 900, 600), place);
    }

    [Fact]
    public void ALanguageWithCommaDecimalsReadsTheSameValue()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("de-DE");
            string saved = SavedWindowBounds.Format(new Rect(-2880, -540, 1501, 1051), [Main, Large], maximized: false);
            Assert.Equal("-2880,-540,1000.67,700.67,0,1.5", saved);
            Assert.Equal(new Rect(-2880, -540, 1501, 1051), Placed(saved, 1, Main, Large));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }

    [Theory]
    [InlineData(-540, 100, 1200, 700, 1048)]    // most of it is on the main screen
    [InlineData(-2880, -540, 1500, 1050, 1440)] // 2160 pixels at 150%
    [InlineData(-1, 0, 0, 0, 1440)]             // the pointer
    [InlineData(0, 0, 0, 0, 1048)]
    [InlineData(5000, 5000, 10, 10, 1048)]      // off every screen: the nearest one's
    public void TheRoomIsTheHeightOfTheScreenAPlaceIsOn(double left, double top, double width, double height, double room)
        => Assert.Equal(room, SavedWindowBounds.RoomAt(new Rect(left, top, width, height), [Main, Large]));

    [Fact]
    public void WithoutAScreenTheRoomIsNotKnown()
        => Assert.Equal(double.NaN, SavedWindowBounds.RoomAt(new Rect(0, 0, 10, 10), []));

    [Fact]
    public void WithNoScreenToReadTheWindowOpensAtTheDefaultSize()
        => Assert.False(SavedWindowBounds.TryPlace("0,0,800,600,0", [], 1, Minimum, out _, out _));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("garbage")]
    [InlineData("1,2,3")]
    [InlineData("0,0,0,600,0")]
    [InlineData("0,0,800,-5,0")]
    [InlineData("0,0,800,600,0,what")]
    [InlineData("0,0,800,600,0,0")]
    [InlineData("0,0,800,600,0,1.5,1")]
    public void AnythingElseOpensAtTheDefaultSize(string? saved)
        => Assert.False(SavedWindowBounds.TryPlace(saved, [Main], 1, Minimum, out _, out _));
}
