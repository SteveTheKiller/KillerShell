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

/// <summary>The keeper's rules, with a bar that is not a process and a clock the test moves.</summary>
public sealed class KeeperTests
{
    private static readonly DateTime Noon = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ThreeFailuresInFiveMinutesAreTooMany()
    {
        string? saved = null;
        DateTime now = Noon;
        FailureLog Log() => new(() => saved, value => saved = value, () => now);

        Assert.True(Log().Record());
        now = now.AddMinutes(4);
        // Another process reads what the first one saved, so a keeper and a bar that keep
        // restarting each other run into the same limit.
        Assert.True(Log().Record());
        now = now.AddSeconds(59);
        Assert.False(Log().Record());
        // Having given up, the next start begins with a clean slate.
        Assert.True(Log().Record());
    }

    [Fact]
    public void FailuresOlderThanFiveMinutesAreForgotten()
    {
        string? saved = null;
        DateTime now = Noon;
        var log = new FailureLog(() => saved, value => saved = value, () => now);
        for (int i = 0; i < 10; i++)
        {
            Assert.True(log.Record());
            now = now.AddMinutes(2.6);
        }
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("1,2,x")]
    [InlineData("")]
    public void ADamagedFailureListCountsAsEmpty(string damaged)
    {
        string? saved = damaged;
        var log = new FailureLog(() => saved, value => saved = value, () => Noon);
        Assert.True(log.Record());
        Assert.True(log.Record());
        Assert.False(log.Record());
    }

    [Fact]
    public void ACrashedBarIsStartedAgainUntilTheLimit()
    {
        using var rig = new Rig();
        rig.OnStart = bar => bar.Crash();
        Assert.Equal(KeeperResult.GaveUp, rig.Run());
        Assert.Equal(3, rig.Bars.Count);
    }

    [Fact]
    public void ABarThatWontStartCountsAsACrash()
    {
        using var rig = new Rig();
        rig.OnStart = _ => throw new System.ComponentModel.Win32Exception(5);
        Assert.Equal(KeeperResult.GaveUp, rig.Run());
        Assert.Equal(3, rig.Bars.Count);
    }

    [Fact]
    public void ASilentBarIsReplaced()
    {
        using var rig = new Rig();
        rig.OnStart = bar =>
        {
            if (rig.Bars.Count == 1) rig.Beat.Set();      // alive once, then frozen
            else rig.Exit.Set();
        };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(2, rig.Bars.Count);
        Assert.True(rig.Bars[0].Killed);
        Assert.Equal(1 + Keeper.SilentPollsAllowed, rig.Bars[0].Polls);   // the beat, then the silence
    }

