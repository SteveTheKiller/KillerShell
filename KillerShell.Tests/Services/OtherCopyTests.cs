using System;
using System.IO;
using KillerShell.Services;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>KillerShell can be installed for one account and for everyone at once, and both copies use the same settings. Removing
/// one leaves the other as it was. The keys here are made up for the test and deleted after it.</summary>
public sealed class OtherCopyTests : IDisposable
{
    private const string Account = @"C:\Users\Example\AppData\Local\Programs\KillerShell\KillerShell.exe";
    private const string Everyone = @"C:\Program Files\KillerShell\KillerShell.exe";
    private static readonly string[] Markers = ["Installed", "InstallPath", "Version"];

    private readonly string _path = @"Software\KillerShellTests\" + Guid.NewGuid().ToString("N");
    private readonly RegistryKey _key;

    public OtherCopyTests()
    {
        _key = Registry.CurrentUser.CreateSubKey(_path);
        _key.SetValue("Theme", "Light");
        _key.SetValue("Installed", "1");
        _key.SetValue("InstallPath", Account);
        _key.SetValue("Version", "1.8.3");
        using var bars = _key.CreateSubKey("Bars");
        bars.SetValue("Edge", "Top");
    }

    public void Dispose()
    {
        _key.Dispose();
        Registry.CurrentUser.DeleteSubKeyTree(_path, throwOnMissingSubKey: false);
    }

    [Fact]
    public void TheSettingsStayForTheOtherCopy()
    {
        OtherCopy.RemoveSettings(Registry.CurrentUser, _path, Markers, stays: true);

        Assert.Equal("Light", _key.GetValue("Theme"));
        using var bars = _key.OpenSubKey("Bars");
        Assert.Equal("Top", bars?.GetValue("Edge"));
        foreach (string marker in Markers) Assert.Null(_key.GetValue(marker));
    }

    [Fact]
    public void TheLastCopyTakesTheSettingsWithIt()
    {
        OtherCopy.RemoveSettings(Registry.CurrentUser, _path, Markers, stays: false);

        using var left = Registry.CurrentUser.OpenSubKey(_path);
        Assert.Null(left);
    }

    [Theory]
    // It started the copy that goes: the one that stays takes over, with the same arguments.
    [InlineData("\"" + Account + "\" --minimized", Account, Everyone, "\"" + Everyone + "\" --minimized")]
    [InlineData("\"" + Everyone + "\" --keeper", Everyone, Account, "\"" + Account + "\" --keeper")]
    [InlineData("\"" + Account + "\"", Account, Everyone, "\"" + Everyone + "\"")]
    // It started the one that stays.
    [InlineData("\"" + Everyone + "\" --minimized", Account, Everyone, "\"" + Everyone + "\" --minimized")]
    // No other copy stays, and it started this one, or a file that is gone.
    [InlineData("\"" + Account + "\" --minimized", Account, null, null)]
    [InlineData("\"C:\\Nowhere\\KillerShell.exe\" --minimized", Account, null, null)]
    public void TheEntryThatStartsItWithWindowsFollowsTheCopyThatStays(string before, string removed, string? stays, string? after)
    {
        _key.SetValue("KillerShell", before);

        OtherCopy.LeaveStartup(_key, "KillerShell", removed, stays);

        Assert.Equal(after, _key.GetValue("KillerShell"));
    }

    [Fact]
    public void APortableCopyGoesOnStartingWithWindows()
    {
        string portable = Path.GetTempFileName();
        try
        {
            string entry = "\"" + portable + "\" --minimized";
            _key.SetValue("KillerShell", entry);

            OtherCopy.LeaveStartup(_key, "KillerShell", Account, stays: null);

            Assert.Equal(entry, _key.GetValue("KillerShell"));
        }
        finally { File.Delete(portable); }
    }

    [Fact]
    public void NoEntryIsMadeWhereThereWasNone()
    {
        OtherCopy.LeaveStartup(_key, "KillerShell", Account, Everyone);
        OtherCopy.LeaveStartup(null, "KillerShell", Account, Everyone);

        Assert.Null(_key.GetValue("KillerShell"));
    }
}
