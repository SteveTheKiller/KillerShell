using System;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>When a full taskbar grows a row, and when it gives it back.</summary>
public sealed class BarRowsTests
{
    private static readonly BarShape Flat = new(BarEdge.Bottom, 40), Upright = new(BarEdge.Left, 40);

    [Theory]
    [InlineData(0, 1)]
    [InlineData(10, 1)]
    [InlineData(11, 2)]
    [InlineData(20, 2)]
    [InlineData(21, 3)]
    [InlineData(200, 3)]
    public void TheBarGrowsARowWhenTheButtonsWouldGetTooShort(int buttons, int rows)
        => Assert.Equal(rows, BarRows.Needed(buttons, 880, Flat, 1));   // ten buttons of 88

    [Fact]
    public void ARowGoesOnlyOnceThereIsRoomToSpare()
    {
        Assert.Equal(2, BarRows.Needed(10, 880, Flat, 2));
        Assert.Equal(1, BarRows.Needed(9, 880, Flat, 2));
    }

    [Fact]
    public void AnUprightBarFitsMoreBecauseItShowsIconsAlone()
    {
        Assert.Equal(1, BarRows.Needed(24, 880, Upright, 1));   // 36 each
        Assert.Equal(2, BarRows.Needed(25, 880, Upright, 1));
    }

    [Fact]
    public void ABarThatHasNoRoomYetKeepsWhatItHas()
        => Assert.Equal(2, BarRows.Needed(5, 0, Flat, 2));

    [Theory]
    [InlineData(7, 2, 4)]
    [InlineData(8, 2, 4)]
    [InlineData(7, 3, 3)]
    public void TheButtonsAreSharedOutEvenly(int buttons, int rows, int longest)
        => Assert.Equal(longest, BarRows.Longest(buttons, rows));
}
