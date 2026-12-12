using System;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Where a taskbar's buttons go, when it grows a row, and when it gives it back.</summary>
public sealed class BarRowsTests
{
    private static readonly BarShape Flat = new(BarEdge.Bottom, 40), Upright = new(BarEdge.Left, 40);

    private static bool[] Windows(int count) => new bool[count];

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 1)]
    [InlineData(11, 2)]
    [InlineData(20, 2)]
    [InlineData(21, 3)]
    [InlineData(200, 3)]
    public void TheBarGrowsARowWhenTheButtonsWouldGetTooShort(int buttons, int rows)
        => Assert.Equal(rows, BarRows.Needed(Windows(buttons), 880, Flat, 1));   // ten buttons of 88

    [Fact]
    public void ARowGoesOnlyOnceThereIsRoomToSpare()
    {
        Assert.Equal(2, BarRows.Needed(Windows(10), 880, Flat, 2));
        Assert.Equal(1, BarRows.Needed(Windows(9), 880, Flat, 2));
    }

    [Fact]
    public void AnUprightBarFitsMoreBecauseItShowsIconsAlone()
    {
        Assert.Equal(1, BarRows.Needed(Windows(24), 880, Upright, 1));   // 36 each
        Assert.Equal(2, BarRows.Needed(Windows(25), 880, Upright, 1));
    }

    [Fact]
    public void ABarThatHasNoRoomYetKeepsWhatItHas()
        => Assert.Equal(2, BarRows.Needed(Windows(5), 0, Flat, 2));

    [Fact]
    public void TheButtonsAreOneLengthAndNoneLeavesTheBar()
    {
        var places = BarRows.Places(Windows(7), 880, Flat, 2);
        Assert.Equal([0, 0, 0, 0, 1, 1, 1], places.Select(p => p.Row));
        Assert.All(places, p => Assert.Equal(190, p.Length, 3));
        Assert.All(BarRows.Places(Windows(90), 880, Flat, 3), p => Assert.True(p.Row < 3 && p.Start + p.Length <= 880.1));
    }

    [Fact]
    public void APinnedProgramThatIsNotRunningTakesOnlyItsIconsRoom()
    {
        var places = BarRows.Places([true, false, true], 880, Flat, 1);
        Assert.Equal([0, 36, 226], places.Select(p => Math.Round(p.Start)));
        Assert.Equal([36, 190, 36], places.Select(p => Math.Round(p.Length)));
    }
}
