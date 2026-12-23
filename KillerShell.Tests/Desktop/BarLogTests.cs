using System;
using System.IO;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

public sealed class BarLogTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KsBarLog" + Guid.NewGuid().ToString("N"));

    public void Dispose() { if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true); }

    [Fact]
    public void ALongLogKeepsItsNewestLinesWhole()
    {
        string path = Path.Combine(_folder, "taskbar.log");
        for (int i = 0; i < 3000; i++) BarLog.Append(path, $"line {i} " + new string('x', 60));
        string[] lines = File.ReadAllLines(path);
        Assert.InRange(new FileInfo(path).Length, 1, 70 * 1024);
        Assert.StartsWith("line 2999 ", lines.Last());
        Assert.All(lines, line => Assert.StartsWith("line ", line));
        Assert.Equal(Enumerable.Range(3000 - lines.Length, lines.Length), lines.Select(line => int.Parse(line.Split(' ')[1])));
    }

    [Fact]
    public void ALogInUseIsLeftAlone()
    {
        Directory.CreateDirectory(_folder);
        string path = Path.Combine(_folder, "taskbar.log");
        using (File.Open(path, FileMode.Create, FileAccess.Write, FileShare.None)) BarLog.Append(path, "a line");
        Assert.Equal(0, new FileInfo(path).Length);
    }
}
