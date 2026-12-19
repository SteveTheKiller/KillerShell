using System.Collections.Generic;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The order of the taskbar's parts, and the dock that is only as long as they are.</summary>
public sealed class BarLayoutTests
{
    private const string Usual = "Start,Apps,Tray,Clock";

    private static BarShape Read(string? order = null, string? dock = null)
        => BarShape.Read(name => name == BarShape.OrderSetting ? order : name == BarShape.DockSetting ? dock : null);

    [Theory]
    [InlineData(null, Usual)]
    [InlineData("", Usual)]
    [InlineData("Clock,Tray,Apps,Start", "Clock,Tray,Apps,Start")]
    [InlineData("Clock,Clock,Start", "Clock,Start,Apps,Tray")]   // one twice, two missing
    [InlineData("Tray,Weather,2,Apps", "Tray,Apps,Start,Clock")]
    public void EveryPartIsOnTheBarOnceWhateverWasSaved(string? saved, string order)
        => Assert.Equal(order, Read(saved).Order);

    [Fact]
    public void TheSameOrderReadTwiceIsTheSameShape()
        => Assert.Equal(Read("Clock,Tray,Apps,Start", "1"), Read("Clock,Tray,Apps,Start", "1"));

    [Fact]
    public void NothingSavedIsTheFullWidthBar()
        => Assert.Equal((false, true), (Read().Dock, Read(dock: "1").Dock));

    [Fact]
    public void EachMonitorCanHaveAnOrderAndAStyleOfItsOwn()
    {
        var saved = new Dictionary<string, string> { [BarShape.EachSetting] = "1", [BarShape.NameOn(BarShape.OrderSetting, "one")] = "Apps,Start,Tray,Clock", [BarShape.NameOn(BarShape.DockSetting, "one")] = "1" };
        string? Saved(string name) => saved.TryGetValue(name, out var value) ? value : null;
        BarShape one = BarShape.Read(Saved, "one"), two = BarShape.Read(Saved, "two");
        Assert.Equal(("Apps,Start,Tray,Clock", true, Usual, false), (one.Order, one.Dock, two.Order, two.Dock));
    }

    [Fact]
    public void APartIsAtTheEndOnceItComesAfterTheApps()
    {
        var shape = Read("Clock,Apps,Start,Tray");
        Assert.Equal([false, true, true], new[] { BarPart.Clock, BarPart.Start, BarPart.Tray }.Select(shape.AtEnd));
        Assert.Equal([BarPart.Clock, BarPart.Apps, BarPart.Start, BarPart.Tray], shape.Parts);
    }

    [Theory]
    [InlineData("Bottom", 600, 660, 1044, 1260, 1076)]
    [InlineData("Bottom", 5000, 4, 1044, 1916, 1076)]   // a full one leaves its gap at both ends
    [InlineData("Left", 400, 4, 340, 36, 740)]
    public void ADockIsCenteredOnItsEdgeWithAGapAroundIt(string edge, int length, int left, int top, int right, int bottom)
    {
        var shape = new BarShape((BarEdge)System.Enum.Parse(typeof(BarEdge), edge), 32) { Dock = true };
        var dock = shape.Segment(shape.Strip(new DesktopNative.Rect { Right = 1920, Bottom = 1080 }, 40), length, 4);
        Assert.Equal((left, top, right, bottom), (dock.Left, dock.Top, dock.Right, dock.Bottom));
    }

    [Fact]
    public void TheButtonsAskForTheirFullLengths()
    {
        var shape = new BarShape(BarEdge.Bottom, 40);
        Assert.Equal(0, BarRows.Length([], shape));
        Assert.Equal(190 + 190 + 44, BarRows.Length([false, true, false], shape));   // the pinned one is its icon
        Assert.Equal(40 + 36, BarRows.Length([false, true], shape with { Edge = BarEdge.Left }));
    }

    [Theory]
    [InlineData(1, 47, false, 8)]          // Start at the left end of a full bar
    [InlineData(1873, 1919, true, 1272)]   // and at the right end
    [InlineData(700, 746, false, 700)]     // in a dock, over its button
    [InlineData(1100, 1146, true, 506)]
    [InlineData(1600, 1646, false, 1272)]  // no room to go right from there
    public void TheMenuOpensAtItsButtonAndStaysInItsRoom(int start, int end, bool atEnd, int place)
        => Assert.Equal(place, Launcher.Along(start, end, 640, atEnd, 0, 1920, 8));
}
