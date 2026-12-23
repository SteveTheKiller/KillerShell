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

    // As round as Windows makes a window, unless the theme's corners are square.
    [Theory]
    [InlineData(4, 8)]
    [InlineData(0, 0)]
    public void TheMenusCornersAreAsRoundAsAWindows(double theme, double corner) => Assert.Equal(corner, Launcher.CornerFor(theme));

    // The shadow's room around the menu stops at the screen's edges, and the menu stays where it was.
    [Fact]
    public void TheShadowsRoomStaysOnTheMenusScreen()
    {
        var screen = new DesktopNative.Rect { Left = 0, Top = 0, Right = 1920, Bottom = 1080 };
        // A bar on the left: the menu sits 8 from the top, so 12 of room above it would leave the screen.
        var (window, room) = Launcher.ShadowRoom(new DesktopNative.Rect { Left = 44, Top = 8, Right = 684, Bottom = 652 }, 12, screen);
        Assert.Equal((32, 0, 696, 664), (window.Left, window.Top, window.Right, window.Bottom));
        Assert.Equal((12, 8, 12, 12), (room.Left, room.Top, room.Right, room.Bottom));
        // A 36 wide bar on the left: the room beside it starts at its edge, so the shadow doesn't reach over it.
        var beside = new DesktopNative.Rect { Left = 36, Top = 0, Right = 1920, Bottom = 1080 };
        (window, room) = Launcher.ShadowRoom(new DesktopNative.Rect { Left = 44, Top = 8, Right = 684, Bottom = 652 }, 12, beside);
        Assert.Equal((36, 0, 696, 664), (window.Left, window.Top, window.Right, window.Bottom));
        Assert.Equal((8, 8, 12, 12), (room.Left, room.Top, room.Right, room.Bottom));
        // In the middle of the screen it has all of it.
        (window, room) = Launcher.ShadowRoom(new DesktopNative.Rect { Left = 500, Top = 300, Right = 900, Bottom = 700 }, 12, screen);
        Assert.Equal((488, 288, 912, 712), (window.Left, window.Top, window.Right, window.Bottom));
        Assert.Equal((12, 12, 12, 12), (room.Left, room.Top, room.Right, room.Bottom));
    }

    [Theory]
    [InlineData(0x1414u, 0x8Cu, 0u, true)]     // Microsoft Basic Render Driver
    [InlineData(0x1002u, 0x73BFu, 0u, false)]  // a real card
    [InlineData(0x10DEu, 0x2684u, 2u, true)]   // anything DirectX marks as software
    public void WindowsSoftwareRendererIsNotGraphicsHardware(uint vendor, uint device, uint flags, bool basic)
        => Assert.Equal(basic, GraphicsHardware.IsBasicRender(vendor, device, flags));

    [Fact]
    public void ThisPcIsAskedWithoutThrowing() => _ = GraphicsHardware.Present;
}
