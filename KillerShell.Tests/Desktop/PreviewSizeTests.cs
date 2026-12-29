using System.Windows;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>How large the pictures of a taskbar button's windows are.</summary>
public sealed class PreviewSizeTests
{
    [Theory]
    [InlineData(null, 240)]
    [InlineData("", 240)]
    [InlineData("Small", 160)]
    [InlineData("Large", 360)]
    [InlineData("Off", 0)]
    [InlineData("something else", 240)]
    public void TheSettingSaysHowWideAPictureCanGet(string? saved, double widest)
        => Assert.Equal(widest, PreviewSize.Widest(saved));

    [Theory]
    [InlineData(1920, 1080, 240, 135)]   // a wide window fills the width
    [InlineData(900, 1800, 75, 150)]     // a tall one is as narrow as it looks
    [InlineData(100, 80, 100, 80)]       // never larger than life
    [InlineData(0, 0, 0, 0)]             // Windows has no picture of it
    public void APictureHasItsWindowsShape(double wide, double high, double width, double height)
    {
        var picture = PreviewSize.Picture(new Size(wide, high), 240);
        Assert.Equal((width, height), (picture.Width, picture.Height));
    }

    [Fact]
    public void ABoxIsAsWideAsItsPictureWithRoomForTheName()
    {
        Assert.Equal(240, PreviewSize.Box(new Size(240, 135), 240));
        Assert.Equal(120, PreviewSize.Box(new Size(75, 150), 240));
        Assert.Equal(90, PreviewSize.Box(new Size(30, 56), 90));
    }

    [Fact]
    public void WithoutPicturesOnlyAClickOpensTheNames()
    {
        Assert.False(PreviewSize.OpensOnRest("Off"));
        Assert.True(PreviewSize.OpensOnRest(""));
    }
}
