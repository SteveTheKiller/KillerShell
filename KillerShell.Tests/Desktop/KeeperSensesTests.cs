using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What the keeper goes by when the taskbar is quiet, on real programs without a window.</summary>
public sealed class KeeperSensesTests
{
    [Fact]
    public void AProgramThatRunsInCirclesIsWorking()
    {
        // The command window's own thread counts without an end.
        using var program = Quiet("/d /c for /l %i in (0,0,1) do @rem");
        try
        {
            using var look = new ProcessLook(program);
            look.Take();
            Thread.Sleep(500);
            Assert.Equal(BarSign.Working, look.Take());
        }
        finally { End(program); }
    }

    [Fact]
    public void AProgramThatStandsStillDoesNothing()
    {
        using var program = Quiet("/d /c pause");         // waits for a key nobody presses
        try
        {
            using var look = new ProcessLook(program);
            Thread.Sleep(1000);                           // done starting
            look.Take();
            for (int i = 0; i < 3; i++)
            {
                Thread.Sleep(500);
                Assert.Equal(BarSign.Nothing, look.Take());
            }
        }
        finally { End(program); }
    }

    [Fact]
    public void AProgramThatIsGoneDoesNothing()
    {
        using var program = Quiet("/d /c exit 3");
        using var look = new ProcessLook(program);
        Assert.True(program.WaitForExit(20000));
        Assert.Equal(BarSign.Nothing, look.Take());
    }

    [Theory]
    [InlineData(50, 40, 70, false)]
    [InlineData(89, 40, 70, false)]
    [InlineData(90, 40, 70, true)]        // the share of the memory chips in use
    [InlineData(60, 3, 100, true)]        // and what Windows can still hand out, page file included
    public void MemoryIsTightWhenEitherKindRunsOut(int load, long free, long all, bool tight)
        => Assert.Equal(tight, PcMemory.IsTight(load, free, all));

    [Fact]
    public void ThisPcSaysHowMuchOfItsMemoryIsInUse()
        => Assert.InRange(PcMemory.Load(), 1, 100);

    [Fact]
    public void AFileJobSaysWhenFilesMoveAndWhenItOnlyWaits()
    {
        var said = new List<bool>();
        FileJob.Moving = said.Add;
        try
        {
            using (FileJob.Begin())
            {
                using (FileJob.Begin()) { }               // a second one at the same time changes nothing
                Assert.Equal([true], said);
                using (FileJob.Wait()) Assert.Equal([true, false], said);   // a question is on screen
                Assert.Equal([true, false, true], said);
            }
            Assert.Equal([true, false, true, false], said);
        }
        finally { FileJob.Moving = null; }
    }

    /// <summary>The keeper and the taskbar write into the same file.</summary>
    [Fact]
    public async Task ALineWaitsForTheOtherProgramToFinishWriting()
    {
        string path = Path.Combine(Path.GetTempPath(), "KsBarLog" + Guid.NewGuid().ToString("N") + ".log");
        try
        {
            var other = File.Open(path, FileMode.Create, FileAccess.Write, FileShare.None);
            var done = Task.Factory.StartNew(() => { Thread.Sleep(60); other.Dispose(); }, TaskCreationOptions.LongRunning);
            BarLog.Append(path, "a line");
            await done;
            Assert.Equal(["a line"], File.ReadAllLines(path));
        }
        finally { File.Delete(path); }
    }

    private static Process Quiet(string arguments) => Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "cmd.exe"), arguments)
        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardInput = true, RedirectStandardOutput = true })!;

    private static void End(Process program)
    {
        if (!program.HasExited) program.Kill();
        program.WaitForExit(5000);
    }
}
