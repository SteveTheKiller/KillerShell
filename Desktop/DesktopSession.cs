using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Threading;
using KillerFamily.Deployment;
using Microsoft.Win32;

namespace KillerShell.Desktop
{
    /// <summary>
    /// How the keeper, the taskbar and the rest of KillerShell find and stop each other. They share
    /// named objects that Windows drops when the last process holding them is gone, so nothing is
    /// left behind by a crash. The names carry the user, because an administrator's program can run
    /// in someone else's session.
    /// </summary>
    internal static class DesktopSession
    {
        internal const string KeeperArgument = "--desktop";
        internal const string BarArgument = "--taskbar";
        internal const string ExitArgument = "--desktop-exit";
        internal const string StoppedArgument = "--taskbar-stopped";
        internal const string RestoreArgument = "--restore-taskbar";

        /// <summary>Second argument of a keeper started by the one it replaces, or by a bar that lost
        /// its keeper: wait for the old one to be gone instead of exiting because there is one.</summary>
        internal const string TakeOverArgument = "--take-over";

        /// <summary>The Run value that starts the keeper. While it exists, the taskbar is on.</summary>
        internal const string RunEntry = "KillerShell Taskbar";

        private static readonly string Prefix = @"Local\KillerShell.Desktop." + UserSid() + ".";

        internal static Mutex KeeperLock() => new(false, Prefix + "Keeper");
        internal static Mutex BarLock() => new(false, Prefix + "Bar");
        internal static Mutex WindowsTaskbarLock() => new(false, Prefix + "WindowsTaskbar");
        internal static Mutex WindowsDesktopLock() => new(false, Prefix + "WindowsDesktop");
        internal static EventWaitHandle ExitSignal() => new(false, EventResetMode.ManualReset, Prefix + "Exit");
        /// <summary>Set while the desktop is copying, moving or deleting, which quitting would cut off.</summary>
        internal static EventWaitHandle Busy() => new(false, EventResetMode.ManualReset, Prefix + "Busy");
        internal static EventWaitHandle Beat() => new(false, EventResetMode.AutoReset, Prefix + "Beat");

        /// <summary>Set only while files move (Services/FileJob.cs), and not while a question about them is open.</summary>
        internal static EventWaitHandle Moving() => new(false, EventResetMode.ManualReset, Prefix + "Moving");

        /// <summary>Set once the taskbar has drawn something, so the keeper knows whether one that failed got that far.</summary>
        internal static EventWaitHandle Drawn() => new(false, EventResetMode.ManualReset, Prefix + "Drawn");

        /// <summary>Has the taskbar let go of the clipboard history. Only the taskbar makes it: made by an administrator's
        /// window first, it would keep the taskbar out.</summary>
        internal static EventWaitHandle ClipboardDrop() => new(false, EventResetMode.AutoReset, Prefix + "ClipboardDrop");

        /// <summary>True while a taskbar runs that takes care of the clipboard history.</summary>
        internal static bool KeepsClipboard() => With("ClipboardDrop", _ => true);

        /// <summary>Tells the taskbar to forget all of the clipboard history, pins included. False when none runs.</summary>
        internal static bool DropClipboard() => With("ClipboardDrop", drop => drop.Set());

        /// <summary>Kept by a KillerShell window in demo mode for as long as it runs (DemoBar.cs).</summary>
        internal static EventWaitHandle Demo() => new(false, EventResetMode.ManualReset, Prefix + "Demo");
        internal static bool IsDemo() => IsThere(Prefix + "Demo");

