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
            Assert.Equal(("39", " %"), SummaryFit.Split("39 %"));
            Assert.Equal(("999.9", " MB/s"), SummaryFit.Split("999.9 MB/s"));
            Assert.Equal(("-", ""), SummaryFit.Split("-"));
        }

        // A font's 1 can be narrower than its 8, and "111.1" has to fit where "888.8" does.
        [Fact]
        public void TheRoomOfANumberIsThatOfItsWidestDigits()
        {
            static double Letter(char each) => each switch { '1' => 5, '8' => 11, '.' => 3, _ => 9 };
            Assert.Equal(23, SummaryFit.Width("111.1", Letter));
            Assert.Equal(47, SummaryFit.Width("111.1", Letter, room: true));
            Assert.Equal(47, SummaryFit.Width("999.9", Letter, room: true));
        }
    }
}
