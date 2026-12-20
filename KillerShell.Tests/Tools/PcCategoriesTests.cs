using System.Linq;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

public sealed class PcCategoriesTests
{
    // Every page something else in KillerShell opens by name: the desktop's card, the tray's cards, the command line.
    [Theory]
    [InlineData("display", "display")]
    [InlineData("background", "background")]
    [InlineData("network", "network")]
    [InlineData("sound", "sound")]
    [InlineData("power", "power")]
    [InlineData("time", "time")]
    [InlineData("notifications", "notifications")]
    [InlineData("update", "update")]
    [InlineData("POWER", "power")]
    [InlineData("input", "mouse")]   // one page until it became two
    public void APageIsFoundByItsName(string asked, string page)
    {
        Assert.Equal(page, PcCategories.Page(asked));
        Assert.Single(PcCategories.All, category => category.Pages.Contains(page));
    }

    [Fact]
    public void ANameNoPageHasFindsNothing() => Assert.Null(PcCategories.Page("nonsense"));

    [Fact]
    public void NoPageIsInTwoCategories()
    {
        var pages = PcCategories.All.SelectMany(category => category.Pages).ToList();
        Assert.Equal(pages.Count, pages.Distinct().Count());
        Assert.Equal(8, PcCategories.All.Count);
    }
}
