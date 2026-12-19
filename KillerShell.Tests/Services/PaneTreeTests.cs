using System;
using System.Linq;
using System.Windows;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class PaneTreeTests
{
    private const double Gap = 4;
    private static readonly Rect Host = new(0, 0, 1208, 804);
    private static Size Min(string pane) => new(300, 120);

    private static PaneTree<string> Tree(string text)
        => PaneTree<string>.TryParse(text, slot => string.Intern(((char)('a' + slot)).ToString()))!;   // panes compare by identity

    private static string Text(PaneTree<string> tree) => tree.Serialize(pane => pane[0] - 'a');

    private static Rect At(PaneTree<string> tree, string pane) => tree.Arrange(Host, Min, Gap).Panes[pane];

    [Fact]
    public void QuartersThenAThirdOnTop()
    {
        var tree = new PaneTree<string>("a");
        tree.Split("a", PaneSide.Bottom, "b");
        tree.Split("a", PaneSide.Right, "c");
        tree.Split("b", PaneSide.Right, "d");

        Assert.Equal(new Rect(0, 0, 602, 400), At(tree, "a"));
        Assert.Equal(new Rect(606, 0, 602, 400), At(tree, "c"));
        Assert.Equal(new Rect(0, 404, 602, 400), At(tree, "b"));
        Assert.Equal(new Rect(606, 404, 602, 400), At(tree, "d"));

        tree.Split("c", PaneSide.Left, "e");
        foreach (string pane in new[] { "a", "e", "c" }) Assert.Equal(400, At(tree, pane).Width);
        Assert.Equal(404, At(tree, "e").X);
        Assert.Equal(602, At(tree, "b").Width);
        Assert.Equal(new[] { "a", "e", "c", "b", "d" }, tree.Panes);
    }

    [Theory]
    [InlineData("Left", 0, 0, 602, 804)]
    [InlineData("Top", 0, 0, 1208, 400)]
    [InlineData("Right", 606, 0, 602, 804)]
    [InlineData("Bottom", 0, 404, 1208, 400)]
    public void AWindowEdgeTakesThatWholeSide(string side, double x, double y, double width, double height)
    {
        var tree = new PaneTree<string>("a");
        bool columns = side is "Top" or "Bottom";
        tree.Split("a", columns ? PaneSide.Right : PaneSide.Bottom, "b");
        tree.SplitEdge((PaneSide)Enum.Parse(typeof(PaneSide), side), "c");
        Assert.Equal(new Rect(x, y, width, height), At(tree, "c"));
    }

    [Fact]
    public void AWindowEdgeAlongTheSameAxisJoinsTheRow()
    {
        var tree = Tree("c(1:0,3:1)");
        tree.SplitEdge(PaneSide.Right, "c");
        Assert.Equal(new[] { "a", "b", "c" }, tree.Panes);
        Assert.All(tree.Panes, pane => Assert.Equal(400, At(tree, pane).Width));
    }

    [Theory]
    [InlineData("a", "Right", "c")]
    [InlineData("a", "Bottom", "b")]
    [InlineData("c", "Left", "a")]
    [InlineData("b", "Top", "a")]
    [InlineData("a", "Left", null)]
    [InlineData("a", "Top", null)]
    public void ANeighborIsThePaneOnThatSide(string from, string side, string? expected)
    {
        // Two on top, a and c, over one wide pane, b.
        var tree = new PaneTree<string>("a");
        tree.Split("a", PaneSide.Bottom, "b");
        tree.Split("a", PaneSide.Right, "c");
        Assert.Equal(expected, tree.Neighbor(from, (PaneSide)Enum.Parse(typeof(PaneSide), side), Host, Min, Gap));
    }

    [Fact]
    public void RemovingAPaneFoldsItsSplitAway()
    {
        // The bottom row closes down to one pane, and the top row then is the whole window.
        var tree = Tree("r(1:c(1:0,1:1),1:c(1:2,1:3))");
        Assert.Equal("c", tree.Remove("d"));
        Assert.Equal(1208, At(tree, "c").Width);
        Assert.Equal("b", tree.Remove("c"));
        Assert.Equal("c(0.5:0,0.5:1)", Text(tree));
        Assert.Equal("b", tree.Remove("a"));
        Assert.Equal("1", Text(tree));
        Assert.Throws<InvalidOperationException>(() => tree.Remove("b"));
    }

    [Fact]
    public void AFoldThatLeavesARowInsideARowMergesThem()
    {
        var tree = Tree("c(1:0,1:r(1:c(1:1,1:2),1:3))");
        tree.Remove("d");
        Assert.Equal("c(0.5:0,0.25:1,0.25:2)", Text(tree));
    }

    [Fact]
    public void AnUnevenRowKeepsItsShapeWhenAPaneLeaves()
    {
        var tree = Tree("c(2:0,1:1,1:2)");
        tree.Remove("b");
        Assert.Equal("c(0.6667:0,0.3333:2)", Text(tree));
    }

    [Fact]
    public void TurningASplitMergesItWithTheOneAround()
    {
        var tree = Tree("r(1:c(1:0,1:1),1:2)");
        Assert.True(tree.Orient("a", columns: false));
        Assert.Equal("r(0.25:0,0.25:1,0.5:2)", Text(tree));
        Assert.True(tree.Orient("b", columns: true));
        Assert.Equal("c(0.25:0,0.25:1,0.5:2)", Text(tree));
        Assert.False(new PaneTree<string>("a").Orient("a", columns: true));
    }

    [Fact]
    public void NoPaneGoesUnderItsMinimumWhileTheWindowHasRoom()
    {
        var tree = Tree("c(1:0,20:1,1:2)");
        Assert.Equal(300, At(tree, "a").Width);
        Assert.Equal(600, At(tree, "b").Width);
        Assert.Equal(300, At(tree, "c").Width);
        Assert.Equal(new Size(908, 120), tree.Minimum(Min, Gap));
        // In a window too small for them all they share what there is and never overlap.
        var squeezed = tree.Arrange(new Rect(0, 0, 608, 400), Min, Gap).Panes;
        Assert.All(squeezed.Values, rect => Assert.Equal(200, rect.Width));
    }

    [Fact]
    public void ADividerTradesOnlyBetweenItsNeighborsAndStopsAtTheMinimum()
    {
        var tree = Tree("c(1:0,1:1,1:2)");
        var divider = tree.Arrange(Host, Min, Gap).Dividers[0];
        Assert.True(divider.Columns);
        Assert.Equal(new Rect(400, 0, 4, 804), divider.Bounds);
        tree.MoveDivider(divider, 50, Host, Min, Gap);
        Assert.Equal(new[] { 450.0, 350, 400 }, tree.Panes.Select(p => At(tree, p).Width));
        tree.MoveDivider(divider, 500, Host, Min, Gap);
        Assert.Equal(new[] { 500.0, 300, 400 }, tree.Panes.Select(p => At(tree, p).Width));
    }

    // Quarters, made as two rows and as two columns. They look alike, and every edge has to move alone in both.
    private const string Rows = "r(1:c(1:0,1:1),1:c(1:2,1:3))", Columns = "c(1:r(1:0,1:2),1:r(1:1,1:3))";

    private static PaneTree<string>.Divider Piece(PaneTree<string> tree, bool columns, double x, double y)
        => tree.Arrange(Host, Min, Gap).Dividers.Single(d => d.Cross == null && d.Columns == columns && d.Bounds.Contains(new Point(x, y)));

    private static void Near(Rect expected, Rect actual)
        => Assert.True(Math.Abs(expected.X - actual.X) < 0.01 && Math.Abs(expected.Y - actual.Y) < 0.01
            && Math.Abs(expected.Width - actual.Width) < 0.01 && Math.Abs(expected.Height - actual.Height) < 0.01, expected + " became " + actual);

    [Theory]
    [InlineData(Rows)]
    [InlineData(Columns)]
    public void EachPieceOfACrossMovesOnlyThePanesBesideIt(string layout)
    {
        // The bottom of the top right pane.
        var tree = Tree(layout);
        tree.MoveDivider(Piece(tree, false, 900, 402), 100, Host, Min, Gap);
        Near(new Rect(0, 0, 602, 400), At(tree, "a"));
        Near(new Rect(0, 404, 602, 400), At(tree, "c"));
        Near(new Rect(606, 0, 602, 500), At(tree, "b"));
        Near(new Rect(606, 504, 602, 300), At(tree, "d"));
        Assert.Equal(Text(tree), Text(Tree(Text(tree))));   // and it can be saved

        // The top half of the center line.
        tree = Tree(layout);
        tree.MoveDivider(Piece(tree, true, 604, 100), -100, Host, Min, Gap);
        Near(new Rect(0, 0, 502, 400), At(tree, "a"));
        Near(new Rect(506, 0, 702, 400), At(tree, "b"));
        Near(new Rect(0, 404, 602, 400), At(tree, "c"));
        Near(new Rect(606, 404, 602, 400), At(tree, "d"));
        Assert.Equal(Text(tree), Text(Tree(Text(tree))));
    }

    [Theory]
    [InlineData(Rows)]
    [InlineData(Columns)]
    public void TheCrossingMovesBothWholeLines(string layout)
    {
        var tree = Tree(layout);
        var cross = Assert.Single(tree.Arrange(Host, Min, Gap).Dividers, d => d.Cross != null);
        Near(new Rect(602, 400, 4, 4), cross.Bounds);
        cross = tree.MoveCross(cross, 50, -60, Host, Min, Gap);
        Near(new Rect(0, 0, 652, 340), At(tree, "a"));
        Near(new Rect(656, 0, 552, 340), At(tree, "b"));
        Near(new Rect(0, 344, 652, 460), At(tree, "c"));
        Near(new Rect(656, 344, 552, 460), At(tree, "d"));
        // And it stops where the smallest pane does.
        tree.MoveCross(cross, 5000, 5000, Host, Min, Gap);
        Near(new Rect(0, 0, 904, 680), At(tree, "a"));
    }

    [Fact]
    public void ALineSnapsLevelWithItsNeighborAndThenSplitsTheOtherWay()
    {
        var tree = Tree(Rows);
        tree.MoveDivider(Piece(tree, false, 900, 402), 100, Host, Min, Gap, snap: 6);
        // Off level the center line has no cross: half of it could only move by leaving a hole.
        Assert.Single(tree.Arrange(Host, Min, Gap).Dividers, d => d.Columns);
        tree.MoveDivider(Piece(tree, false, 900, 502), -95, Host, Min, Gap, snap: 6);
        Assert.Equal(400, At(tree, "b").Height, 3);
        tree.MoveDivider(Piece(tree, true, 604, 700), 80, Host, Min, Gap, snap: 6);
        Assert.Equal(602, At(tree, "a").Width, 3);
        Assert.Equal(682, At(tree, "c").Width, 3);
    }

    [Fact]
    public void AGridOfSixMovesOneEdgeAtATime()
    {
        var tree = Tree("r(1:c(1:0,1:1,1:2),1:c(1:3,1:4,1:5))");
        Assert.Equal(9, tree.Arrange(Host, Min, Gap).Dividers.Count);   // three level, four upright, two crossings
        var before = tree.Panes.ToDictionary(p => p, p => At(tree, p));
        tree.MoveDivider(Piece(tree, false, 600, 402), 70, Host, Min, Gap);
        foreach (string pane in new[] { "a", "c", "d", "f" }) Near(before[pane], At(tree, pane));
        Near(new Rect(404, 0, 400, 470), At(tree, "b"));
        Near(new Rect(404, 474, 400, 330), At(tree, "e"));
    }

    [Fact]
    public void ThreeRowsGiveUpOnlyTheTwoThatMeet()
    {
        var tree = Tree("r(1:c(1:0,1:1),1:c(1:2,1:3),1:c(1:4,2:5))");
        var before = tree.Panes.ToDictionary(p => p, p => At(tree, p));
        tree.MoveDivider(Piece(tree, false, 900, before["b"].Bottom + 2), 40, Host, Min, Gap);
        foreach (string pane in new[] { "a", "c", "e", "f" }) Near(before[pane], At(tree, pane));
        Assert.Equal(before["b"].Height + 40, At(tree, "b").Height, 3);
        Assert.Equal(before["d"].Height - 40, At(tree, "d").Height, 3);
        Assert.Equal(6, Tree(Text(tree)).Count);
    }

    [Fact]
    public void ALineDeeperInTheLayoutSplitsTheGapToo()
    {
        // Left: one over two. Right: one tall pane. Below: thirds, level with both of the lines above.
        var tree = Tree("r(1:c(812:r(1:0,1:c(1:1,1:2)),404:3),1:c(1:4,1:5,1:6))");
        var host = new Rect(0, 0, 1220, 804);
        Size Small(string pane) => new(50, 50);
        Rect Now(string pane) => tree.Arrange(host, Small, Gap).Panes[pane];
        Assert.Equal(Now("b").Right, Now("e").Right, 3);
        Assert.Equal(Now("a").Right, Now("f").Right, 3);

        var before = tree.Panes.ToDictionary(p => p, Now);
        var piece = tree.Arrange(host, Small, Gap).Dividers.Single(d => !d.Columns && d.Cross == null && d.Bounds.Contains(new Point(100, 402)));
        tree.MoveDivider(piece, -60, host, Small, Gap);
        foreach (string pane in new[] { "a", "c", "d", "f", "g" }) Near(before[pane], Now(pane));
        Assert.Equal(before["b"].Height - 60, Now("b").Height, 3);
        Assert.Equal(before["e"].Height + 60, Now("e").Height, 3);
    }

    [Fact]
    public void NoDragInAnyLayoutMovesAPaneThatIsNotBesideIt()
    {
        var random = new Random(182);
        var host = new Rect(0, 0, 3000, 2000);
        Size Small(string pane) => new(40, 40);
        int crossings = 0;
        for (int round = 0; round < 400; round++)
        {
            var tree = new PaneTree<string>("a");
            for (int i = 1; i < 3 + random.Next(8); i++)
                tree.Split(tree.Panes[random.Next(tree.Count)], (PaneSide)random.Next(4), string.Intern(((char)('a' + i)).ToString()));
            for (int drag = 0; drag < 12; drag++)
            {
                var was = tree.Arrange(host, Small, Gap);
                crossings += was.Dividers.Count(d => d.Cross != null);
                var pieces = was.Dividers.Where(d => d.Cross == null).ToArray();
                var piece = pieces[random.Next(pieces.Length)];
                tree.MoveDivider(piece, random.Next(-150, 150), host, Small, Gap, snap: drag % 2 == 0 ? 60 : 0);
                var now = tree.Arrange(host, Small, Gap);
                var reach = piece.Bounds;
                reach.Inflate(Gap / 2, Gap / 2);
                // Two rows half a gap off level count as level, and go exactly level as the piece comes away.
                // Once a pane at the edge is at its smallest, the ones behind it do give way.
                bool full = was.Panes.Where(pair => pair.Value.IntersectsWith(reach)).Any(pair => (piece.Columns ? now.Panes[pair.Key].Width : now.Panes[pair.Key].Height) < 41);
                foreach (var pair in was.Panes.Where(pair => !full && !pair.Value.IntersectsWith(reach)))
                    Assert.True(Math.Abs(pair.Value.X - now.Panes[pair.Key].X) <= Gap && Math.Abs(pair.Value.Y - now.Panes[pair.Key].Y) <= Gap
                        && Math.Abs(pair.Value.Right - now.Panes[pair.Key].Right) <= Gap && Math.Abs(pair.Value.Bottom - now.Panes[pair.Key].Bottom) <= Gap,
                        "round " + round + ": " + pair.Key + " went from " + pair.Value + " to " + now.Panes[pair.Key] + " in " + Text(tree));
                Assert.Equal(was.Panes.Count, now.Panes.Count);
                Assert.Equal(3000.0 * 2000, now.Panes.Values.Sum(r => r.Width * r.Height) + now.Dividers.Sum(d => d.Bounds.Width * d.Bounds.Height), 0);
                Assert.Equal(tree.Panes, Tree(Text(tree)).Panes);
            }
        }
        Assert.True(crossings > 100, "only " + crossings + " crossings");
    }

    [Fact]
    public void OnlyThePaneAtTheEdgeOfAStackGivesWay()
    {
        // Left: three stacked. Right: one. Below them all: one, whose top edge only the lowest of the three touches.
        var tree = Tree("r(3:c(1:r(1:0,1:1,1:2),1:3),1:4)");
        var before = tree.Panes.ToDictionary(p => p, p => At(tree, p));
        tree.MoveDivider(Piece(tree, false, 300, before["e"].Top - 2), 60, Host, Min, Gap);
        Near(before["a"], At(tree, "a"));
        Near(before["b"], At(tree, "b"));
        Assert.Equal(before["c"].Height + 60, At(tree, "c").Height, 3);
    }

    [Fact]
    public void LinesThatDoNotMeetMoveWhole()
    {
        var tree = Tree("r(1:c(1:0,2:1),1:c(2:2,1:3))");
        var level = Assert.Single(tree.Arrange(Host, Min, Gap).Dividers, d => !d.Columns);
        Assert.Equal(1208, level.Bounds.Width);
        tree.MoveDivider(level, 50, Host, Min, Gap);
        Assert.All(new[] { "a", "b" }, pane => Assert.Equal(450, At(tree, pane).Height, 3));
    }

    [Fact]
    public void DraggingTheWindowEdgeResizesOnlyTheLastPaneUntilItsMinimum()
    {
        var tree = Tree("c(1:0,1:1,1:2)");
        var wider = new Rect(0, 0, 1308, 804);
        tree.Absorb(Host, wider, Min, Gap);
        double[] Widths(Rect host) => tree.Panes.Select(p => tree.Arrange(host, Min, Gap).Panes[p].Width).ToArray();
        Assert.Equal(new[] { 400.0, 400, 500 }, Widths(wider));
        var narrower = new Rect(0, 0, 1058, 804);
        tree.Absorb(wider, narrower, Min, Gap);
        Assert.Equal(new[] { 400.0, 350, 300 }, Widths(narrower));
    }

    [Theory]
    [InlineData("")]
    [InlineData("x")]
    [InlineData("c(")]
    [InlineData("c(1:0)")]
    [InlineData("c(1:0,1:0)")]
    [InlineData("c(0:0,1:1)")]
    [InlineData("c(-1:0,1:1)")]
    [InlineData("c(NaN:0,1:1)")]
    [InlineData("c(1:0,1:1)x")]
    [InlineData("c(1:0,1:99)")]
    public void ADamagedLayoutIsRefused(string text) => Assert.Null(Tree(text));

    [Fact]
    public void ADeeplyNestedLayoutIsRefused()
        => Assert.Null(Tree(string.Concat(Enumerable.Repeat("c(1:", 5000))));

    private static PaneDrop<string>? Drop(PaneTree<string> tree, string source, bool empties, double x, double y, Rect? host = null)
    {
        var area = host ?? Host;
        var panes = tree.Arrange(area, Min, Gap).Panes;
        // A 30 pixel tab strip on top of every pane.
        Rect Body(string pane) { var r = panes[pane]; return new Rect(r.X, r.Y + 30, r.Width, r.Height - 30); }
        return PaneDrop<string>.Find(tree, source, empties, new Point(x, y), area, Body, Min, new Size(300, 120), Gap);
    }

    [Fact]
    public void TheMiddleJoinsAndAnEdgeSplits()
    {
        var tree = Tree("c(1:0,1:1)");
        var middle = Drop(tree, "a", false, 900, 400)!;
        Assert.Equal("b", middle.Pane);
        Assert.Null(middle.Side);
        Assert.Equal(new Rect(606, 0, 602, 804), middle.Preview);

        var bottom = Drop(tree, "a", false, 900, 740)!;
        Assert.Equal("b", bottom.Pane);
        Assert.Equal(PaneSide.Bottom, bottom.Side);
        Assert.Equal(new Rect(606, 404, 602, 400), bottom.Preview);

        // A pane's own edge splits it; its own middle is not a move.
        Assert.Equal(PaneSide.Right, Drop(tree, "a", false, 560, 400)!.Side);
        Assert.Null(Drop(tree, "a", false, 300, 400));
    }

    [Theory]
    [InlineData(900, 60, "Right")]
    [InlineData(900, 380, "Right")]
    [InlineData(1180, 250, "Right")]
    [InlineData(300, 60, "Left")]
    [InlineData(600, 60, "Top")]
    [InlineData(600, 380, "Bottom")]
    public void AWidePaneSplitsSideBySideAlongTheWholeOfItsSides(double x, double y, string side)
    {
        // A wide pane over another. A tab pulled out of the strip and to one side gets that half of the pane.
        var drop = Drop(Tree("r(1:0,1:1)"), "a", false, x, y)!;
        Assert.Equal("a", drop.Pane);
        Assert.Equal((PaneSide)Enum.Parse(typeof(PaneSide), side), drop.Side);
        if (side == "Right") Assert.Equal(new Rect(606, 0, 602, 400), drop.Preview);
    }

    [Theory]
    [InlineData(800, 100, "Right")]
    [InlineData(800, 900, "Right")]
    [InlineData(130, 100, "Left")]
    [InlineData(465, 300, "Top")]
    [InlineData(465, 700, "Bottom")]
    public void APaneTallerThanWideStillSplitsSideBySide(double x, double y, string side)
    {
        // One pane in a window snapped to half the screen. A tab pulled out of the strip and to the right is still near the top.
        var drop = Drop(new PaneTree<string>("a"), "a", false, x, y, new Rect(0, 0, 930, 985))!;
        Assert.Equal((PaneSide)Enum.Parse(typeof(PaneSide), side), drop.Side);
    }

    [Theory]
    [InlineData(300, 100, "Top")]
    [InlineData(300, 700, "Bottom")]
    [InlineData(30, 700, "Left")]
    public void ATallPaneBesideAnotherSplitsAcrossItsEndsAndBesideItsCorners(double x, double y, string side)
        => Assert.Equal((PaneSide)Enum.Parse(typeof(PaneSide), side), Drop(Tree("c(1:0,1:1)"), "a", false, x, y)!.Side);

    [Fact]
    public void APaneTooNarrowForTwoSplitsAcrossItsEndsCornersToo()
    {
        var narrow = new Rect(0, 0, 500, 960);
        Assert.Equal(PaneSide.Top, Drop(new PaneTree<string>("a"), "a", false, 480, 100, narrow)!.Side);
        Assert.Equal(PaneSide.Bottom, Drop(new PaneTree<string>("a"), "a", false, 20, 900, narrow)!.Side);
        Assert.Null(Drop(new PaneTree<string>("a"), "a", false, 480, 480, narrow));
    }

    [Fact]
    public void TheWindowEdgeTakesTheWholeSideOnlyWithSeveralPanes()
    {
        var whole = Drop(Tree("c(1:0,1:1)"), "a", false, 900, 798)!;
        Assert.Null(whole.Pane);
        Assert.Equal(PaneSide.Bottom, whole.Side);
        Assert.Equal(new Rect(0, 404, 1208, 400), whole.Preview);

        var alone = Drop(new PaneTree<string>("a"), "a", false, 600, 798)!;
        Assert.Equal("a", alone.Pane);
    }

    [Fact]
    public void ATabStripAlwaysJoins()
    {
        var tree = Tree("c(1:0,1:1)");
        var strip = Drop(tree, "a", false, 900, 5)!;
        Assert.Equal("b", strip.Pane);
        Assert.Null(strip.Side);
        Assert.Null(Drop(tree, "a", false, 300, 5));
    }

    [Fact]
    public void MovingAPanesOnlyTabMovesThePane()
    {
        var tree = Tree("c(1:0,1:1)");
        // Its old place folds away first, so the preview is what the drop really gives.
        var drop = Drop(tree, "a", true, 900, 740)!;
        Assert.Equal(new Rect(0, 404, 1208, 400), drop.Preview);
        Assert.Null(Drop(tree, "a", true, 560, 400));
    }

    [Fact]
    public void AnEdgeWithNoRoomForAnotherPaneJoinsInstead()
    {
        var drop = Drop(Tree("c(1:0,1:1)"), "a", false, 790, 400, new Rect(0, 0, 804, 804))!;
        Assert.Equal("b", drop.Pane);
        Assert.Null(drop.Side);
    }
}
