using System;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

public sealed class PowerTests
{
    [Fact]
    public void RestartingAndShuttingDownLetOpenProgramsAskAboutTheirWork()
    {
        // shutdown.exe closes programs by force when it is told to, and also whenever its wait is longer than zero.
        Assert.Equal("/r /t 0", Power.Arguments(PowerAction.Restart));
        Assert.Equal("/s /t 0", Power.Arguments(PowerAction.ShutDown));
    }

    [Theory]
    [InlineData("Lock"), InlineData("SignOut"), InlineData("Sleep")]
    public void TheOthersNeverGoThroughShutdown(string action)
        => Assert.Equal("", Power.Arguments((PowerAction)Enum.Parse(typeof(PowerAction), action)));
}
