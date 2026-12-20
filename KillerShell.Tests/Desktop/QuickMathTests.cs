using System.Globalization;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The sums the Killer menu does as they are typed.</summary>
public sealed class QuickMathTests
{
    private static string? Work(string typed, string culture = "en-US") => QuickMath.Answer(typed, CultureInfo.GetCultureInfo(culture));

    [Theory]
    [InlineData("2+2", "4")]
    [InlineData("= 2 + 2", "4")]
    [InlineData("2+3*4", "14")]
    [InlineData("(2+3)*4", "20")]
    [InlineData("10/4", "2.5")]
    [InlineData("0.1+0.2", "0.3")]
    [InlineData("2^3^2", "512")]
    [InlineData("-2^2", "-4")]
    [InlineData("-3+5", "2")]
    [InlineData("6 × 7", "42")]
    [InlineData("84 ÷ 2", "42")]
    [InlineData("1,250*2", "2500")]
    [InlineData("10%3", "1")]
    public void ASumIsWorkedOut(string typed, string answer) => Assert.Equal(answer, Work(typed));

    [Theory]
    [InlineData("200*15%", "30")]
    [InlineData("200+15%", "230")]   // as a pocket calculator has it
    [InlineData("200-15%", "170")]
    public void APercentageIsOfWhatComesBeforeIt(string typed, string answer) => Assert.Equal(answer, Work(typed));

    [Theory]
    [InlineData("1,5+2", "3,5")]
    [InlineData("1.5+2", "3,5")]   // the number pad's own key
    [InlineData("1.250,5*2", "2501")]
    public void TheCommaIsTheDecimalPointWhereItIsOne(string typed, string answer) => Assert.Equal(answer, Work(typed, "de-DE"));

    [Theory]
    [InlineData("")]
    [InlineData("7")]
    [InlineData("-7")]
    [InlineData("7-zip")]
    [InlineData("notepad++")]
    [InlineData("2+")]
    [InlineData("(2+3")]
    [InlineData("2+3)")]
    [InlineData("1/0")]
    [InlineData("1..2+3")]
    [InlineData(@"C:\2+2")]
    public void AnythingElseIsLeftToTheSearch(string typed) => Assert.Null(Work(typed));

    [Fact]
    public void AnEndlessRowOfBracketsIsNoSum() => Assert.Null(Work(new string('(', 100000) + "1+1"));
}
