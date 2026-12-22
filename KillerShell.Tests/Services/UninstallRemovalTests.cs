using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What happens to the exe itself, which is still running when it uninstalls its own copy.</summary>
public sealed class UninstallRemovalTests
{
    [Fact]
    public void AJustMeUninstallLeavesOnlyItsRunningExeAndLeavesItInTemp()
    {
        using var fixture = new Fixture("Programs");
        using var running = fixture.StartInstalledExe();

        using (var removal = UninstallRemoval.Begin(false, fixture.Environment, running.Process)) removal.Commit();

        Assert.False(running.Process.HasExited);
        Assert.False(Directory.Exists(fixture.InstallFolder));
        Assert.Empty(Directory.GetFileSystemEntries(Path.Combine(fixture.Root, "Programs")));
        string left = Assert.Single(Directory.GetFileSystemEntries(Path.Combine(fixture.Root, "Temp")));
        Assert.StartsWith(".KillerShell-uninstall-", Path.GetFileName(left));
    }

    [Fact]
    public void AnAllUsersUninstallHasWindowsDeleteItsRunningExeAtTheNextRestart()
    {
        using var fixture = new Fixture("");
        fixture.TrustMachineFolders();
        using var running = fixture.StartInstalledExe();
        string? atRestart = null;
        fixture.Environment.DeleteAtRestart = path => atRestart = path;

        using (var removal = UninstallRemoval.Begin(true, fixture.Environment, running.Process)) removal.Commit();

        Assert.False(running.Process.HasExited);
        Assert.False(Directory.Exists(fixture.InstallFolder));
        Assert.Equal(Assert.Single(Directory.GetFiles(fixture.Root, "*.exe")), atRestart);
        Assert.False(Directory.Exists(Path.Combine(fixture.Root, "Temp")));
    }

    [Fact]
    public void AnAllUsersUninstallThatWindowsWontFinishPutsTheExeBack()
    {
        using var fixture = new Fixture("");
        fixture.TrustMachineFolders();
        using var running = fixture.StartInstalledExe();
        fixture.Environment.DeleteAtRestart = _ => throw new UnauthorizedAccessException("refused");

        using (var removal = UninstallRemoval.Begin(true, fixture.Environment, running.Process))
            Assert.Throws<UnauthorizedAccessException>(() => removal.Commit());

        Assert.True(File.Exists(fixture.Image));
        Assert.Empty(Directory.GetFiles(fixture.Root, "*.exe"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void AnUninstallRunFromAnotherExeLeavesNothing(bool machine)
    {
        using var fixture = new Fixture(machine ? "" : "Programs");
        fixture.TrustMachineFolders();
        fixture.Environment.DeleteAtRestart = _ => throw new InvalidOperationException("The exe was free to delete.");

        using (var removal = UninstallRemoval.Begin(machine, fixture.Environment)) removal.Commit();

        Assert.Empty(Directory.GetFiles(fixture.Root, "*", SearchOption.AllDirectories));
    }

    private sealed class Fixture : IDisposable
    {
        internal void TrustMachineFolders()
        {
            const string trusted = "O:BAG:BAD:P(A;OICI;FA;;;SY)(A;OICI;FA;;;BA)";
            var folder = new DirectorySecurity();
            folder.SetSecurityDescriptorSddlForm(trusted);
            var file = new FileSecurity();
            file.SetSecurityDescriptorSddlForm(trusted);
            Environment.ReadDirectorySecurity = _ => folder;
            Environment.ReadFileSecurity = _ => file;
            Environment.ReadCreatorOwner = () => new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null);
        }

        internal readonly string Root = Path.Combine(Path.GetTempPath(), "KillerShell-removal-" + Guid.NewGuid().ToString("N"));
        internal readonly string InstallFolder, Image;
        internal readonly UninstallRemoval.EnvironmentBoundary Environment;

        internal Fixture(string parent)
        {
            InstallFolder = Path.Combine(Root, parent, "KillerShell");
            Image = Path.Combine(InstallFolder, "KillerShell.exe");
            Directory.CreateDirectory(InstallFolder);
            File.WriteAllText(Image, "installed exe");
            Environment = new UninstallRemoval.EnvironmentBoundary { Folder = _ => Root, Processes = () => Array.Empty<Process>() };
        }

        internal Running StartInstalledExe()
        {
            string source = Path.Combine(Root, "Waiter.cs");
            File.WriteAllText(source, "class Waiter { static void Main() { System.Console.WriteLine(\"ready\"); System.Console.ReadLine(); } }");
            using var compiler = Process.Start(new ProcessStartInfo(Path.Combine(RuntimeEnvironment.GetRuntimeDirectory(), "csc.exe"),
                "/nologo /target:exe /out:\"" + Image + "\" \"" + source + "\"") { UseShellExecute = false, CreateNoWindow = true })!;
            Assert.True(compiler.WaitForExit(15000));
            Assert.Equal(0, compiler.ExitCode);
            var process = Process.Start(new ProcessStartInfo(Image)
            {
                UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true,
            })!;
            var running = new Running(process);
            Assert.Equal("ready", process.StandardOutput.ReadLine());
            return running;
        }

        public void Dispose()
        {
            Assert.StartsWith(Path.GetFullPath(Path.GetTempPath()), Path.GetFullPath(Root), StringComparison.OrdinalIgnoreCase);
            // Windows can hold an exe for a moment after its process ends.
            for (int attempt = 0; ; attempt++)
                try { Directory.Delete(Root, true); return; }
                catch (Exception error) when (attempt < 50 && error is IOException or UnauthorizedAccessException)
                { System.Threading.Thread.Sleep(100); }
        }
    }

    private sealed class Running : IDisposable
    {
        internal readonly Process Process;
        internal Running(Process process) { Process = process; }
        public void Dispose()
        {
            if (!Process.HasExited) { Process.Kill(); Process.WaitForExit(); }
            Process.Dispose();
        }
    }
}
