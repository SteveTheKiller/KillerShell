using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The ways KillerShell.exe starts without being a KillerShell window: the keeper (--desktop), the
    /// taskbar (--taskbar, started only by the keeper), the request to stop both (--desktop-exit) and the
    /// way to get the Windows taskbar back by hand (--restore-taskbar).
    /// </summary>
    internal static class DesktopStart
    {
        /// <summary>Takes over the startup when the arguments name one of them. Called before themes,
        /// artwork and the ordinary startup jobs, none of which these processes need.</summary>
        internal static bool TryRun(Application app, string[] args)
        {
            if (args.Length == 0) return false;
            switch (args[0])
            {
                case DesktopSession.ExitArgument:
                    app.Shutdown(DesktopSession.Stop() ? 0 : 1);
                    return true;
                case DesktopSession.RestoreArgument:
                    app.Shutdown(WindowsTaskbar.PutBackByHand() ? 0 : 1);
                    return true;
                case DesktopSession.KeeperArgument:
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    RunKeeper(app, takeOver: args.Length > 1 && args[1] == DesktopSession.TakeOverArgument);
                    return true;
                case DesktopSession.BarArgument:
                    app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
                    if (args.Length < 2 || !int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int keeper)
                        || !BarProcess.TryRun(app, keeper))
                        app.Shutdown(1);
                    return true;
                default:
                    return false;
            }
        }

        private static string ImagePath()
        {
            using var current = Process.GetCurrentProcess();
            return current.MainModule!.FileName;
        }

        /// <summary>The keeper waits on its own thread. The main one stays free to answer Windows at
        /// sign-out, which would otherwise hold the sign-out up for a program that isn't responding.</summary>
        private static void RunKeeper(Application app, bool takeOver)
        {
            if (DesktopSession.IsAdministratorHalf()) { app.Shutdown(1); return; }
            LeaveAtSignOut(app, Leave);
            new Thread(() =>
            {
                Keep(takeOver);
                app.Dispatcher.BeginInvoke(new Action(() => app.Shutdown(0)));
            }) { IsBackground = true, Name = "Desktop keeper" }.Start();
        }

        private static void Keep(bool takeOver)
        {
            // Before the wait, so a request to stop finds this one too.
            using var member = DesktopSession.Join();
            using var only = DesktopSession.KeeperLock();
            if (!Acquire(only, takeOver ? 15000 : 0)) return;
            string image = ImagePath();
            KeeperResult result;
            using (var exit = DesktopSession.ExitSignal())
            using (var beat = DesktopSession.Beat())
            {
                // Still set when the bar that asked for this keeper, or the one before it, has not
                // quite gone. Starting the keeper is what says the bar is wanted.
                exit.Reset();
                using var busy = DesktopSession.Busy();
                using var moving = DesktopSession.Moving();
                using var drawn = DesktopSession.Drawn();
                bool oneBefore = false;
                BarProcess Start()
                {
                    moving.Reset();   // left set by a bar that crashed in the middle of a copy
                    // A graphics driver that hangs keeps a bar from drawing at all (Services/FirstDrawing.cs).
                    bool without = Services.FirstDrawing.BarGoesWithout(oneBefore, drawn.WaitOne(0), PcMemory.IsTight());
                    if (without) BarLog.Note("the last taskbar never drew anything, so this one draws without the graphics card");
                    drawn.Reset();
                    oneBefore = true;
                    return new BarProcess(image, without);
                }
                result = new Keeper(Start, exit, beat, DesktopSession.Failures(),
                    new ImageWatch(image).Replaced, busy: () => busy.WaitOne(0), moving: () => moving.WaitOne(0),
                    memoryIsTight: PcMemory.IsTight, note: BarLog.Note,
                    putBackWindows: () => WindowsTaskbar.PutBack()).Run();
            }
            // The bar is gone by now, so nothing hides the Windows taskbar again after this.
            if (result == KeeperResult.GaveUp) DesktopSession.GiveUp(image);
            else if (result == KeeperResult.AskedToExit || !DesktopSession.Start(image, takeOver: true)) WindowsTaskbar.PutBack();
            only.ReleaseMutex();
        }

        /// <summary>Windows closes the two in any order at sign-out. Whichever hears first tells the
        /// other, so neither starts the other again while Windows is shutting down.</summary>
        internal static void LeaveAtSignOut(Application app, Action leave)
            => SignOut.Watch(app, leave);

        internal static void Leave()
        {
            using var exit = DesktopSession.ExitSignal();
            exit.Set();
            WindowsTaskbar.PutBack();   // now, because Windows may end this process as soon as it has been told
        }

        internal static bool Acquire(Mutex mutex, int milliseconds)
        {
            try { return mutex.WaitOne(milliseconds); }
            catch (AbandonedMutexException) { return true; }   // its owner crashed; it is ours now
        }
    }

    /// <summary>The bar's process, from both sides: what the keeper holds, and what the bar runs.</summary>
    internal sealed class BarProcess : IBar
    {
        // The running bar's own handles, kept until its process ends and Windows closes them.
        private static readonly List<IDisposable> Held = [];

        private readonly Process _process;
        private readonly ProcessLook _look;

        internal BarProcess(string image, bool withoutGraphicsCard)
        {
            using var current = Process.GetCurrentProcess();
            var start = new ProcessStartInfo(image,
                DesktopSession.BarArgument + " " + current.Id.ToString(CultureInfo.InvariantCulture)) { UseShellExecute = false };
            if (withoutGraphicsCard) start.EnvironmentVariables[KillerFamily.Shell.DrawingGuard.Variable] = "1";   // the last bar has ended already
            _process = Process.Start(start)
                ?? throw new InvalidOperationException("The taskbar did not start.");
            Exited = new ProcessHandle(_process);
            _look = new ProcessLook(_process);
        }

        public WaitHandle Exited { get; }
        public int? ExitCode
        {
            get
            {
                try { return _process.HasExited ? _process.ExitCode : null; }
                catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
            }
        }
        public BarSign Look() => _look.Take();
        public bool WaitForExit(int milliseconds) => _process.WaitForExit(milliseconds);
        public void Kill()
        {
            try { _process.Kill(); _process.WaitForExit(5000); }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { /* already gone */ }
        }
        public void Dispose() { _look.Dispose(); Exited.Dispose(); _process.Dispose(); }

        /// <summary>Runs this process as the bar. False when the keeper that started it is already gone
        /// or another bar will not leave.</summary>
        internal static bool TryRun(Application app, int keeperId)
        {
            if (DesktopSession.IsAdministratorHalf()) return false;
            Process keeper;
            try { keeper = Process.GetProcessById(keeperId); _ = keeper.Handle; }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
            if (!DesktopSession.IsMember(keeper)) return false;

            Held.Add(DesktopSession.Join());
            var only = DesktopSession.BarLock();
            Held.Add(only);
            if (!DesktopStart.Acquire(only, 10000)) return false;
            var exit = DesktopSession.ExitSignal();
            Held.Add(exit);
            var beat = DesktopSession.Beat();
            Held.Add(beat);

            DesktopStart.LeaveAtSignOut(app, DesktopStart.Leave);
            var pulse = new DispatcherTimer(TimeSpan.FromMilliseconds(Keeper.PollMilliseconds / 2), DispatcherPriority.Normal,
                (_, _) => beat.Set(), app.Dispatcher);
            pulse.Start();
            beat.Set();

            string image;
            using (var current = Process.GetCurrentProcess()) image = current.MainModule!.FileName;
            new Thread(() =>
            {
                using var gone = new ProcessHandle(keeper);
                if (WaitHandle.WaitAny(new WaitHandle[] { exit, gone }) == 1 && !exit.WaitOne(0))
                {
                    // The keeper crashed. Its replacement starts a bar of its own, so this one leaves.
                    bool carryOn = PcMemory.IsTight() || DesktopSession.Failures().Record();   // too little memory isn't its fault
                    BarLog.Note("the program that watches the taskbar ended by itself, so " + (carryOn ? "both are started again" : "the taskbar is turned off"));
                    if (carryOn)
                    {
                        if (!DesktopSession.Start(image, takeOver: true)) WindowsTaskbar.PutBack();
                    }
                    else DesktopSession.GiveUp(image);
                }
                using (var busy = DesktopSession.Busy())
                    while (busy.WaitOne(0)) Thread.Sleep(200);
                app.Dispatcher.BeginInvoke(new Action(() => app.Shutdown(0)));
                Thread.Sleep(5000);
                using var self = Process.GetCurrentProcess();   // frozen, and nobody is left to end it
                self.Kill();
            }) { IsBackground = true, Name = "Desktop bar watch" }.Start();
            using (var busy = DesktopSession.Busy()) busy.Reset();   // left set by a bar that crashed mid-copy
            var moving = DesktopSession.Moving();
            Held.Add(moving);
            Services.FileJob.Moving = now => { if (now) moving.Set(); else moving.Reset(); };
            Bars.Start(app);
            BarIcon.Start(image);
            return true;
        }

        private sealed class ProcessHandle : WaitHandle
        {
            private readonly Process _owner;
            internal ProcessHandle(Process process)
            {
                _owner = process;
                SafeWaitHandle = new SafeWaitHandle(process.Handle, ownsHandle: false);
            }
        }
    }
}
