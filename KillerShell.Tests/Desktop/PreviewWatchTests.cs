using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>When open previews have been left. Each look says whether the pointer is on the button or on the previews.</summary>
public sealed class PreviewWatchTests
{
    private static int ClosesAt(string looks)
    {
        var watch = new PreviewWatch();
        for (int i = 0; i < looks.Length; i++) if (watch.IsLeft(looks[i] is 'o' or 'O', inUse: looks[i] == 'k', elsewhere: looks[i] is 'x' or 'O')) return i + 1;
        return 0;
    }

    /// <summary>x: another window came to the front, by Alt+Tab, a click, a screenshot or a remote desktop that ended.</summary>
    [Theory]
    [InlineData("xxx", 3)]
    [InlineData("..........xxx", 13)]    // opened without the pointer
    [InlineData("..........x..", 13)]    // and back again
    [InlineData("ooxxx", 5)]
    [InlineData("ooOOOOOO", 0)]          // the pointer is still on them
    public void TheyCloseWhenAnotherWindowComesToTheFront(string looks, int at) => Assert.Equal(at, ClosesAt(looks));

    [Theory]
    [InlineData("oo...", 5)]       // left for good
    [InlineData("oo..o..", 0)]     // over the gap between the button and the previews, and on
    [InlineData("oo..o...", 8)]
    [InlineData("oooooooo", 0)]
    public void TheyCloseOnceThePointerIsOnNeither(string looks, int at) => Assert.Equal(at, ClosesAt(looks));

    [Fact]
    public void OnesOpenedWithoutThePointerStayUntilItHasBeenThere()
    {
        Assert.Equal(0, ClosesAt(new string('.', 50)));       // a screen reader opened them
        Assert.Equal(54, ClosesAt(new string('.', 50) + "o..."));
    }

    [Fact]
    public void TheyStayWhileTheKeyboardIsInThem()
    {
        Assert.Equal(0, ClosesAt("o" + new string('k', 50)));
        Assert.Equal(6, ClosesAt("okk..."));
    }

    [Fact]
    public void EachOpeningStartsAgain()
    {
        var watch = new PreviewWatch();
        Assert.False(watch.IsLeft(true, false, false));
        Assert.True(Enumerable.Range(0, 3).Select(_ => watch.IsLeft(false, false, false)).Last());
        watch.Start();
        Assert.DoesNotContain(true, Enumerable.Range(0, 10).Select(_ => watch.IsLeft(false, false, false)).ToList());
    }
}
