using System;
using System.IO;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class StartupAndDefaultAppsTests
{
    [Theory]
    [InlineData("\"C:\\Some Place\\app.exe\" --quiet", "C:\\Some Place\\app.exe")]
    [InlineData("C:\\Some Place\\app.exe /background", "C:\\Some Place\\app.exe")]
    [InlineData("C:\\Tools\\my.exe.old\\app.EXE", "C:\\Tools\\my.exe.old\\app.EXE")]
    [InlineData("rundll32.exe some.dll,Start", "rundll32.exe")]
    [InlineData("C:\\Scripts\\start.cmd now", "C:\\Scripts\\start.cmd")]
    [InlineData("\"C:\\never closed.exe", "C:\\never closed.exe")]
    [InlineData("", "")]
    public void TheProgramIsFoundInItsCommand(string command, string program)
        => Assert.Equal(program, StartupApps.ProgramIn(command));

    [Fact]
    public void AProgramGoesByTheNameInItsFile()
    {
        string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Assert.Equal("Notepad", StartupApps.NameOf("SomeValue", "\"" + notepad + "\" /quiet"));
        // One that only starts another program says nothing of what it starts.
        Assert.Equal("My script", StartupApps.NameOf("My script", Path.Combine(Environment.SystemDirectory, "rundll32.exe") + " some.dll,Start"));
        Assert.Equal("Gone", StartupApps.NameOf("Gone", "\"C:\\no such folder\\gone.exe\""));
    }

    /// <summary>Reads this PC and changes nothing.</summary>
    [Fact]
    public void ThisPcsStartupAppsAreRead()
        => Assert.All(StartupApps.Read(), one =>
        {
            Assert.NotEqual("", one.Name);
            Assert.False(one.Command.EndsWith("desktop.ini", StringComparison.OrdinalIgnoreCase));
        });

    [Fact]
    public void ATypeWithNoAppSaysSo()
        => Assert.Equal("", DefaultApps.For(".killershell-no-such-type"));

    /// <summary>Windows always has something for a text file, if only Notepad. Reads this PC and changes nothing.</summary>
    [Fact]
    public void TheAppForATypeIsRead()
    {
        Assert.NotEqual("", DefaultApps.For(".txt"));
        Assert.Equal(["http", "mailto", ".pdf", ".jpg", ".mp3", ".mp4", ".txt"], DefaultApps.Read().Select(one => one.Type));
    }
}
