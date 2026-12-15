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
