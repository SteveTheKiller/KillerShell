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

    [Theory]
    [InlineData(false, 6500, false, null)]   // off, never touched: calibration stays
    [InlineData(false, 6500, true, null)]    // off, a display change: still not touched
    [InlineData(true, 6500, false, 3400)]    // night starts
    [InlineData(true, 3400, false, null)]    // already warm
    [InlineData(true, 3400, true, 3400)]     // Windows reset it, so paint again
    [InlineData(false, 3400, false, 6500)]   // morning, or switched off: put back once
    public void OnlyWhatNightLightWarmedIsPutBack(bool warm, int applied, bool force, int? paint)
    {
        var plan = new NightLightPlan(warm, 3400, 0, 0);
        Assert.Equal(paint, NightLight.Next(plan, DateTime.Now, applied, force));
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

    // A calibrated screen: its own curve, a little below the straight line.
    private static ushort[] Calibrated()
    {
        var ramp = new ushort[768];
        for (int i = 0; i < 768; i++) ramp[i] = (ushort)(i % 256 * 250);
        return ramp;
    }

    [Fact]
    public void DaylightPutsTheScreensOwnCurveBack()
        => Assert.Equal(Calibrated(), NightLight.Ramp(NightLightPlan.Daylight, Calibrated()));

    [Fact]
    public void WarmBuildsOnTheScreensOwnCurve()
    {
        var calibrated = Calibrated();
        var warm = NightLight.Ramp(3400, calibrated);
        Assert.Equal(calibrated[255], warm[255]);   // red is untouched
        Assert.True(warm[512 + 200] < calibrated[512 + 200]);
        Assert.NotEqual(NightLight.Ramp(3400), warm);
    }

    [Fact]
    public void ACurveAnotherKillerShellAlreadyWarmedIsNotTakenForTheScreens()
    {
        Assert.Null(NightLight.Original(NightLight.Ramp(3400), 3400));
        Assert.Equal(Calibrated(), NightLight.Original(Calibrated(), 3400));
    }
}