    [Fact]
    public void ABarStillStartingGetsLongerThanAFrozenOne()
    {
        using var rig = new Rig();
        rig.OnStart = bar => { if (rig.Bars.Count == 2) rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(Keeper.StartPollsAllowed, rig.Bars[0].Polls);
        Assert.True(Keeper.StartPollsAllowed > Keeper.SilentPollsAllowed);
    }

    [Fact]
    public void ABarThatIsSlowButWorkingIsLeftAlone()
    {
        using var rig = new Rig();
        rig.OnStart = _ => rig.Beat.Set();
        rig.OnPoll = bar =>
        {
            bar.Sign = bar.Polls % 2 == 0 ? BarSign.Working : BarSign.Paging;
            if (bar.Polls == 40) rig.Beat.Set();      // 80 seconds later it is there again
            if (bar.Polls == 60) rig.Exit.Set();
        };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Single(rig.Bars);
    }

    [Fact]
    public void ABarThatWorksForeverAndNeverAnswersIsReplacedToo()
    {
        using var rig = new Rig();
        rig.OnStart = _ => { if (rig.Bars.Count == 1) rig.Beat.Set(); else rig.Exit.Set(); };
        rig.OnPoll = bar => bar.Sign = BarSign.Working;
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(2, rig.Bars.Count);
        Assert.True(rig.Bars[0].Killed);
        Assert.Equal(1 + 60, rig.Bars[0].Polls);      // two minutes
    }

    [Fact]
    public void AFrozenBarThatMovesFilesIsReplacedOnceTheyAreThere()
    {
        using var rig = new Rig { Moving = true };
        rig.OnStart = _ => { if (rig.Bars.Count == 1) rig.Beat.Set(); else rig.Exit.Set(); };
        rig.OnPoll = bar =>
        {
            if (rig.Bars.Count == 1 && bar.Polls == 200) { Assert.False(bar.Killed); rig.Moving = false; }
        };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(2, rig.Bars.Count);
        Assert.InRange(rig.Bars[0].Polls, 200, 210);
    }

    [Fact]
    public void FailuresWhileMemoryIsTightNeverTurnTheBarOff()
    {
        using var rig = new Rig { MemoryIsTight = true };
        rig.OnStart = bar => { if (rig.Bars.Count < 10) bar.Crash(); else rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(10, rig.Bars.Count);

        // They are not held against it later either.
        rig.Exit.Reset();
        rig.MemoryIsTight = false;
        int before = rig.Bars.Count;
        rig.OnStart = bar => bar.Crash();
        Assert.Equal(KeeperResult.GaveUp, rig.Run());
        Assert.Equal(3, rig.Bars.Count - before);
    }

    [Fact]
    public void ABarReplacedWhileItsMemoryCameFromTheDiskDoesNotCountAsBroken()
    {
        using var rig = new Rig();                    // enough memory again by the time anyone asks
        rig.OnStart = _ => { if (rig.Bars.Count < 5) rig.Beat.Set(); else rig.Exit.Set(); };
        rig.OnPoll = bar => bar.Sign = bar.Polls == 3 ? BarSign.Paging : BarSign.Nothing;
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(5, rig.Bars.Count);
    }

    /// <summary>Starting over and over would only take more memory, so it pauses. Being asked to leave ends the pause.</summary>
    [Fact]
    public void WhileMemoryIsTightItPausesAfterTheThirdFailure()
    {
        using var rig = new Rig { MemoryIsTight = true, TightWait = 60000 };
        rig.OnStart = bar =>
        {
            bar.Crash();
            if (rig.Bars.Count == 3) Task.Delay(300).ContinueWith(_ => rig.Exit.Set());
        };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(3, rig.Bars.Count);
    }

    /// <summary>Without a bar and with Windows' own taskbar hidden there would be nothing to click for that time.</summary>
    [Fact]
    public void WindowsOwnTaskbarIsBackDuringThePause()
    {
        using var rig = new Rig { MemoryIsTight = true };
        rig.OnStart = bar => { if (rig.Bars.Count < 5) bar.Crash(); else rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal([3], rig.PutBackAfter);
        Assert.EndsWith("Windows' own taskbar and desktop are back for 30 seconds, until the next try", rig.Notes[2]);
        Assert.DoesNotContain("30 seconds", rig.Notes[1]);
    }

    [Fact]
    public void EveryRestartIsWrittenDownWithItsReason()
    {
        using var rig = new Rig();
        rig.OnStart = bar =>
        {
            if (rig.Bars.Count == 1) { bar.ExitCode = -5; bar.Crash(); }
            else rig.Beat.Set();
            if (rig.Bars.Count == 4) rig.Exit.Set();
        };
        rig.OnPoll = bar =>
        {
            rig.MemoryIsTight = rig.Bars.Count > 1;
            bar.Sign = rig.Bars.Count == 3 ? BarSign.Working : BarSign.Nothing;
        };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Equal(
        [
            "the taskbar ended by itself with code -5, so it is started again",
            "the taskbar stood still for 10 seconds, so it is started again. Memory is tight, so it doesn't count as broken",
            "the taskbar was working but didn't answer for 120 seconds, so it is started again. Memory is tight, so it doesn't count as broken",
        ], rig.Notes);
    }

    [Fact]
    public void TurningTheBarOffIsWrittenDown()
    {
        using var rig = new Rig();
        rig.OnStart = _ => throw new System.ComponentModel.Win32Exception(5);
        Assert.Equal(KeeperResult.GaveUp, rig.Run());
        Assert.Equal(3, rig.Notes.Count);
        Assert.Equal("the taskbar couldn't be started (error 5), so it is started again", rig.Notes[0]);
        Assert.Equal("the taskbar couldn't be started (error 5). That is the third failure in five minutes, so it is turned off", rig.Notes[2]);
    }

    [Fact]
    public void ABeatingBarIsLeftAlone()
    {
        using var rig = new Rig();
        rig.OnPoll = bar => { if (bar.Polls < 40) rig.Beat.Set(); else rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Single(rig.Bars);
    }

    [Fact]
    public void AskedToExitItEndsTheBarAndDoesNotStartAnother()
    {
        using var rig = new Rig();
        rig.OnStart = bar => { bar.ExitsOnRequest = false; rig.Exit.Set(); bar.Crash(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.Single(rig.Bars);
    }

    [Fact]
    public void ABarThatIgnoresTheExitIsEnded()
    {
        using var rig = new Rig();
        rig.OnStart = bar => { bar.ExitsOnRequest = false; rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.True(rig.Bars[0].Killed);
    }

    [Fact]
    public void ABusyBarIsNotEndedUntilItsWorkIsDone()
    {
        using var rig = new Rig { BusyFor = 3 };
        rig.OnStart = bar => { bar.ExitsOnRequest = false; rig.Exit.Set(); };
        Assert.Equal(KeeperResult.AskedToExit, rig.Run());
        Assert.True(rig.Bars[0].Killed);
        Assert.Equal(-1, rig.BusyFor);   // asked again after each wait
    }

    [Fact]
    public void ANewExeEndsTheBarToo()
    {
        using var rig = new Rig { Replaced = true };
        Assert.Equal(KeeperResult.Replaced, rig.Run());
        Assert.True(rig.Exit.WaitOne(0));
        Assert.Single(rig.Bars);
    }

    [Fact]
    public void TheExeCountsAsNewOnceItStopsChanging()
    {
        string path = Path.Combine(Path.GetTempPath(), "keeper-image-" + Guid.NewGuid().ToString("N"));
        try
        {
            File.WriteAllText(path, "one");
            var image = new ImageWatch(path);
            Assert.False(image.Replaced());
            File.Delete(path);                    // an uninstall, or the moment between two moves
            Assert.False(image.Replaced());
            Assert.False(image.Replaced());
            File.WriteAllText(path, "half of");
            Assert.False(image.Replaced());
            File.WriteAllText(path, "the whole new one");
            Assert.False(image.Replaced());
            Assert.True(image.Replaced());
        }
        finally { File.Delete(path); }
    }

    private sealed class Rig : IDisposable
    {
        internal readonly ManualResetEvent Exit = new(false);
        internal readonly AutoResetEvent Beat = new(false);
        internal readonly List<FakeBar> Bars = [];
        internal Action<FakeBar> OnStart = _ => { };
        internal Action<FakeBar> OnPoll = _ => { };
        internal bool Replaced;
        internal int BusyFor, TightWait = 1;
        internal volatile bool Moving, MemoryIsTight;
        internal readonly List<string> Notes = [];
        internal readonly List<int> PutBackAfter = [];   // how many bars had been started by then
        private string? _failures;

        internal KeeperResult Run()
        {
            var keeper = new Keeper(
                () => { var bar = new FakeBar(); Bars.Add(bar); OnStart(bar); return bar; },
                Exit, Beat, new FailureLog(() => _failures, v => _failures = v, () => Noon),
                () => { var bar = Bars[Bars.Count - 1]; bar.Polls++; OnPoll(bar); return Replaced; },
                pollMilliseconds: 1, exitMilliseconds: 20, busy: () => BusyFor-- > 0,
                moving: () => Moving, memoryIsTight: () => MemoryIsTight, note: Notes.Add, tightMilliseconds: TightWait,
                putBackWindows: () => PutBackAfter.Add(Bars.Count));
            // A thread of its own: the shared pool can be busy with other tests for longer than the wait.
            var run = Task.Factory.StartNew(keeper.Run, System.Threading.CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.True(run.Wait(10000), "The keeper never finished.");
            return run.Result;
        }

        public void Dispose() { Exit.Dispose(); Beat.Dispose(); }
    }

    private sealed class FakeBar : IBar
    {
        private readonly ManualResetEvent _exited = new(false);
        internal bool Killed, ExitsOnRequest = true;
        internal int Polls;
        internal BarSign Sign;
        internal void Crash() => _exited.Set();
        public int? ExitCode { get; internal set; }
        public BarSign Look() => Sign;
        public WaitHandle Exited => _exited;
        public void Kill() { Killed = true; _exited.Set(); }
        public bool WaitForExit(int milliseconds) => ExitsOnRequest || _exited.WaitOne(milliseconds);
        public void Dispose() { }
    }
}

/// <summary>The uninstaller refuses while KillerShell is running. The keeper and the bar always are, so it
/// asks those two to leave instead.</summary>
public sealed class DesktopRemovalTests
{
    /// <summary>A keeper restarts the bar at any moment, so a removal meets processes this new.</summary>
    [Fact]
    public void AProcessThatHasOnlyJustStartedStillNamesItsExe()
    {
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        // Side by side, because a busy computer is slower to finish starting each one.
        System.Threading.Tasks.Parallel.For(0, 400, new System.Threading.Tasks.ParallelOptions { MaxDegreeOfParallelism = 16 }, _ =>
        {
            using var process = Process.Start(new ProcessStartInfo(ping, "-n 120 127.0.0.1")
                { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
            try { Assert.Equal(ping, UninstallRemoval.LoadedImage(process), ignoreCase: true); }
            finally { process.Kill(); process.WaitForExit(5000); }
        });
    }

    /// <summary>A program can close between being listed and being looked at. It's no longer in the way then.</summary>
    [Fact]
    public void AProgramThatClosesWhileItIsCheckedDoesNotStopTheRemoval()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-closing-" + Guid.NewGuid().ToString("N"));
        string ping = Path.Combine(Environment.SystemDirectory, "PING.EXE");
        var failures = new System.Collections.Concurrent.ConcurrentBag<string>();
        try
        {
            Parallel.For(0, 100, new ParallelOptions { MaxDegreeOfParallelism = 16 }, turn =>
            {
                string home = Path.Combine(root, turn.ToString());
                string image = Path.Combine(home, nameof(Environment.SpecialFolder.LocalApplicationData), "Programs", "KillerShell", "KillerShell.exe");
                Directory.CreateDirectory(Path.GetDirectoryName(image)!);
                File.WriteAllText(image, "installed");
                var closing = Process.Start(new ProcessStartInfo(ping, "-n 120 127.0.0.1")
                    { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
                _ = UninstallRemoval.LoadedImage(closing);   // up and running
                closing.Refresh();
                closing.Kill();
                // Some are gone by the time they're looked at, and the rest are still on their way out.
                if (turn % 4 == 0) closing.WaitForExit(5000);
                try
                {
                    UninstallRemoval.Begin(false, new UninstallRemoval.EnvironmentBoundary
                    {
                        Folder = folder => Path.Combine(home, folder.ToString()),
                        Cleanup = File.Delete,
                        Processes = () => [closing],
                        IsDesktopProcess = _ => false,
                    }).Commit();
                    if (File.Exists(image)) failures.Add("still installed");
                }
                catch (Exception error)
                {
                    failures.Add((turn % 4 == 0 ? "gone: " : "closing: ") + error.GetType().Name + " "
                        + (error as System.ComponentModel.Win32Exception)?.NativeErrorCode + " " + error.Message);
                }
            });
            Assert.True(failures.IsEmpty, failures.Count + " of 100: " + string.Join(" | ", new HashSet<string>(failures)));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    /// <summary>A program that can't be looked at and hasn't closed could be the installed one.</summary>
    [Fact]
    public void AProgramThatCannotBeCheckedStillStopsTheRemoval()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-unknown-" + Guid.NewGuid().ToString("N"));
        string image = Path.Combine(root, nameof(Environment.SpecialFolder.LocalApplicationData), "Programs", "KillerShell", "KillerShell.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        File.WriteAllText(image, "installed");
        try
        {
            // Windows never lets a program read the System process.
            Assert.Throws<UninstallRemoval.StillRunningException>(() => UninstallRemoval.Begin(false, new UninstallRemoval.EnvironmentBoundary
            {
                Folder = folder => Path.Combine(root, folder.ToString()),
                Cleanup = File.Delete,
                Processes = () => [Process.GetProcessById(4)],
                IsDesktopProcess = _ => false,
            }));
            Assert.True(File.Exists(image));
        }
        finally { Directory.Delete(root, recursive: true); }
    }

    [Fact]
    public void TheKeeperIsAskedToLeaveAndAnOpenWindowStillRefuses()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-keeper-" + Guid.NewGuid().ToString("N"));
        string image = Path.Combine(root, nameof(Environment.SpecialFolder.LocalApplicationData), "Programs", "KillerShell", "KillerShell.exe");
        Directory.CreateDirectory(Path.GetDirectoryName(image)!);
        // Any program that stays open without a window, run from the install folder.
        File.Copy(Path.Combine(Environment.SystemDirectory, "PING.EXE"), image);
        Process Start() => Process.Start(new ProcessStartInfo(image, "-n 120 127.0.0.1")
            { UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true })!;
        Process keeper = Start(), window = Start();
        try
        {
            int stops = 0, starts = 0, removed = 0;
            var environment = new UninstallRemoval.EnvironmentBoundary
            {
                Folder = folder => Path.Combine(root, folder.ToString()),
                Cleanup = File.Delete,
                Processes = () => [Process.GetProcessById(keeper.Id), .. window.HasExited ? Array.Empty<Process>() : [Process.GetProcessById(window.Id)]],
                IsDesktopProcess = process => process.Id == keeper.Id,
                StopDesktop = path =>
                {
                    Assert.Equal(image, path);
                    stops++;
                    keeper.Kill();
                    return keeper.WaitForExit(5000);
                },
                StartDesktop = path => { Assert.Equal(image, path); starts++; },
                WhenRemoved = () => removed++,   // the Windows package goes with the app, so an app that stays keeps it
            };

            // A window is open, so nothing happens and the bar stays up.
            var busy = Assert.Throws<UninstallRemoval.StillRunningException>(() => UninstallRemoval.Begin(false, environment));
            Assert.Equal(KillerFamily.Deployment.InstallerExitCodes.Busy, busy.NativeErrorCode);
            Assert.Equal((0, 0), (stops, removed));
            Assert.Equal("Str_Dlg_UninstallStillRunning", UninstallRemoval.FailureMessage(busy, key => key));
            Assert.False(keeper.HasExited);

            window.Kill();
            Assert.True(window.WaitForExit(5000));
            // Backed out: the files come back, and so does the bar.
            UninstallRemoval.Begin(false, environment).Dispose();
            Assert.Equal((1, 1, 0), (stops, starts, removed));
            Assert.True(File.Exists(image));

            keeper.Dispose();
            keeper = Start();
            UninstallRemoval.Begin(false, environment).Commit();
            Assert.Equal((2, 1, 1), (stops, starts, removed));
            Assert.False(File.Exists(image));
        }
        finally
        {
            foreach (var process in new[] { keeper, window })
                using (process)
                    if (!process.HasExited) { process.Kill(); process.WaitForExit(5000); }
            Directory.Delete(root, recursive: true);
        }
    }
}
