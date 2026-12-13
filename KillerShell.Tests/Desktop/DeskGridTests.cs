using System.Collections.Generic;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Where the desktop's icons go. Screens are named by a letter, and three rows make a column fill up fast.</summary>
public sealed class DeskGridTests
{
    private static readonly DeskArea Main = new("A", 4, 3), Side = new("B", 2, 3);

    private static Dictionary<string, DeskSpot> Saved(params (string Key, string Screen, int Column, int Row)[] spots)
        => spots.ToDictionary(s => s.Key, s => new DeskSpot(s.Screen, s.Column, s.Row));

    [Fact]
    public void NewIconsFillTheMainScreenDownAndThenAcross()
    {
        var spots = DeskGrid.Arrange(["a", "b", "c", "d"], Saved(), [Main, Side]);
        Assert.Equal(new DeskSpot("A", 0, 0), spots["a"]);
        Assert.Equal(new DeskSpot("A", 0, 2), spots["c"]);
        Assert.Equal(new DeskSpot("A", 1, 0), spots["d"]);
    }

    [Fact]
    public void AnIconStaysWhereItWasPutAndNewOnesGoAroundIt()
    {
        var spots = DeskGrid.Arrange(["a", "b", "c"], Saved(("c", "A", 0, 0), ("b", "B", 1, 2)), [Main, Side]);
        Assert.Equal(new DeskSpot("A", 0, 0), spots["c"]);
        Assert.Equal(new DeskSpot("B", 1, 2), spots["b"]);
        Assert.Equal(new DeskSpot("A", 0, 1), spots["a"]);
    }

    [Fact]
    public void TwoIconsNeverShareASpot()
    {
        var spots = DeskGrid.Arrange(["a", "b"], Saved(("a", "A", 2, 1), ("b", "A", 2, 1)), [Main]);
        Assert.Equal(new DeskSpot("A", 2, 1), spots["a"]);
        Assert.NotEqual(spots["a"], spots["b"]);
    }

    [Fact]
    public void AnUnpluggedMonitorsIconsShowOnTheMainOneAndGoBackWhenItReturns()
    {
        var saved = Saved(("a", "B", 1, 1), ("b", "A", 0, 0));
        var without = DeskGrid.Arrange(["a", "b"], saved, [Main]);
        Assert.Equal("A", without["a"].Screen);

        var kept = DeskGrid.Keep(["a", "b"], saved, without, [Main]);
        Assert.Equal(new DeskSpot("B", 1, 1), DeskGrid.Arrange(["a", "b"], kept, [Main, Side])["a"]);
    }

    [Fact]
    public void ASmallerScreenBringsIconsBackIntoViewWithoutForgettingWhereTheyWere()
    {
        var saved = Saved(("a", "A", 9, 8));
        var small = DeskGrid.Arrange(["a"], saved, [Main]);
        Assert.Equal(new DeskSpot("A", 3, 2), small["a"]);
        Assert.Equal(new DeskSpot("A", 9, 8), DeskGrid.Keep(["a"], saved, small, [Main])["a"]);
    }

    [Fact]
    public void ADeletedFilesSpotIsForgottenAndANewOnesIsKept()
    {
        var saved = Saved(("gone", "A", 0, 0));
        var shown = DeskGrid.Arrange(["new"], saved, [Main]);
        Assert.Equal(["new"], DeskGrid.Keep(["new"], saved, shown, [Main]).Keys);
    }

    [Fact]
    public void WithEverySpotTakenNothingIsLost()
    {
        var keys = Enumerable.Range(0, 20).Select(i => "f" + i).ToList();
        var spots = DeskGrid.Arrange(keys, Saved(), [Main, Side]);
        Assert.Equal(20, spots.Count);
        Assert.Equal(6, spots.Values.Where(s => s.Screen == "B").Distinct().Count());   // the side screen fills before anything piles up
        Assert.All(spots.Values, s => Assert.True(s.Screen == "A" ? s.Column < 4 && s.Row < 3 : s.Column < 2 && s.Row < 3));
    }

    [Fact]
    public void AGroupMovesTogetherAndTakesTheNearestFreeSpotWhereOneIsTaken()
    {
        var spots = Saved(("a", "A", 0, 0), ("b", "A", 0, 1), ("c", "A", 2, 1));
        var moved = DeskGrid.Move(spots, ["a", "b"], "a", new DeskSpot("A", 2, 0), Main);
        Assert.Equal(new DeskSpot("A", 2, 0), moved["a"]);
        Assert.Equal(new DeskSpot("A", 2, 1), moved["c"]);
        Assert.NotEqual(moved["c"], moved["b"]);
        Assert.Equal(3, moved.Values.Distinct().Count());
    }

    [Fact]
    public void AGroupKeepsItsShapeWhenItMovesOverItsOwnSpots()
    {
        var spots = Saved(("a", "A", 0, 0), ("b", "A", 0, 1));
        var moved = DeskGrid.Move(spots, ["a", "b"], "a", new DeskSpot("A", 0, 1), Main);
        Assert.Equal(new DeskSpot("A", 0, 1), moved["a"]);
        Assert.Equal(new DeskSpot("A", 0, 2), moved["b"]);
    }

    [Fact]
    public void AGroupDroppedOnAnotherScreenGoesThereAndStaysInView()
    {
        var spots = Saved(("a", "A", 0, 0), ("b", "A", 3, 2));
        var moved = DeskGrid.Move(spots, ["a", "b"], "a", new DeskSpot("B", 1, 1), Side);
        Assert.All(moved.Values, s => Assert.Equal("B", s.Screen));
        Assert.All(moved.Values, s => Assert.InRange(s.Column, 0, 1));
        Assert.Equal(2, moved.Values.Distinct().Count());
    }

    [Theory]
    [InlineData(1, 0, "right")]
    [InlineData(0, 1, "below")]
    [InlineData(-1, 0, null)]   // nothing that way
    public void AnArrowGoesToTheNearestIconStraightAhead(int across, int down, string? expected)
    {
        var spots = Saved(("from", "A", 1, 0), ("right", "A", 3, 0), ("askew", "A", 2, 2), ("below", "A", 1, 2), ("other", "B", 0, 0));
        Assert.Equal(expected, DeskGrid.Next(spots, spots["from"], across, down));
    }

    [Fact]
    public void SpotsSurviveBeingSaved()
    {
        var spots = Saved(("my file, v2 (final).txt", @"\\?\DISPLAY#GSM5B09#5&2a", 3, 1), ("*Shared.lnk", "A", 0, 0));
        Assert.Equal(spots, DeskGrid.Load(DeskGrid.Save(spots)));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("a|A|x|1\nb|A|-1|0\nc|A")]
    public void ABrokenSettingIsAnEmptyOne(string? saved) => Assert.Empty(DeskGrid.Load(saved));
}
