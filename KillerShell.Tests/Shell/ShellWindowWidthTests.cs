using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>An admin window too narrow for a script's banner widens on the monitor it is on.</summary>
public sealed class ShellWindowWidthTests
{
    [Theory]
    [InlineData(200, 500, 500, 200, 100)]     // room both sides: half each way
    [InlineData(200, 20, 900, 200, 20)]       // near the left edge
    [InlineData(200, 900, 10, 200, 190)]      // near the right edge
    [InlineData(200, 50, 60, 110, 50)]        // less room than it wants: the whole monitor
    [InlineData(200, 0, 0, 0, 0)]             // already as wide as the monitor
    [InlineData(200, -30, 500, 200, 0)]       // hanging off the left edge
    public void ItGrowsIntoTheRoomItsOwnMonitorHas(double wanted, double roomLeft, double roomRight, double grown, double left)
        => Assert.Equal((grown, left), MainWindow.GrowthWithin(wanted, roomLeft, roomRight));
}
