using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class TimeZonesTests
{
    /// <summary>Every name starts with its offset, so typing a place in the list would never find one.</summary>
    [Theory]
    [InlineData("(UTC-08:00) Pacific Time (US & Canada)", "Pacific Time (US & Canada)")]
    [InlineData("(UTC) Coordinated Universal Time", "Coordinated Universal Time")]
    [InlineData("Station time", "Station time")]
    [InlineData("(UTC+01:00)", "(UTC+01:00)")]
    public void TypingFindsThePlaceAndNotTheOffset(string name, string typed)
        => Assert.Equal(typed, new TimeZoneChoice("any", name).Place);

    /// <summary>Reads this PC's list and changes nothing.</summary>
    [Fact]
    public void WindowsZonesAreListedOnceWithTheOneInUse()
    {
        var zones = new WindowsTimeZones();
        var all = zones.All();
        Assert.True(all.Count > 100, $"{all.Count} zones");
        Assert.Equal(all.Count, all.Select(zone => zone.Id).Distinct().Count());
        Assert.Contains(all, zone => zone.Id == zones.Current());
        Assert.All(all, zone => Assert.NotEqual("", zone.Name));
    }
}
