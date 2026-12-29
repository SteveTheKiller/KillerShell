using System.Collections.Generic;
using System.Threading.Tasks;
using KillerShell.Desktop;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What is around the pictures of a taskbar button's windows, and how a picture makes room for its close button.</summary>
public sealed class PreviewLookTests
{
    [Theory]
    [InlineData(null, null, false, false)]
    [InlineData("1", null, true, false)]
    [InlineData(null, "1", false, true)]
    [InlineData("1", "1", true, true)]
    [InlineData("0", "0", false, false)]
    public void TheFrameAndTheTitleAreOffAtFirstAndApart(string? frame, string? title, bool framed, bool titled)
    {
        var saved = new Dictionary<string, string?> { ["TaskbarPreviewFrame"] = frame, ["TaskbarPreviewTitle"] = title };
        Assert.Equal(new PreviewLook(framed, titled), PreviewLook.Of(name => saved[name]));
    }

    private static readonly DesktopNative.Rect At = new() { Left = 100, Top = 50, Right = 340, Bottom = 185 };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void TheTwoPartsOfAPictureMakeAWholeOne(bool left)
    {
        var parts = LivePictures.Parts(At, 1920, 1080, 24, cut: false, left);
        Assert.Equal((100, 50, 340, 74), Of(parts[0].To));
        Assert.Equal((100, 74, 340, 185), Of(parts[1].To));
        Assert.Equal((0, 0, 1920, 192), Of(parts[0].From));
        Assert.Equal((0, 192, 1920, 1080), Of(parts[1].From));
    }

    [Fact]
    public void TheCloseButtonsCornerIsFreeAtTheEndOfTheLine()
    {
        var right = LivePictures.Parts(At, 1920, 1080, 24, cut: true, left: false)[0];
        Assert.Equal((100, 50, 316, 74), Of(right.To));
        Assert.Equal((0, 0, 1728, 192), Of(right.From));
        var left = LivePictures.Parts(At, 1920, 1080, 24, cut: true, left: true)[0];
        Assert.Equal((124, 50, 340, 74), Of(left.To));
        Assert.Equal((192, 0, 1920, 192), Of(left.From));
    }

    [Fact]
    public void APictureLowerThanTheButtonIsOnePart()
    {
        var low = new DesktopNative.Rect { Left = 0, Top = 0, Right = 160, Bottom = 20 };
        Assert.Equal((0, 0, 160, 20), Of(Assert.Single(LivePictures.Parts(low, 1600, 200, 24, cut: false, left: false)).To));
    }

    private static (int, int, int, int) Of(DesktopNative.Rect rect) => (rect.Left, rect.Top, rect.Right, rect.Bottom);

    /// <summary>The previews without their window, laid out at 100, 125 and 150%. With KILLERSHELL_UI_EVIDENCE set they are
    /// saved in each form, over a pretend desktop and with drawn windows in the places of the live pictures.</summary>
    [Fact]
    public Task OnlyThePicturesAreSeenUnlessTheFrameOrTheTitleIsOn() => RuntimeComponentProcess.Run(nameof(PreviewBoxScenario), 240000);
}