        /// <summary>Whether another process has made one by this name. An ordinary program is kept out of what an administrator's
        /// window made, and that says that it is there too.</summary>
        internal static bool IsThere(string name)
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(name, out var made)) return false;
                made.Dispose();
                return true;
            }
            catch (UnauthorizedAccessException) { return true; }
        }

        /// <summary>Uses what another process made. False when it isn't there.</summary>
        private static bool With(string name, Func<EventWaitHandle, bool> use)
        {
            try
            {
                if (!EventWaitHandle.TryOpenExisting(Prefix + name, out var made)) return false;
                using (made) return use(made);
            }
            catch (UnauthorizedAccessException) { return false; }
        }

        /// <summary>Marks this process as a keeper or bar for as long as the handle is open.</summary>
        internal static EventWaitHandle Join()
        {
            using var current = Process.GetCurrentProcess();
            return new(false, EventResetMode.ManualReset, MemberName(current.Id));
        }

        internal static bool IsMember(Process process)
        {
            if (!EventWaitHandle.TryOpenExisting(MemberName(process.Id), out var member)) return false;
            member.Dispose();
            return true;
        }

        /// <summary>True when this user's keeper or bar runs from this exe.</summary>
        internal static bool IsRunningFrom(string image) => Any(image);

        /// <summary>True when this user's keeper or bar runs, whichever copy it is from.</summary>
        internal static bool IsRunning() => Any(null);

        /// <summary>Waits until this user's keeper or bar ends, whichever is first. Returns at once when neither runs.</summary>
        internal static void WaitForOneToEnd()
        {
            var members = Members(null);
            try { if (members.Count > 0) members[0].WaitForExit(); }
            finally { foreach (var process in members) process.Dispose(); }
        }

        private static bool Any(string? image)
        {
            var members = Members(image);
            foreach (var process in members) process.Dispose();
            return members.Count > 0;
        }

        /// <summary>Asks this user's keeper and bar to exit and waits until both have. With an image,
        /// only when they run from it. True when none are left, including when there were none.</summary>
        internal static bool Stop(string? image = null, int timeoutMilliseconds = 15000)
        {
            var elapsed = Stopwatch.StartNew();
            using var exit = ExitSignal();
            while (true)
            {
                // Looked up and asked again each time round: a keeper that is just starting clears the
                // request, and one that is being replaced has a successor with a process of its own.
                var members = Members(image);
                try
                {
                    if (members.Count == 0)
                    {
                        WindowsTaskbar.PutBackIfNobodyElseWill();   // they may have been gone already, without doing it
                        return true;
                    }
                    if (elapsed.ElapsedMilliseconds >= timeoutMilliseconds) return false;
                    exit.Set();
                    members[0].WaitForExit(250);
                }
                finally { foreach (var process in members) process.Dispose(); }
            }
        }

        /// <summary>Points the Run value at another exe, when there is one. For a removal that leaves
        /// the other installed copy in place.</summary>
        internal static void MoveRunEntry(string image)
        {
            try
            {
                using var key = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath, writable: true);
                if (key?.GetValue(RunEntry) is string current && current.Length > 0)
                    key.SetValue(RunEntry, StartupRegistration.Command(image, KeeperArgument), RegistryValueKind.String);
            }
            catch (Exception error) when (error is System.IO.IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }

        /// <summary>Starts a keeper from this exe. An administrator process can't: everything opened
        /// from the bar would run as administrator.</summary>
        internal static bool Start(string image, bool takeOver = false)
        {
            if (IsAdministratorHalf()) return false;
            try
            {
                using var keeper = Process.Start(new ProcessStartInfo(image, takeOver ? KeeperArgument + " " + TakeOverArgument : KeeperArgument)
                    { UseShellExecute = false });
                return keeper != null;
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { return false; }
        }

        /// <summary>The failure list both processes add to.</summary>
        internal static FailureLog Failures()
            => new(() => App.GetSetting(FailuresSetting), value => App.SetSetting(FailuresSetting, value), () => DateTime.UtcNow);

        internal const string FailuresSetting = "DesktopFailures";

        /// <summary>Too many failures: the taskbar goes off and one KillerShell window says so.</summary>
        internal static void GiveUp(string image)
        {
            StartupRegistration.Set(RunEntry, false);
            WindowsTaskbar.PutBack();
            try { using var notice = Process.Start(new ProcessStartInfo(image, StoppedArgument) { UseShellExecute = false }); }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
        }

        /// <summary>True for a program run as administrator by an account that also has an ordinary
        /// side. With UAC off, or on the built-in Administrator account, there is no other side and
        /// everything the user starts is an administrator's already.</summary>
        internal static bool IsAdministratorHalf()
        {
            const int TokenElevationType = 18, Full = 2;
            using var identity = WindowsIdentity.GetCurrent();
            return GetTokenInformation(identity.Token, TokenElevationType, out int type, sizeof(int), out _) && type == Full;
        }

        private static List<Process> Members(string? image)
        {
            var members = new List<Process>();
            foreach (var process in Process.GetProcesses())
            {
                bool keep = false;
                try
                {
                    keep = IsMember(process) && (image == null
                        || string.Equals(Services.UninstallRemoval.LoadedImage(process), image, StringComparison.OrdinalIgnoreCase));
                    if (keep) _ = process.Handle;   // held, so the wait is on this process and not a later one with its number
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException or UnauthorizedAccessException) { keep = false; }
                if (keep) members.Add(process); else process.Dispose();
            }
            return members;
        }

        private static string MemberName(int pid) => Prefix + "Process." + pid.ToString(CultureInfo.InvariantCulture);

        private static string UserSid()
        {
            using var identity = WindowsIdentity.GetCurrent();
            return identity.User!.Value;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("advapi32.dll", SetLastError = true)]
        private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int length, out int returned);
    }
}
