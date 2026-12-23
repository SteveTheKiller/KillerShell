using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The name Windows' own taskbar knows KillerShell's windows by. It has to be the one Windows gives the Start
/// menu's shortcut, or a pinned KillerShell and its windows are two buttons.</summary>
public sealed class TaskbarIdTests
{
    private const string ProgramFiles = @"C:\Program Files";

    [Theory]
    // As Get-StartApps lists programs that have no id of their own.
    [InlineData(@"C:\Program Files\KillerShell\KillerShell.exe", @"{6D809377-6AF0-444B-8957-A3773F02200E}\KillerShell\KillerShell.exe")]
    [InlineData(@"c:\program files\KillerShell\KillerShell.exe", @"{6D809377-6AF0-444B-8957-A3773F02200E}\KillerShell\KillerShell.exe")]
    [InlineData(@"C:\Users\Demo\AppData\Local\Programs\KillerShell\KillerShell.exe", @"C:\Users\Demo\AppData\Local\Programs\KillerShell\KillerShell.exe")]
    [InlineData(@"C:\Program Files of mine\KillerShell.exe", @"C:\Program Files of mine\KillerShell.exe")]
    public void AWindowGoesByTheNameWindowsGivesTheShortcut(string exe, string expected)
        => Assert.Equal(expected, PackageIdentity.TaskbarId(exe, ProgramFiles));

    [Fact]
    public void APathLongerThanWindowsTakesGetsAShortNameInstead()
    {
        string deep = @"D:\" + new string('a', 140) + @"\KillerShell.exe";
        Assert.Equal("SteveTheKiller.KillerShell", PackageIdentity.TaskbarId(deep, ProgramFiles));
    }
}
