using System;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// explorer.exe and rundll32.exe by bare name resolve against the app folder and the current
// directory before System32, so a planted copy beside a document could run instead. The admin
// relaunches start in System32 so the elevated process never inherits a browsed folder as its
// current directory; the folder travels in --cwd instead.
public sealed class SystemLaunchPathTests
{
    private static readonly string System32 = Environment.GetFolderPath(Environment.SpecialFolder.System);

    [Fact]
    public void ExplorerAndRundll32AreFullSystemPaths()
    {
        Assert.Equal(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe"), SystemTools.Explorer, ignoreCase: true);
        Assert.Equal(Path.Combine(System32, "rundll32.exe"), SystemTools.Rundll32, ignoreCase: true);
        Assert.True(File.Exists(SystemTools.Explorer));
        Assert.True(File.Exists(SystemTools.Rundll32));
    }

    [Fact]
    public void AnAdminRelaunchStartsInSystem32()
    {
        var psi = ElevatedRelaunch.Info(@"C:\Apps\KillerShell.exe", "--terminal-profile x --cwd \"D:\\Downloads\\kit\"");

        Assert.Equal("runas", psi.Verb);
        Assert.True(psi.UseShellExecute);
        Assert.Equal(System32, psi.WorkingDirectory, ignoreCase: true);
        Assert.Equal("--terminal-profile x --cwd \"D:\\Downloads\\kit\"", psi.Arguments);
    }

    [Fact]
    public void NoSourceLaunchesExplorerOrRundll32ByBareName()
    {
        var bare = new Regex("Process\\.Start\\(\\s*\"(explorer|rundll32)(\\.exe)?\"", RegexOptions.IgnoreCase);
        var offenders = SourceFiles().Where(f => bare.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).ToList();

        Assert.True(offenders.Count == 0, "Bare-name launches in: " + string.Join(", ", offenders));
    }

    [Fact]
    public void EveryAdminRelaunchInElevationGoesThroughTheHelper()
    {
        string source = File.ReadAllText(Path.Combine(Root(), "Shell", "Elevation.cs"));

        Assert.DoesNotContain("Verb = \"runas\"", source);
    }

    private static System.Collections.Generic.IEnumerable<string> SourceFiles()
    {
        string root = Root();
        foreach (string dir in new[] { "Shell", "Services", "Tools", "Controls", "Terminal" })
            foreach (string f in Directory.EnumerateFiles(Path.Combine(root, dir), "*.cs", SearchOption.AllDirectories))
                yield return f;
        foreach (string f in Directory.EnumerateFiles(root, "*.cs")) yield return f;
    }

    private static string Root()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
            if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
        throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
    }
}
