using System;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What the clock's settings ask of Windows. Nothing here runs a script, so no test changes this computer's clock.</summary>
public sealed class TimeSyncTests
{
    [Theory]
    [InlineData("NTP", TimeSyncState.On)]
    [InlineData("NoSync", TimeSyncState.Off)]
    [InlineData("NT5DS", TimeSyncState.Managed)]   // the clock of a work domain
    [InlineData("AllSync", TimeSyncState.Managed)]
    [InlineData(null, TimeSyncState.Off)]
    public void TheServicesSettingSaysWhoKeepsTheTime(string? type, object expected) => Assert.Equal(expected, WindowsTimeSync.StateOf(type));

    [Fact]
    public void AClockIsSetToTheTimeAsItWasTyped()
        => Assert.Equal("Set-Date ([datetime]::new(631139040000000000+([datetime]::UtcNow.Ticks-5)))|Out-Null",
            WindowsTimeSync.ClockScript(new DateTime(2001, 1, 1), new DateTime(5)));

    [Fact]
    public void TurningItOffDoesNotStartTheService()
    {
        Assert.Contains("Type NoSync;", WindowsTimeSync.AutomaticScript(on: false));
        Assert.DoesNotContain("Start-Service", WindowsTimeSync.AutomaticScript(on: false));
        Assert.Contains("Type NTP;Start-Service w32time;", WindowsTimeSync.AutomaticScript(on: true));
    }
}
