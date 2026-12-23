using System;
using System.ComponentModel;
using System.IO;
using System.Windows;
using System.Windows.Markup;
using KillerFamily.Deployment;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// An open window was reported as "Uninstall could not request administrator access", followed by Windows'
// words for a second installation. KeeperTests has the open window itself.
public sealed class UninstallFailureTests
{
    [Fact]
    public void AnythingElseGivesItsOwnReason()
    {
        // KillerShell is being installed or removed by another process right now.
        var busy = new Win32Exception(InstallerExitCodes.Busy);
        Assert.Equal("Str_Dlg_UninstallFailed " + busy.Message, UninstallRemoval.FailureMessage(busy, key => key + " {0}"));
        Assert.Equal("Str_Dlg_UninstallFailed disk", UninstallRemoval.FailureMessage(new IOException("disk"), key => key + " {0}"));
    }

    [Fact]
    public void EveryLanguageHasBothMessages()
    {
        foreach (string file in Directory.GetFiles(Path.Combine(FindRepoRoot(), "Strings"), "*.xaml"))
        {
            var loaded = (ResourceDictionary)XamlReader.Parse(File.ReadAllText(file));
            string name = Path.GetFileName(file);
            string running = loaded["Str_Dlg_UninstallStillRunning"] as string ?? "", failed = loaded["Str_Dlg_UninstallFailed"] as string ?? "";
            Assert.True(running.Contains("KillerShell") && running.Contains("\n"), name + " says \"" + running + "\".");
            Assert.True(failed.EndsWith("\n{0}", StringComparison.Ordinal), name + " says \"" + failed + "\".");
        }
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory != null && !File.Exists(Path.Combine(directory.FullName, "KillerShell.csproj")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("KillerShell repository root not found.");
    }
}
