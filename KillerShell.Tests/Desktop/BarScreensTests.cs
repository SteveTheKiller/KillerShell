using System;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Which screens get a bar, and when the clock next changes.</summary>
public sealed class BarScreensTests
{
    private static DesktopNative.Screen Screen(string id, bool main = false)
        => new(IntPtr.Zero, id, id, default, default, main);

    private static readonly DesktopNative.Screen Left = Screen("left"), Main = Screen("main", true), Right = Screen("right");

    [Fact]
    public void WithNothingChosenTheSideScreensGetOne()
        => Assert.Equal([Left, Right], BarScreens.Pick([Left, Main, Right], null));

    [Fact]
    public void AnOnlyScreenGetsOne()
        => Assert.Equal([Main], BarScreens.Pick([Main], null));

    [Fact]
    public void TheChosenScreensGetOneAndUnpluggedOnesAreRemembered()
    {
        string saved = BarScreens.Save(["main", "projector"]);
        Assert.Equal([Main], BarScreens.Pick([Left, Main, Right], saved));
        Assert.Equal([Left], BarScreens.Pick([Left, Main], BarScreens.Save(["left"])));
        Assert.Empty(BarScreens.Pick([Main], BarScreens.Save(["projector"])));
        Assert.Equal(["main", "projector"], BarScreens.Load(saved)!);
    }

    [Fact]
    public void TheFirstChoiceStartsFromTheScreensThatHadOne()
        => Assert.Equal([Left, Main, Right], BarScreens.Pick([Left, Main, Right], BarScreens.Choose([Left, Main, Right], null, "main", true)));

    [Fact]
    public void AChoiceKeepsTheOnesMadeForUnpluggedScreens()
    {
        string saved = BarScreens.Save(["left", "projector"]);
        Assert.Equal(["left", "projector", "main"], BarScreens.Load(BarScreens.Choose([Left, Main], saved, "main", true))!);
        Assert.Equal(["projector"], BarScreens.Load(BarScreens.Choose([Left, Main], saved, "left", false))!);
    }

    /// <summary>As with Windows' own key, whichever screen the window being worked in is on.</summary>
    [Fact]
    public void TheWindowsKeyOpensTheMenuOnTheMainScreen()
        => Assert.Equal("main", BarScreens.ForMenu(["left", "main", "right"], main: "main", here: "left"));

    [Fact]
    public void WithoutABarOnTheMainScreenTheMenuOpensOnTheOneBeingWorkedOn()
    {
        Assert.Equal("right", BarScreens.ForMenu(["left", "right"], main: "main", here: "right"));
        Assert.Equal("left", BarScreens.ForMenu(["left", "right"], main: "main", here: "main"));
    }

    [Theory]
    [InlineData(10, 30, 0, 30.02)]
    [InlineData(10, 59, 999, 0.021)]
    [InlineData(10, 0, 0, 60.02)]
    public void TheClockWaitsForTheMinuteToTurn(int minute, int second, int millisecond, double seconds)
        => Assert.Equal(seconds, BarClock.UntilNextMinute(new DateTime(2026, 12, 12, 9, minute, second, millisecond)).TotalSeconds, 3);
}
