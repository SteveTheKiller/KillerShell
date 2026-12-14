using System.Collections.Generic;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The Display page's settings, against a stand-in for Windows so no test changes this computer's screens.</summary>
public sealed class DisplaySettingsTests
{
    private static readonly DisplayMode Now = new(1920, 1080, 60, 0);
    private static readonly DisplayMode[] Modes =
    [
        new(640, 480, 60, 0), new(1280, 720, 60, 0), new(1920, 1080, 60, 0), new(1920, 1080, 144, 0), new(1920, 1080, 60, 0),
        new(2560, 1440, 60, 0), new(2560, 1440, 120, 0), new(2560, 1440, 75, 0), new(1920, 1200, 50, 0), new(1920, 1200, 75, 0),
    ];

    [Fact]
    public void SizesAreListedOnceFromTheLargest()
        => Assert.Equal([(2560, 1440), (1920, 1200), (1920, 1080), (1280, 720)], DisplaySettings.Sizes(Modes, Now));

    [Fact]
    public void ASizeTooSmallForWindowsIsListedOnlyWhileItIsInUse()
        => Assert.Contains((640, 480), DisplaySettings.Sizes(Modes, new DisplayMode(640, 480, 60, 0)));

    [Fact]
    public void RatesAreTheOnesForTheSizeInUseFastestFirst()
        => Assert.Equal([144, 60], DisplaySettings.Rates(Modes, Now));

    [Theory]
    [InlineData(2560, 1440, 60)]     // keeps the rate it has
    [InlineData(1920, 1200, 75)]     // which this size doesn't offer, so the fastest it does
    public void ANewSizeKeepsTheRateWhereItCan(int width, int height, int hertz)
        => Assert.Equal(new DisplayMode(width, height, hertz, 0), DisplaySettings.Resized(Modes, Now, (width, height)));

    [Theory]
    [InlineData(0, 1, 1080, 1920)]
    [InlineData(0, 2, 1920, 1080)]
    [InlineData(1, 3, 1920, 1080)]
    [InlineData(3, 0, 1080, 1920)]
    public void TurningAScreenOnItsSideSwapsItsSize(int from, int to, int width, int height)
        => Assert.Equal(new DisplayMode(width, height, 60, to), DisplaySettings.Turned(Now with { Turn = from }, to));

    [Theory]
    [InlineData(1920, 1080, 0, "Str_Pc_Landscape")]
    [InlineData(1080, 1920, 1, "Str_Pc_Portrait")]
    [InlineData(1920, 1080, 2, "Str_Pc_LandscapeFlipped")]
    [InlineData(1080, 1920, 3, "Str_Pc_PortraitFlipped")]
    [InlineData(1200, 1920, 0, "Str_Pc_Portrait")]      // a tablet's panel, made upright
    [InlineData(1920, 1200, 1, "Str_Pc_Landscape")]
    public void AnOrientationIsNamedForHowTheScreenReads(int width, int height, int turn, string expected)
        => Assert.Equal(expected, DisplaySettings.TurnName(new DisplayMode(width, height, 60, turn), turn));

    [Fact]
    public void AChangeIsOnlySavedOnceItIsKept()
    {
        var windows = new FakeDisplays();
        var display = new DisplaySettings(windows);

        Assert.True(display.Try("one", Now with { Hertz = 144 }));
        Assert.Equal((144, 60, true), (windows.Shown["one"].Hertz, windows.Saved["one"].Hertz, display.Waiting));

        Assert.True(display.Keep());
        Assert.Equal((144, 144, false), (windows.Shown["one"].Hertz, windows.Saved["one"].Hertz, display.Waiting));
    }

    [Fact]
    public void AChangeThatIsNotKeptGoesBackToHowItWas()
    {
        var windows = new FakeDisplays();
        var display = new DisplaySettings(windows);
        display.Try("one", Now with { Hertz = 144 });

        display.GoBack();

        Assert.Equal((Now, Now, false), (windows.Shown["one"], windows.Saved["one"], display.Waiting));
        display.GoBack();   // nothing is waiting, so nothing changes
        Assert.Equal(2, windows.Changes);
    }

    [Fact]
    public void ARefusedChangeLeavesNothingWaiting()
    {
        var display = new DisplaySettings(new FakeDisplays { Refuses = true });
        Assert.Equal((false, false), (display.Try("one", Now with { Hertz = 144 }), display.Waiting));
    }

    [Fact]
    public void AChangeWindowsWontSaveGoesBack()
    {
        var windows = new FakeDisplays();
        var display = new DisplaySettings(windows);
        display.Try("one", Now with { Hertz = 144 });
        windows.WontSave = true;

        Assert.False(display.Keep());
        Assert.Equal((Now, false), (windows.Shown["one"], display.Waiting));
    }

