using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The touchpad switches live in one packed word that also holds settings the page doesn't show.</summary>
public sealed class TouchpadBitsTests
{
    [Fact]
    public void TheFourSwitchesReadAndWriteTheirOwnBitsOnly()
    {
        // Pinch to zoom (bit 8) and panning (bit 7) are on, scrolling is reversed, taps are off.
        uint windows = 1u << 8 | 1u << 7 | 1u << 9;
        var read = Touchpads.Read(windows, 12);
        Assert.Equal(new TouchpadState(12, Tap: false, TwoFingerTap: false, Natural: false, WithMouse: false), read);

        uint written = Touchpads.Write(windows, read with { Tap = true, Natural = true, WithMouse = true });
        Assert.Equal(1u << 8 | 1u << 7 | 1u << 2 | 1u, written);
        Assert.Equal(new TouchpadState(12, true, false, true, true), Touchpads.Read(written, 12));
    }
}
