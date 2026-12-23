using System;
using System.Diagnostics;
using System.IO;
using System.Text;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// Removing the Windows package ends every KillerShell of that user. An all-users uninstall from a normal account
// has two: the one that asked for permission, still cleaning up, and the administrator's. The step here is a
// harmless one, because the real one would remove the package of whoever runs these tests.
public sealed class PackageRemovalWaitTests
{
    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void TheStepWaitsForTheLastCopyToClose(int last)
    {
        using var first = Waiting();
        using var second = Waiting();
        var copies = new[] { first, second };
        try
        {
            End(copies[1 - last]);
            using var step = PowerShell(PackageIdentity.AfterExit("'removed'", first.Id, second.Id));
            Assert.False(step.WaitForExit(3000), "The step ran while a copy was still open.");
            End(copies[last]);
            Assert.True(step.WaitForExit(30000), "The step never ran.");
            Assert.Equal("removed", step.StandardOutput.ReadToEnd().Trim());
        }
        finally
        {
            foreach (var copy in copies) End(copy);
        }
    }

    private static Process Waiting() => Start("ping.exe", "-n 90 127.0.0.1");

    private static Process PowerShell(string script) => Start(@"WindowsPowerShell\v1.0\powershell.exe",
        "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(script)));

    private static Process Start(string exe, string arguments)
        => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, exe), arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
        })!;

    private static void End(Process process)
    {
        if (process.HasExited) return;
        process.Kill();
        process.WaitForExit();
    }
}
