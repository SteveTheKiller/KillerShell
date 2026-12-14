using System;
using System.Globalization;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ClockFormatsTests
{
    private static readonly DateTime Afternoon = new(2026, 12, 14, 13, 5, 9);

    [Theory]
    [InlineData("yyyy-MM-dd", "-", "HH:mm", "2026-12-14 13:05", "13:05\n12-14")]
    [InlineData("M/d/yyyy", "/", "h:mm tt", "12/14/2026 1:05 PM", "1:05\nPM\n12/14")]
    [InlineData("dd.MM.yyyy", ".", "HH:mm", "14.12.2026 13:05", "13:05\n14.12")]
    [InlineData("d MMM yyyy", "/", "HH:mm", "14 Dec 2026 13:05", "13:05\n14/12")]   // a month's name is too wide
    [InlineData("yyyy. MM. dd.", ".", "H.mm", "2026. 12. 14. 13.05", "13.05\n12.14.")]
    [InlineData("d.M.yyyy 'r.'", ".", "HH:mm", "14.12.2026 r. 13:05", "13:05\n14.12")]
    public void TheClocksUseTheFormatsWindowsHas(string date, string separator, string time, string whole, string narrow)
    {
        var region = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        region.DateTimeFormat.ShortDatePattern = date;
        region.DateTimeFormat.DateSeparator = separator;
        region.DateTimeFormat.ShortTimePattern = time;
        In(region, () =>
        {
            Assert.Equal(whole, ClockFormats.Minutes(Afternoon));
            Assert.Equal(narrow, ClockFormats.Narrow(Afternoon));
        });
    }

    [Fact]
    public void AThaiClockHasTheThaiYear()
        => In(new CultureInfo("th-TH", false), () => Assert.Contains("2569", ClockFormats.Minutes(Afternoon)));

    [Theory]
    [InlineData("HH:mm", "HH:mm:ss")]
    [InlineData("h:mm tt", "h:mm:ss tt")]
    [InlineData("H.mm", "H.mm.ss")]
    [InlineData("tt h:mm", "tt h:mm:ss")]
    public void TheLongTimeIsTheSameClockWithSeconds(string pattern, string seconds) => Assert.Equal(seconds, ClockFormats.WithSeconds(pattern));

    [Fact]
    public void EveryChoiceLooksDifferentAndTheOneInUseIsThere()
    {
        var region = (CultureInfo)CultureInfo.GetCultureInfo("en-US").Clone();
        region.DateTimeFormat.DateSeparator = "-";   // what it is while the date reads 2026-12-31
        string year = DateTime.Today.Year.ToString(CultureInfo.InvariantCulture);

        Assert.Equal([year + "-12-31", "12/31/" + year, "31/12/" + year, "31.12." + year, "31 Dec " + year],
            ClockFormats.DateChoices("yyyy-MM-dd", region).Select(choice => choice.Name));
        Assert.Equal(["13:05", "1:05 PM"], ClockFormats.TimeChoices("HH:mm", region).Select(choice => choice.Name));

        // MM/dd/yyyy looks like M/d/yyyy on this day. Windows has the first, so that is the one kept.
        Assert.Contains(("12/31/" + year, "MM/dd/yyyy"), ClockFormats.DateChoices("MM/dd/yyyy", region));
        Assert.Equal((year + " 31 12", "yyyy dd MM"), ClockFormats.DateChoices("yyyy dd MM", region)[0]);
    }

    private static void In(CultureInfo region, Action check)
    {
        var before = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = region;
            check();
        }
        finally { CultureInfo.CurrentCulture = before; }
    }
}
