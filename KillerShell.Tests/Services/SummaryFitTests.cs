using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class SummaryFitTests
    {
        // A reading 60 wide at full size beside a 28 icon and an 8 gap: 96 in all.
        [Fact]
        public void EverythingKeepsItsSizeWhileItFits()
            => Assert.Equal((28.0, 26.0), SummaryFit.Choose(96, 60));

        // The icon never shrinks, so every box's icon is the same size. The number gives way instead.
        [Fact]
        public void TheNumberShrinksBesideAFullSizeIcon()
        {
            Assert.Equal((28.0, 22.0), SummaryFit.Choose(88, 60));
            Assert.Equal((28.0, 16.0), SummaryFit.Choose(73, 60));
        }

        [Fact]
        public void TheIconGoesOnceTheNumberWouldDropBelowItsFloor()
        {
            Assert.Equal((0.0, 26.0), SummaryFit.Choose(70, 60));
            Assert.Equal((0.0, 26.0), SummaryFit.Choose(60, 60));
        }

        [Fact]
        public void TheNumberShrinksOnlyOnceTheIconIsGone()
            => Assert.Equal((0.0, 19.0), SummaryFit.Choose(45, 60));

        [Fact]
        public void TheNumberStopsAtItsSmallestSize()
            => Assert.Equal((0.0, 11.0), SummaryFit.Choose(20, 60));

        // The unit is drawn smaller than the number, so a reading splits at its last space.
        [Fact]
        public void AReadingSplitsIntoItsNumberAndUnit()
        {
            Assert.Equal(("39", " %"), SummaryFit.Split("39 %", 0));
            Assert.Equal(("-", ""), SummaryFit.Split("-", 0));
        }

        // Network's number keeps the room of "999.9" in the monospaced font, so it stays put as it goes
        // from one digit to three instead of jumping left and right.
        [Fact]
        public void TheNetworkNumberKeepsTheRoomOfItsWidestReading()
        {
            Assert.Equal(("  3.9", " KB/s"), SummaryFit.Split("3.9 KB/s", SummaryFit.NetworkNumberWidth));
            Assert.Equal((" 39.2", " KB/s"), SummaryFit.Split("39.2 KB/s", SummaryFit.NetworkNumberWidth));
            Assert.Equal(("999.9", " MB/s"), SummaryFit.Split("999.9 MB/s", SummaryFit.NetworkNumberWidth));
            Assert.Equal(("  512", " B/s"), SummaryFit.Split("512 B/s", SummaryFit.NetworkNumberWidth));
        }

        // A percent keeps the room of "100", so it stays put from one digit to three.
        [Fact]
        public void APercentKeepsTheRoomOfAHundred()
        {
            Assert.Equal(("  5", " %"), SummaryFit.Split("5 %", SummaryFit.PercentNumberWidth));
            Assert.Equal((" 42", " %"), SummaryFit.Split("42 %", SummaryFit.PercentNumberWidth));
            Assert.Equal(("100", " %"), SummaryFit.Split("100 %", SummaryFit.PercentNumberWidth));
        }
    }
}
