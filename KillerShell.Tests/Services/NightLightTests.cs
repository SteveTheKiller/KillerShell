using System;
using System.Collections.Generic;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class NightLightTests
{
    [Theory]
    [InlineData(21, 7, 22, true)]
    [InlineData(21, 7, 3, true)]
    [InlineData(21, 7, 7, false)]
    [InlineData(21, 7, 12, false)]
    [InlineData(8, 17, 12, true)]
    [InlineData(8, 17, 20, false)]
    [InlineData(5, 5, 14, true)]
    public void TheHoursCanRunPastMidnight(int from, int to, int hour, bool covered)
        => Assert.Equal(covered, new NightLightPlan(true, 3400, from, to).Covers(hour));

    [Fact]
    public void OffIsNeverWarm() => Assert.False(new NightLightPlan(false, 3400, 0, 0).WarmAt(DateTime.Now));

    [Fact]
    public void BadSavedValuesFallBack()
    {
        var saved = new Dictionary<string, string> { [NightLightPlan.WarmthSetting] = "900", [NightLightPlan.FromSetting] = "25", [NightLightPlan.OnSetting] = "1" };
        var plan = NightLightPlan.Read(name => saved.TryGetValue(name, out var value) ? value : null);
        Assert.Equal(new NightLightPlan(true, 3400, 21, 7), plan);
    }

    [Fact]
    public void DaylightLeavesTheRampAlone()
    {
        var ramp = NightLight.Ramp(NightLightPlan.Daylight);
        for (int i = 0; i < 256; i++) Assert.Equal(new[] { i * 257, i * 257, i * 257 }, new int[] { ramp[i], ramp[256 + i], ramp[512 + i] });
    }

    [Fact]
    public void WarmCutsBlueMostAndStaysInsideWhatWindowsAccepts()
    {
        var ramp = NightLight.Ramp(NightLightPlan.Warmest);
        Assert.Equal(65535, (int)ramp[255]);
        Assert.True(ramp[512 + 255] < ramp[256 + 255]);
        for (int i = 0; i < 768; i++) Assert.InRange(i % 256 * 257 - ramp[i], 0, 32767);
    }
}
