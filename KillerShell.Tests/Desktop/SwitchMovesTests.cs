using System;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

public sealed class SwitchMovesTests
{
    private static IntPtr[] Windows(params int[] windows) => [.. windows.Select(window => new IntPtr(window))];

    [Fact]
    public void TheLastUsedWindowsComeFirst()
    {
        // Buttons are in the order the windows opened, so at the start the newest is taken for the last used.
        var recent = SwitchMoves.Recent([], Windows(1, 2, 3), new IntPtr(2));
        Assert.Equal(Windows(2, 3, 1), recent);
        recent = SwitchMoves.Recent(recent, Windows(1, 2, 3), new IntPtr(1));
        Assert.Equal(Windows(1, 2, 3), recent);
        // One closes, one opens behind the rest, and the desktop has the keyboard.
        Assert.Equal(Windows(2, 3, 4), SwitchMoves.Recent(recent, Windows(2, 3, 4), IntPtr.Zero));
    }

    [Theory]
    [InlineData(0, "Next", 1)]
    [InlineData(6, "Next", 0)]
    [InlineData(0, "Back", 6)]
    [InlineData(0, "Left", 0)]
    [InlineData(1, "Left", 0)]
    [InlineData(6, "Right", 6)]
    [InlineData(1, "Up", 1)]
    [InlineData(4, "Up", 1)]
    [InlineData(1, "Down", 4)]
    [InlineData(5, "Down", 6)]   // the last row is shorter
    [InlineData(6, "Down", 6)]
    public void SevenWindowsInRowsOfThree(int from, string move, int to)
        => Assert.Equal(to, SwitchMoves.Step(from, 7, 3, (KeyAnswer)Enum.Parse(typeof(KeyAnswer), move), mirrored: false));

    [Fact]
    public void TheArrowsFollowTheScreenRightToLeft()
    {
        Assert.Equal(2, SwitchMoves.Step(1, 7, 3, KeyAnswer.Left, mirrored: true));
        Assert.Equal(0, SwitchMoves.Step(1, 7, 3, KeyAnswer.Right, mirrored: true));
        Assert.Equal(2, SwitchMoves.Step(1, 7, 3, KeyAnswer.Next, mirrored: true));
    }

    /// <summary>Windows shows an older program at 125% by stretching it, and it still draws itself at 100%.</summary>
    [Theory]
    [InlineData(96, 120, 8, 0, 800, 480)]
    [InlineData(120, 120, 10, 0, 1000, 600)]
    [InlineData(0, 0, 10, 0, 1000, 600)]
    public void AStretchedWindowsPictureIsTakenAtTheSizeItDraws(int windowDpi, int screenDpi, int left, int top, int width, int height)
    {
        var whole = new DesktopNative.Rect { Left = 100, Top = 50, Right = 1120, Bottom = 660 };
        var seen = new DesktopNative.Rect { Left = 110, Top = 50, Right = 1110, Bottom = 650 };
        var part = WindowPictures.PartDrawn(whole, seen, windowDpi, screenDpi);
        Assert.Equal((left, top, width, height), (part.Left, part.Top, part.Width, part.Height));
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(12)]
    [InlineData(40)]
    public void EveryWindowFitsTheScreenAndFewerAreLarger(int count)
    {
        var (width, columns, rows) = SwitchMoves.Fit(count, 1700, 900, 24, 54);
        Assert.True(columns * rows >= count && (columns - 1) * rows < count + rows, $"{columns} by {rows} for {count}");
        Assert.True(columns * (width + 24) <= 1700 && rows * (width * 5 / 8 + 54) <= 900, $"{columns} by {rows} of {width} is larger than the screen");
        Assert.True(width >= SwitchMoves.Fit(count + 10, 1700, 900, 24, 54).Width);
    }
}
