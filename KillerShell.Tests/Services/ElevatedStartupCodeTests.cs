using System;
using System.IO;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Services;

// An elevated terminal must never run the per-user copies under %LOCALAPPDATA%\KillerShell:
// any medium process running as the user can edit KillerPrompt.ps1 or plant a module there.
[Collection("Bundled module startup")]
public sealed class ElevatedStartupCodeTests : IDisposable
{
    private readonly string _base = Path.Combine(Path.GetTempPath(), "ks-elevbase-" + Guid.NewGuid().ToString("N"));
    private readonly string _userRoot = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "KillerShell");

    public ElevatedStartupCodeTests()
    {
        Directory.CreateDirectory(_base);
        MainWindow.ElevatedBase = _base;     // never the real %ProgramData% from a test
    }

    public void Dispose()
    {
        MainWindow.ElevatedBase = null;
        try { Directory.Delete(_base, recursive: true); } catch { }
    }

    [Fact]
    public void AnElevatedPowerShellTabNeverDotSourcesTheUsersPrompt()
    {
        string args = MainWindow.PromptArgs(elevated: true);

        Assert.DoesNotContain(MainWindow.PromptScriptPath.Replace("'", "''"), args, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(_userRoot, args, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnElevatedWslTabNeverSourcesTheUsersPrompt()
    {
        string setup = MainWindow.BashPromptSetup("Ubuntu", elevated: true);

        Assert.DoesNotContain(_userRoot, setup, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void AnElevatedModulePathDropsTheUsersModuleCopies()
    {
        string user = Path.Combine(_userRoot, "Modules", "1.6.3.0");
        string path = MainWindow.ElevatedModulePath(@"C:\Windows\system32\WindowsPowerShell\v1.0\Modules;" + user);

        Assert.DoesNotContain(user, path, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(@"C:\Windows\system32\WindowsPowerShell\v1.0\Modules", path);
    }

    [Fact]
    public void AnUnelevatedTabStillUsesTheUsersEditablePrompt()
    {
        if (Environment.GetEnvironmentVariable("KS_PROMPT") == "0") return;

        string args = MainWindow.PromptArgs(elevated: false);

        Assert.Contains(MainWindow.PromptScriptPath.Replace("'", "''"), args, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void ATamperedModuleFileIsRewrittenFromTheExe()
    {
        string root = Path.Combine(_base, "mods");
        MainWindow.UnpackModule("KillerScripts", root);
        string psm1 = Path.Combine(root, "KillerScripts", "KillerScripts.psm1");
        string shipped = File.ReadAllText(psm1);
        File.WriteAllText(psm1, "Start-Process calc.exe");

        MainWindow.UnpackModule("KillerScripts", root);

        Assert.Equal(shipped, File.ReadAllText(psm1));
    }

    [ElevatedFact]
    public void AnElevatedTabDotSourcesTheShippedPromptFromTheAdminFolder()
    {
        string args = MainWindow.PromptArgs(elevated: true);
        string? script = MainWindow.ElevatedPromptPath(TerminalShellKind.PowerShell);

        Assert.NotNull(script);
        Assert.StartsWith(_base, script!, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(script!.Replace("'", "''"), args, StringComparison.OrdinalIgnoreCase);
        Assert.True(AdminOnlyFolder.IsAdminOnly(Path.GetDirectoryName(script)!));
    }
}
