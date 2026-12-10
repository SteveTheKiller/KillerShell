using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // The family rule for the window's own 1px edge (KillerUI DwmChrome.ShowsClientEdge). A window
    // that fills the screen, maximized or snapped to the whole work area, has no edge. A window
    // snapped smaller keeps one. KillerShell draws its edge while floating too.
    public sealed class WindowEdgeStateTests
    {
        [Fact]
        public void AHalfOrQuarterSnapKeepsTheEdge()
            => Assert.True(DwmChrome.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: false, floatingEdge: true));

        [Fact]
        public void AWindowSnappedToTheWholeScreenHasNoEdge()
            => Assert.False(DwmChrome.ShowsClientEdge(maximized: false, snapped: true, fillsScreen: true, floatingEdge: true));

        [Fact]
        public void AMaximizedWindowHasNoEdge()
            => Assert.False(DwmChrome.ShowsClientEdge(maximized: true, snapped: false, fillsScreen: true, floatingEdge: true));

        [Fact]
        public void AFloatingWindowKeepsItsEdge()
            => Assert.True(DwmChrome.ShowsClientEdge(maximized: false, snapped: false, fillsScreen: false, floatingEdge: true));
    }
}
