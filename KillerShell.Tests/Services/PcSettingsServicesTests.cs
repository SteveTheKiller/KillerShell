using System;
using System.Linq;
using System.Windows.Media;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What PC Settings' newer pages work out for themselves. None of these change anything in Windows.</summary>
public sealed class PcSettingsServicesTests
{
    [Fact]
    public void AnAccentPaletteRunsFromLightToDarkAroundTheAccent()
    {
        var palette = WindowsAccent.Palette(Color.FromRgb(0x00, 0x78, 0xD4), null);
        Assert.Equal(32, palette.Length);
        Assert.Equal([0x00, 0x78, 0xD4, 0x00], palette.Skip(12).Take(4).Select(b => (int)b));
        int[] light = [.. Enumerable.Range(0, 7).Select(i => palette[i * 4] + palette[i * 4 + 1] + palette[i * 4 + 2])];
        Assert.Equal(light.OrderByDescending(sum => sum), light);
        Assert.Equal(7, light.Distinct().Count());
    }

    [Fact]
    public void TheLastColorOfAPaletteIsKept()
    {
        var before = Enumerable.Range(0, 32).Select(i => (byte)i).ToArray();
        Assert.Equal([28, 29, 30, 31], WindowsAccent.Palette(Colors.Teal, before).Skip(28).Select(b => (int)b));
    }

    [Fact]
    public void WindowsKeepsAColorWithItsBlueFirst()
        => Assert.Equal(unchecked((int)0xFFD47800), WindowsAccent.Stored(Color.FromRgb(0x00, 0x78, 0xD4)));

    [Fact]
    public void UpdateHistoryLeavesOutTheStoreAndAllButTheNewestVirusDefinitions()
    {
        var day = new DateTime(2026, 11, 2);
        PastUpdate[] all =
        [
            new("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.2)", day, true, ""),
            new("9WZDNCRFJ3TJ-A.Store.App", day, true, "855e8a7c-ecb4-4ca3-b045-1dfa50104289"),
            new("2026-11 Cumulative Update (KB5000001)", day.AddDays(-1), true, "9482f4b4-e343-43b6-b170-9a65bc822c77"),
            new("Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.1)", day.AddDays(-2), true, ""),
            new("A driver", day.AddDays(-3), false, ""),
        ];
        Assert.Equal([all[0], all[2], all[4]], WindowsUpdates.Worth(all));
    }

    [Fact]
    public void AnInstallScriptTakesOnlyUpdateIds()
    {
        string id = "f6ce46c1-971c-43f9-a2aa-783df125f003";
        Assert.Contains("'" + id + "'", WindowsUpdates.InstallScript([id], "pipe"));
        Assert.Throws<FormatException>(() => WindowsUpdates.InstallScript(["x';Remove-Item C:\\"], "pipe"));
    }

    [Theory]
    [InlineData(31.86, "DDR4-3200", "32 GB DDR4-3200")]
    [InlineData(7.99, "-", "8 GB")]
    [InlineData(0, "DDR5", "DDR5")]
    public void MemoryIsItsAmountAndThenItsKind(double gigabytes, string kind, string expected)
        => Assert.Equal(expected, PcInfo.Amount(gigabytes, kind));

    [Theory]
    [InlineData("OFFICE-PC", true)]
    [InlineData("pc2", true)]
    [InlineData("", false)]
    [InlineData("12345", false)]
    [InlineData("-pc", false)]
    [InlineData("pc-", false)]
    [InlineData("my pc", false)]
    [InlineData("pc_1", false)]
    [InlineData("ABCDEFGHIJKLMNOP", false)]
    public void APcNameFollowsWindowsRules(string name, bool fits) => Assert.Equal(fits, PcInfo.IsName(name));

    [Theory]
    [InlineData("Windows 10 Pro", 26200, "Windows 11 Pro")]   // what the registry still says on Windows 11
    [InlineData("Windows 10 Pro", 19045, "Windows 10 Pro")]
    [InlineData("Windows Server 2025 Standard", 26100, "Windows Server 2025 Standard")]
    public void WindowsElevenSaysSo(string product, int build, string edition) => Assert.Equal(edition, PcInfo.Edition(product, build));

