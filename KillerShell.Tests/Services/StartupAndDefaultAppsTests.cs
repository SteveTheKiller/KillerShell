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
            Assert.NotEqual("", one.Entry);
            Assert.True(one.File.Length == 0 || File.Exists(one.File), one.File);
        });

    /// <summary>What Task Manager and Windows Settings leave behind. A program nobody has turned off has nothing.</summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("020000000000000000000000", true)]
    [InlineData("060000000000000000000000", true)]
    [InlineData("0300000020A1B2C3D4E5DA01", false)]
    [InlineData("07000000", false)]
    public void WindowsMarkSaysWhetherAProgramIsOn(string? mark, bool on)
        => Assert.Equal(on, StartupApps.IsOn(mark == null ? null : [.. Enumerable.Range(0, mark.Length / 2).Select(i => Convert.ToByte(mark.Substring(i * 2, 2), 16))]));

    [Fact]
    public void AProgramTurnedOffIsMarkedWithTheTime()
    {
        var now = new DateTime(2026, 12, 14, 9, 30, 0, DateTimeKind.Utc);
        Assert.Equal(new byte[] { 2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }, StartupApps.Mark(on: true, now));
        byte[] off = StartupApps.Mark(on: false, now);
        Assert.Equal((12, 3, now), (off.Length, BitConverter.ToInt32(off, 0), DateTime.FromFileTimeUtc(BitConverter.ToInt64(off, 4))));
    }

    [Fact]
    public void AProgramsFileIsFoundForItsFolder()
    {
        string notepad = Path.Combine(Environment.SystemDirectory, "notepad.exe");
        Assert.Equal(notepad, StartupApps.FileIn("\"" + notepad + "\" /quiet"), ignoreCase: true);
        Assert.Equal(notepad, StartupApps.FileIn("notepad /quiet"), ignoreCase: true);   // Windows looks in its own folder
        Assert.Equal("", StartupApps.FileIn("C:\\no such folder\\gone.exe"));
        Assert.Equal("", StartupApps.FileIn("\\\\some-server\\share\\app.exe"));   // the server may be off
    }

    /// <summary>The name is another program's to choose, and the script runs as administrator.</summary>
    [Fact]
    public void AnOddNameStaysAName()
    {
        string script = StartupApps.MarkScript(new StartupApp("x", "x", StartupPlace.MachineRun32, "it's'; Remove-Item C:\\ #"), [2, 0]);
        Assert.Contains(@"'HKEY_LOCAL_MACHINE\Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run32','it''s''; Remove-Item C:\ #',[byte[]](2,0)", script);
    }

    [Fact]
    public void ATypeWithNoAppSaysSo()
        => Assert.Equal("", DefaultApps.For(".killershell-no-such-type"));

    /// <summary>Windows always has something for a text file, if only Notepad. Reads this PC and changes nothing.</summary>
    [Fact]
    public void TheAppForATypeIsRead()
    {
        Assert.NotEqual("", DefaultApps.For(".txt"));
        var apps = DefaultApps.Read();
        Assert.Equal(["http", "mailto", ".htm", ".pdf", ".jpg", ".png", ".mp3", ".mp4", ".txt", ".zip"], apps.Select(one => one.Type));
        // The app in use isn't one of the others, and none of them is listed twice or by a name nobody could read.
        Assert.All(apps, one =>
        {
            Assert.DoesNotContain(one.Name, one.Others!.Select(other => other.Name));
            Assert.Equal(one.Others!.Select(other => other.Name).Distinct(), one.Others!.Select(other => other.Name));
            Assert.All(one.Others!, other => Assert.False(other.Name.StartsWith("@") || other.Name.StartsWith("ms-resource"), other.Name));
        });
    }

    [Theory]
    [InlineData("Some App & Co", "", false, "ms-settings:defaultapps?registeredAppUser=Some%20App%20%26%20Co")]
    [InlineData("Some App", "", true, "ms-settings:defaultapps?registeredAppMachine=Some%20App")]
    [InlineData("AppX123", "Maker.Photos_8wekyb3d8bbwe!App", false, "ms-settings:defaultapps?registeredAUMID=Maker.Photos_8wekyb3d8bbwe%21App")]
    public void AChoiceOpensThatAppsPage(string name, string appId, bool everyone, string page)
        => Assert.Equal(page, DefaultApps.PageFor(name, appId, everyone));
}
