using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Windows draws the menu's rounded corners and shadow only on Windows 11 with a graphics card.
/// Everywhere else the menu draws its own, so it never shows up as a flat square box.</summary>
public sealed class LauncherFrameTests
{
    [Theory]
    [InlineData(true, true, false)]    // a real graphics card on Windows 11: Windows draws them
    [InlineData(false, true, true)]    // no graphics hardware, as in a virtual machine
    [InlineData(true, false, true)]    // Windows 10 never rounds a window
    [InlineData(false, false, true)]
    public void TheMenuDrawsItsOwnFrameWhenWindowsWillNot(bool graphicsHardware, bool windows11, bool drawsOwn)
        => Assert.Equal(drawsOwn, Launcher.DrawsOwnFrame(graphicsHardware, windows11));

    [Theory]
    [InlineData(0x1414u, 0x8Cu, 0u, true)]     // Microsoft Basic Render Driver
    [InlineData(0x1002u, 0x73BFu, 0u, false)]  // a real card
    [InlineData(0x10DEu, 0x2684u, 2u, true)]   // anything DirectX marks as software
    public void WindowsSoftwareRendererIsNotGraphicsHardware(uint vendor, uint device, uint flags, bool basic)
        => Assert.Equal(basic, GraphicsHardware.IsBasicRender(vendor, device, flags));

    [Fact]
    public void ThisPcIsAskedWithoutThrowing() => _ = GraphicsHardware.Present;
}