    [Theory]
    [InlineData("\"C:\\Program Files\\App\\un.exe\" /S", "C:\\Program Files\\App\\un.exe", "/S")]
    [InlineData("C:\\Program Files\\App\\un.exe /S /x", "C:\\Program Files\\App\\un.exe", "/S /x")]
    [InlineData("MsiExec.exe /X{0A1B2C3D-0000-0000-0000-000000000000}", "MsiExec.exe", "/X{0A1B2C3D-0000-0000-0000-000000000000}")]
    [InlineData("\"C:\\App\\un.exe\"", "C:\\App\\un.exe", "")]
    public void AnUninstallCommandIsAProgramAndItsArguments(string command, string program, string arguments)
        => Assert.Equal((program, arguments), InstalledPrograms.Split(command));

    [Theory]
    [InlineData("MsiExec.exe /I{0A1B2C3D-0000-0000-0000-000000000000}", true, "{0A1B2C3D-0000-0000-0000-000000000000}", "msiexec.exe /X{0A1B2C3D-0000-0000-0000-000000000000}")]
    [InlineData("C:\\App\\un.exe", false, "App", "C:\\App\\un.exe")]
    public void AnInstallerPackageIsRemovedAndNotRepaired(string command, bool msi, string key, string expected)
        => Assert.Equal(expected, InstalledPrograms.UninstallCommand(command, msi, key));

    [Theory]
    [InlineData(1, 9, 23, "9-23")]        // Windows goes by when the PC is used
    [InlineData(1, 9, null, "8-17")]
    [InlineData(0, 9, 23, "8-17")]
    [InlineData(null, null, null, "8-17")]
    public void TheActiveHoursAreTheOnesWindowsGoesBy(int? state, int? from, int? to, string expected)
    {
        var hours = WindowsUpdates.ActiveHours(name => name switch
        {
            "SmartActiveHoursState" => state, "SmartActiveHoursStart" => from, "SmartActiveHoursEnd" => to,
            "ActiveHoursStart" => 8, "ActiveHoursEnd" => 17, _ => null,
        });
        Assert.Equal(expected, hours is { } set ? $"{set.From}-{set.To}" : "");
    }

    [Fact]
    public void NoActiveHoursAreShownWhenWindowsHasNone() => Assert.Null(WindowsUpdates.ActiveHours(_ => null));

    [Fact]
    public void KillerShellsOwnIdentityIsNotAProgramOfItsOwn()
    {
        Assert.False(InstalledPrograms.IsListed(PackageIdentity.PackageName));
        Assert.True(InstalledPrograms.IsListed("Northwind.Reader"));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("1.8.2.0", true)]             // saved before the folder was
    [InlineData("1.8.1.0|C:\\App", true)]
    [InlineData("1.8.2.0|C:\\Downloads", true)]
    [InlineData("1.8.2.0|c:\\app", false)]
    public void TheIdentityFollowsTheVersionAndTheFolder(string? saved, bool registers)
        => Assert.Equal(registers, PackageIdentity.NeedsRegistering(saved, "1.8.2.0", "C:\\App"));

    [Fact]
    public void OnlyTheNotificationServiceOfThisSignInIsRestarted()
    {
        var asked = new System.Collections.Generic.List<string>();
        bool Restart(string name) { asked.Add(name); return name == "WpnUserService_ours"; }
        Assert.True(WindowsNotifications.RestartOwn([("WpnUserService_theirs", 2), ("WpnUserService_ours", 1), ("WpnUserService_stopped", null)], 1, Restart));
        Assert.Equal(["WpnUserService_ours"], asked);
        Assert.False(WindowsNotifications.RestartOwn([("WpnUserService_theirs", 1)], 1, Restart));
    }

    [Fact]
    public void AServiceTellsWhoseSignInItBelongsTo()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Contains(self.SessionId, System.ServiceProcess.ServiceController.GetServices()
            .Where(service => service.ServiceName.StartsWith("WpnUserService_")).Select(service => WindowsNotifications.SessionOf(service.ServiceName) ?? -1));
        Assert.Null(WindowsNotifications.SessionOf("KillerShell has no such service"));
    }

    [Fact]
    public void AnInstallDateIsReadHoweverItWasWritten()
    {
        Assert.Equal(new DateTime(2026, 3, 9), InstalledPrograms.Day("20260309"));
        Assert.Null(InstalledPrograms.Day("yesterday"));
        Assert.Null(InstalledPrograms.Day(null));
    }
}
