using System;
using System.Linq;
using Xunit;

namespace KillerShell.Tests.Shell;

// The Run prompt's line splitting and history (Controls/RunDialog.xaml.cs). No window: both are plain functions.
public sealed class RunDialogParseTests
{
    private static bool None(string path) => false;

    [Theory]
    [InlineData("notepad", "notepad", "")]
    [InlineData("control printers", "control", "printers")]
    [InlineData("  cmd /k dir  ", "cmd", "/k dir")]
    [InlineData("\"C:\\Program Files\\app.exe\" --flag x", "C:\\Program Files\\app.exe", "--flag x")]
    [InlineData("https://killershell.net/some page", "https://killershell.net/some page", "")]
    [InlineData("shell:startup", "shell:startup", "")]
    public void SplitsTheLineTheWayRunDoes(string line, string file, string arguments)
        => Assert.Equal((file, arguments), RunDialog.Parse(line, None));

    [Fact]
    public void AWholePathWithSpacesOpensAsOnePiece()
        => Assert.Equal(("C:\\Program Files", ""), RunDialog.Parse("C:\\Program Files", path => path == "C:\\Program Files"));

    [Fact]
    public void EnvironmentVariablesExpandFirst()
        => Assert.Equal(Environment.ExpandEnvironmentVariables("%windir%") + "\\notepad.exe",
            RunDialog.Parse("%windir%\\notepad.exe", None).File);

    [Fact]
    public void HistoryKeepsTheNewestFirstWithoutRepeatsAndCapsAtTwentySix()
    {
        var history = Enumerable.Range(0, 30).Select(i => "cmd" + i).ToList();
        var next = RunDialog.Remember(history, "CMD5");
        Assert.Equal("CMD5", next[0]);
        Assert.DoesNotContain("cmd5", next.Skip(1));
        Assert.Equal(26, next.Count);
    }
}