    [Theory]
    [InlineData(true, 2560)]    // kept, so the neighbor's new place is saved with it
    [InlineData(false, 1920)]
    public void ANeighborWindowsMovedStaysOrGoesBackWithTheChange(bool keep, int expected)
    {
        var windows = new FakeDisplays();
        var display = new DisplaySettings(windows);
        display.Try("one", Now with { Width = 2560, Height = 1440 });
        windows.NeighborX = 2560;   // Windows makes room for the wider screen

        if (keep) display.Keep(); else display.GoBack();

        Assert.Equal([("one", 0, 0), ("two", expected, 200)], windows.Places);
    }

    [Fact]
    public void TheNewMainScreenIsPutAtTheOriginAndTheRestKeepTheirPlacesAroundIt()
    {
        var windows = new FakeDisplays();

        Assert.True(new DisplaySettings(windows).MakeMain("two"));

        Assert.Equal([("one", -1920, -200), ("two", 0, 0)], windows.Places);
    }

    [Theory]
    [InlineData(true, DisplayLayout.Duplicate)]
    [InlineData(false, DisplayLayout.Extend)]
    public void ALayoutGoesBackUnlessItIsKept(bool keep, object expected)
    {
        var windows = new FakeDisplays();
        var display = new DisplaySettings(windows);

        Assert.True(display.Try(DisplayLayout.Duplicate));
        Assert.True(display.Waiting);
        if (keep) display.Keep(); else display.GoBack();

        Assert.Equal(expected, windows.Together);
        Assert.False(display.Waiting);
    }

    // One is 1920 x 1080 at 0, 0 and two is the same size to its right, 200 down.
    [Theory]
    [InlineData(1900, 20, 1920, 0)]          // let go nearly level, so it is put level
    [InlineData(1900, 500, 1920, 500)]
    [InlineData(-1800, 30, -1920, 0)]        // to the other side
    [InlineData(60, -900, 0, -1080)]         // on top
    [InlineData(300, 1200, 300, 1080)]
    [InlineData(5000, 5000, 1920, 972)]      // too far off, so it touches by a tenth
    public void AMonitorIsPutBesideTheOther(int x, int y, int toX, int toY)
    {
        var windows = new FakeDisplays();

        Assert.True(new DisplaySettings(windows).Move("two", x, y));

        Assert.Equal([("one", 0, 0), ("two", toX, toY)], windows.Places);
    }

    [Fact]
    public void MovingTheMainMonitorMovesTheRestAroundIt()
    {
        var windows = new FakeDisplays();

        Assert.True(new DisplaySettings(windows).Move("one", 3800, 200));

        Assert.Equal([("one", 0, 0), ("two", -1920, 0)], windows.Places);
    }

    [Fact]
    public void AMonitorLetGoWhereItWasStaysThere()
    {
        var windows = new FakeDisplays();

        Assert.True(new DisplaySettings(windows).Move("two", 1940, 200));

        Assert.Empty(windows.Places);   // so Windows isn't asked for anything
    }

    private sealed class FakeDisplays : IDisplayStore
    {
        internal DisplayLayout Together = DisplayLayout.Extend;
        public DisplayLayout? Layout() => Together;

        public bool SetLayout(DisplayLayout layout)
        {
            Together = layout;
            return true;
        }

        internal readonly Dictionary<string, DisplayMode> Shown = new() { ["one"] = Now, ["two"] = Now };
        internal readonly Dictionary<string, DisplayMode> Saved = new() { ["one"] = Now, ["two"] = Now };
        internal (string, int, int)[] Places = [];
        internal bool Refuses, WontSave;
        internal int Changes, NeighborX = 1920;

        public IReadOnlyList<DisplayScreen> Screens() => [new("one", 0, 0, Shown["one"]), new("two", NeighborX, 200, Shown["two"])];
        public IReadOnlyList<DisplayMode> Modes(string screen) => DisplaySettingsTests.Modes;

        public bool Show(string screen, DisplayMode mode)
        {
            if (Refuses) return false;
            Shown[screen] = mode;
            Changes++;
            return true;
        }

        public bool Save(string screen, DisplayMode mode)
        {
            if (WontSave) return false;
            Saved[screen] = mode;
            return true;
        }

        public bool Arrange(IReadOnlyList<(string Screen, int X, int Y)> places)
        {
            Places = [.. places.Select(place => (place.Screen, place.X, place.Y))];
            return true;
        }
    }
}
