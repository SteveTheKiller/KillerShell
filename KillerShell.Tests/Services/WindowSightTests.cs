using System.Linq;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public class WindowSightTests
{
    // The window is 100 to 500 across and 100 to 400 down. Each group of four is a window in front of it.
    [Theory]
    [InlineData(false)]
    [InlineData(true, 100, 100, 500, 400)]                               // exactly over it
    [InlineData(true, 0, 0, 1920, 1080)]                                 // a bigger one
    [InlineData(false, 101, 100, 500, 400)]                              // one column still shows
    [InlineData(false, 100, 100, 500, 399)]                              // one row still shows
    [InlineData(true, 0, 0, 300, 1080, 300, 0, 900, 1080)]               // two side by side
    [InlineData(false, 0, 0, 299, 1080, 300, 0, 900, 1080)]              // with a gap between them
    [InlineData(true, 0, 0, 350, 250, 350, 0, 900, 250, 0, 250, 350, 900, 350, 250, 900, 900)]   // one over each corner
    [InlineData(false, 0, 0, 350, 250, 350, 0, 900, 250, 0, 250, 350, 900)]
    [InlineData(false, 150, 150, 450, 350)]                              // in the middle of it
    [InlineData(false, 600, 100, 900, 400)]                              // beside it
    public void AWindowIsCoveredWhenNothingOfItShows(bool covered, params int[] inFront)
        => Assert.Equal(covered, WindowSight.IsCovered(At(100, 100, 500, 400),
            Enumerable.Range(0, inFront.Length / 4).Select(i => At(inFront[4 * i], inFront[4 * i + 1], inFront[4 * i + 2], inFront[4 * i + 3]))));

    [Fact]
    public void AWindowWithoutASizeIsNotCovered() => Assert.False(WindowSight.IsCovered(default, [At(0, 0, 10, 10)]));

    // Windows answers for this session: the tests run while somebody is signed in.
    [Fact]
    public void WindowsSaysWhichSessionItsAnswerIsAbout()
    {
        using var me = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Equal(me.SessionId, WindowSight.ReadSession().Id);
        Assert.InRange(WindowSight.ReadSession().Flags, 0, 1);
    }

    [Theory]
    [InlineData(0, true)]     // WTS_SESSIONSTATE_LOCK
    [InlineData(1, false)]    // WTS_SESSIONSTATE_UNLOCK
    [InlineData(-1, false)]   // unknown
    public void OnlyALockedSessionCountsAsLocked(int flags, bool locked) => Assert.Equal(locked, WindowSight.IsLocked(flags));

    // One on another virtual desktop is hidden by Windows' shell, not by its app.
    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]     // DWM_CLOAKED_APP
    [InlineData(2, true)]     // DWM_CLOAKED_SHELL
    [InlineData(4, true)]     // DWM_CLOAKED_INHERITED
    public void AWindowThatIsKeptOutOfSightIsHidden(int why, bool hidden) => Assert.Equal(hidden, WindowSight.IsHidden(why));

    [Theory]
    [InlineData(0, true)]     // off
    [InlineData(1, false)]    // on
    [InlineData(2, false)]    // dimmed
    public void OnlyAScreenThatIsOffCountsAsOff(int state, bool off) => Assert.Equal(off, WindowSight.IsOff(state));

    private static DesktopNative.Rect At(int left, int top, int right, int bottom) => new() { Left = left, Top = top, Right = right, Bottom = bottom };
}
