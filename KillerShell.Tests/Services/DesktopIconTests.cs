using System;
using System.IO;
using System.Text.RegularExpressions;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>An install only puts KillerShell's icon on the desktop or takes it away when someone was asked. The desktop here is a
/// folder of the test's own.</summary>
public sealed class DesktopIconTests : IDisposable
{
    private readonly string _desktop = Path.Combine(Path.GetTempPath(), "killershell-desktop-" + Guid.NewGuid().ToString("N"));
    private readonly string _icon, _own, _everyone;

    public DesktopIconTests()
    {
        Directory.CreateDirectory(_desktop);
        _icon = Path.Combine(_desktop, "KillerShell.lnk");
        _own = Program("own");
        _everyone = Program("everyone");
    }

    public void Dispose() => Directory.Delete(_desktop, recursive: true);

    [Fact]
    public void ASilentInstallLeavesTheIconThatIsThere()
    {
        ShortcutTarget.Create(_icon, _own, "");
        byte[] before = File.ReadAllBytes(_icon);

        DesktopIcon.Set(_icon, wanted: null, _own);

        Assert.True(File.Exists(_icon), "The icon is gone.");
        Assert.Equal(before, File.ReadAllBytes(_icon));
    }

    [Fact]
    public void ASilentInstallPutsNoIconThere()
    {
        DesktopIcon.Set(_icon, wanted: null, _own);

        Assert.False(File.Exists(_icon));
    }

    [Fact]
    public void TheInstallDialogsBoxDecides()
    {
        DesktopIcon.Set(_icon, wanted: true, _own);
        Assert.Equal(_own, ShortcutTarget.RawPath(_icon), ignoreCase: true);

        DesktopIcon.Set(_icon, wanted: false, _own);
        Assert.False(File.Exists(_icon));
    }

    // Removing the account's copy, which an install for everyone replaces, deletes its shortcuts.
    [Fact]
    public void TheIconGoesOverToTheCopyThatStays()
    {
        ShortcutTarget.Create(_icon, _own, "");

        DesktopIcon.HandOver(_icon, _everyone, () => File.Delete(_icon));

        Assert.True(File.Exists(_icon), "The icon is gone.");
        Assert.Equal(_everyone, ShortcutTarget.RawPath(_icon), ignoreCase: true);
    }

    [Fact]
    public void NoIconComesUpWhereThereWasNone()
    {
        DesktopIcon.HandOver(_icon, _everyone, () => { });

        Assert.False(File.Exists(_icon));
    }

    [Fact]
    public void ARemovalThatFailsLeavesTheIconWithItsCopy()
    {
        ShortcutTarget.Create(_icon, _own, "");

        Assert.Throws<IOException>(() => DesktopIcon.HandOver(_icon, _everyone, () =>
        {
            File.Delete(_icon);
            throw new IOException("The copy is open.");
        }));

        Assert.True(File.Exists(_icon), "The icon is gone.");
        Assert.Equal(_own, ShortcutTarget.RawPath(_icon), ignoreCase: true);
    }

    [Fact]
    public void TheSilentInstallAndTheRemovalOfASecondCopyKeepTheIcon()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "KillerShell.csproj"))) root = Path.GetDirectoryName(root);
        if (root == null) throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        string app = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));
        var silent = Regex.Match(app, @"private static int DoSilentInstall\(\).*?private static bool DoInstall", RegexOptions.Singleline);
        Assert.True(silent.Success);
        Assert.Contains("InstallForCurrentUser(wantDesktop: null)", silent.Value);
        var removal = Regex.Match(app, @"private static void RemovePerUserInstall\(\).*?private static void RemoveInstallConflict", RegexOptions.Singleline);
        Assert.True(removal.Success);
        Assert.Contains("DesktopIcon.HandOver(DesktopLnk, MachineInstallExe,", removal.Value);
        // So does starting with Windows, whichever of the two copies goes. OtherCopyTests has what the call does.
        Assert.Contains("OtherCopy.LeaveStartup(InstallExe, MachineInstallExe)", removal.Value);
        Assert.Contains("OtherCopy.LeaveStartup(MachineInstallExe, current)", app);
    }

    private string Program(string folder)
    {
        string exe = Path.Combine(_desktop, folder, "KillerShell.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(exe)!);
        File.WriteAllText(exe, "");
        return exe;
    }
}
