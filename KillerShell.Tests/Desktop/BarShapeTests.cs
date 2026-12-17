using System;
using System.Collections.Generic;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The taskbar's size, screen edge and accent as they are saved and read back.</summary>
public sealed class BarShapeTests
{
    private static BarShape Read(string? edge, string? size)
        => BarShape.Read(name => name == BarShape.EdgeSetting ? edge : name == BarShape.SizeSetting ? size : null);

    private static BarEdge Edge(string name) => (BarEdge)Enum.Parse(typeof(BarEdge), name);

    [Fact]
    public void WithNothingSavedItIsAThirtyTwoPixelBarOnTheBottomEdge()
        => Assert.Equal(new BarShape(BarEdge.Bottom, 32), Read(null, null));

    [Theory]
    [InlineData("Left", "64", "Left", 64)]
    [InlineData("Top", "32", "Top", 32)]
    [InlineData("Top", "24", "Top", 24)]
    [InlineData("Right", "5", "Right", 24)]
    [InlineData("Right", "900", "Right", 72)]
    [InlineData("7", "tall", "Bottom", 32)]
    [InlineData("Middle", "", "Bottom", 32)]
    public void ADamagedSettingNeverBreaksTheBar(string edge, string size, string readEdge, int readSize)
        => Assert.Equal(new BarShape(Edge(readEdge), readSize), Read(edge, size));

    [Theory]
    [InlineData("Left", -1920, 0, -1860, 1080)]
    [InlineData("Top", -1920, 0, 0, 60)]
    [InlineData("Right", -60, 0, 0, 1080)]
    [InlineData("Bottom", -1920, 1020, 0, 1080)]
    public void TheStripSitsOnItsEdgeOfAScreenLeftOfTheMainOne(string edge, int left, int top, int right, int bottom)
    {
        var strip = new BarShape(Edge(edge), 40).Strip(new DesktopNative.Rect { Left = -1920, Top = 0, Right = 0, Bottom = 1080 }, 60);
        Assert.Equal((left, top, right, bottom), (strip.Left, strip.Top, strip.Right, strip.Bottom));
    }

    [Fact]
    public void EachMonitorCanHaveABarOfItsOwn()
    {
        const string one = @"\\?\DISPLAY#ONE", two = @"\\?\DISPLAY#TWO";
        var saved = new Dictionary<string, string> { [BarShape.EdgeSetting] = "Left", [BarShape.SizeSetting] = "48" };
        string? Saved(string name) => saved.TryGetValue(name, out var value) ? value : null;
        BarShape On(string screen) => BarShape.Read(Saved, screen);

        // Turning it on moves nothing: a monitor without choices of its own keeps the shared ones.
        saved[BarShape.EachSetting] = "1";
        Assert.Equal((new BarShape(BarEdge.Left, 48), new BarShape(BarEdge.Left, 48)), (On(one), On(two)));

        saved[BarShape.NameOn(BarShape.EdgeSetting, one)] = "Top";
        saved[BarShape.NameOn(BarShape.HidesSetting, one)] = "1";
        Assert.Equal((new BarShape(BarEdge.Top, 48, Hides: true), new BarShape(BarEdge.Left, 48)), (On(one), On(two)));

        // A choice made on a bar changes that one, and every one while they share.
        saved[BarShape.SavedAs(Saved, BarShape.EdgeSetting, two)] = "Right";
        Assert.Equal((BarEdge.Top, BarEdge.Right), (On(one).Edge, On(two).Edge));
        saved.Remove(BarShape.NameOn(BarShape.EdgeSetting, two));
        Assert.Equal(BarShape.EdgeSetting, BarShape.SavedAs(_ => null, BarShape.EdgeSetting, two));

        // Back to one for all, and what the first monitor had is only set aside.
        saved[BarShape.EachSetting] = "0";
        Assert.Equal(new BarShape(BarEdge.Left, 48), On(one));
        saved[BarShape.EachSetting] = "1";
        Assert.Equal(new BarShape(BarEdge.Top, 48, Hides: true), On(one));
    }

    [Fact]
    public void TheBarsOwnAccentStandsInForEveryThemesAccent()
    {
        var saved = new Dictionary<string, string> { [BarAccent.Setting] = "Teal", ["DarkAccent"] = "Red", ["Theme"] = "Light" };
        string? Saved(string name) => saved.TryGetValue(name, out var value) ? value : null;
        Assert.Equal("Teal", BarAccent.Read("DarkAccent", Saved));
        Assert.Equal("Teal", BarAccent.Read("TrashPolkaAccent", Saved));
        Assert.Equal("Light", BarAccent.Read("Theme", Saved));

        // Cleared or damaged, each theme goes back to the windows' accent.
        saved[BarAccent.Setting] = "";
        Assert.Equal("Red", BarAccent.Read("DarkAccent", Saved));
        saved[BarAccent.Setting] = "Plaid";
        Assert.Equal("Red", BarAccent.Read("DarkAccent", Saved));
    }

    [Fact]
    public void AThemeWithNoSavedAccentStillAnswersWithOne()
    {
        // ThemeManager keeps the accent it last had when nothing is saved, which would leave the bar's own one on.
        Assert.NotNull(BarAccent.Read("BlackAccent", _ => null));
        Assert.Equal("Purple", BarAccent.Read("98SEAccent", name => name == "SE98Accent" ? "Purple" : null));
    }
}
