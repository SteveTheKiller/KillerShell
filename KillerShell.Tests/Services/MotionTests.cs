using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class MotionTests
{
    // A saved speed is read the same way in every process, whatever the region's decimal mark, and stays on the
    // slider's scale: a hand-edited or broken value never makes motion stall or flash past.
    [Theory]
    [InlineData(null, 1)]
    [InlineData("", 1)]
    [InlineData("junk", 1)]
    [InlineData("0", 1)]
    [InlineData("-2", 1)]
    [InlineData("1.5", 1.5)]
    [InlineData("0.25", Motion.SlowestSpeed)]
    [InlineData("9", Motion.FastestSpeed)]
    public void ASavedSpeedIsReadOnTheSlidersScale(string? saved, double speed)
        => Assert.Equal(speed, Motion.ParseSpeed(saved));
}
