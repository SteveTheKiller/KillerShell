#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>
    /// A folder or file opened from Windows ("Open folders in KillerShell", FolderOpenerSetting.cs, and the file types and
    /// verbs of Associations.cs) goes to the KillerShell window in front as a new tab, the same way a tab dragged onto that
    /// window arrives (TabHandoff.cs). Only when no window takes it, because none is open, it is hung, or it is elevated
    /// where this launch is not, does it get a window of its own.
    /// </summary>
    internal static class FolderToTab
    {
        /// <summary>The folder of Explorer's verb launch: a new window and one folder, nothing else. Null otherwise.</summary>
        internal static string? FolderOf(string[] args)
        {
            string? folder = null;
            bool newWindow = false;
            foreach (string arg in args)
            {
                if (string.Equals(arg, "--new-window", StringComparison.OrdinalIgnoreCase)) newWindow = true;
                else if (arg.StartsWith("--", StringComparison.Ordinal) || folder != null) return null;
                else folder = arg;
            }
            if (!newWindow || folder == null) return null;
            try
            {
                string full = Path.GetFullPath(folder);   // drops the verb's trailing \.
                return Directory.Exists(full) ? full : null;
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException or System.Security.SecurityException) { return null; }
        }

        internal static string Handoff(string folder) => "--cwd " + Shell.MainWindow.QuoteToken(folder);

        /// <summary>True when an open KillerShell window took all this launch was asked to open, so the launch should end.</summary>
        internal static bool TryHandOver(string[] args)
            => TryHandOver(args, Shell.MainWindow.IsElevated, (tab, patient) => TryHandOverTab(tab, sameExe: false, patient), TrayWake.TryWakeHiddenInstance);

        /// <param name="send">Offers a tab to the open windows, and waits for a busy one when asked to.</param>
        /// <param name="wake">Brings back a window that is hidden in the notification area.</param>
        internal static bool TryHandOver(string[] args, bool elevated, Func<string, bool, bool> send, Func<bool> wake)
        {
            if (FolderOf(args) is { } folder) return send(Handoff(folder), false);
            // Anything else starts the window that restores the session, so a second one would come up with every tab of the
            // first. An administrator launch keeps its own window: the open one doesn't have its rights.
            var tabs = elevated ? [] : TabsOf(args);
            if (tabs.Count == 0) return false;
            if (!send(tabs[0], false) && !(wake() && send(tabs[0], false))) return false;
            for (int i = 1; i < tabs.Count; i++) send(tabs[i], true);   // it may still be opening the one before
            return true;
        }

        /// <summary>The tabs of the other launches Windows makes (Associations.cs): bare files and folders, or the terminal
        /// verb. Empty for anything else, and when something named isn't there.</summary>
        private static List<string> TabsOf(string[] args)
        {
            var tabs = new List<string>();
            try
            {
                if (args is ["--shell", var shell, "--cwd", var place] && Directory.Exists(place))
                    return ["--shell " + Shell.MainWindow.QuoteToken(shell) + " " + Handoff(Path.GetFullPath(place))];
                foreach (string arg in args)
                {
                    if (arg.Length == 0 || arg[0] is '-' or '/') return [];
                    string full = Path.GetFullPath(arg);
                    if (File.Exists(full)) tabs.Add("--edit " + Shell.MainWindow.QuoteToken(full));
                    else if (Directory.Exists(full)) tabs.Add(Handoff(full));
                    else return [];
                }
            }
            catch (Exception error) when (error is ArgumentException or NotSupportedException or IOException or System.Security.SecurityException) { return []; }
            return tabs;
        }

        /// <summary>What asks an open window only to come to the front.</summary>
        internal const string ShowArgument = "--show";

        /// <summary>Brings the window used last to the front. Only one of this same exe: a newer KillerShell that was just
        /// downloaded has to start, to offer its installation.</summary>
        internal static bool TryShowOpenWindow() => TryHandOverTab(ShowArgument, sameExe: true);

        /// <summary>The same for any tab, named by its arguments. Waits for the windows' answers.</summary>
        internal static bool TryHandOverTab(string args) => TryHandOverTab(args, sameExe: false);

        private static bool TryHandOverTab(string args, bool sameExe, bool patient = false)
        {
            try
            {
                using var me = Process.GetCurrentProcess();
                // From the front of the screen back, so the window last used gets it. The taskbar and the desktop are
                // KillerShell too, and turn it down.
                foreach (var (window, pid) in WindowsInFront(me.ProcessName, me.Id, sameExe ? me.MainModule!.FileName : null))
                {
                    AllowSetForegroundWindow((uint)pid);
                    if (Shell.MainWindow.SendHandoffArgs(args, window, patient)) return true;
                }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return false;
        }

        private static List<(IntPtr Window, int Pid)> WindowsInFront(string processName, int ownPid, string? exe)
        {
            var found = new List<(IntPtr, int)>();
            var names = new Dictionary<int, bool>();
            EnumWindows((window, _) =>
            {
                if (!IsWindowVisible(window)) return true;   // a minimized one comes back up with the tab
                GetWindowThreadProcessId(window, out uint owner);
                int pid = (int)owner;
                if (pid == 0 || pid == ownPid) return true;
                if (!names.TryGetValue(pid, out bool ours))
                {
                    try
                    {
                        using var process = Process.GetProcessById(pid);
                        ours = string.Equals(process.ProcessName, processName, StringComparison.OrdinalIgnoreCase)
                            && (exe == null || string.Equals(process.MainModule!.FileName, exe, StringComparison.OrdinalIgnoreCase));
                    }
                    // It has ended, or it is elevated and wouldn't answer anyway.
                    catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { ours = false; }
                    names[pid] = ours;
                }
                if (ours) found.Add((window, pid));
                return true;
            }, IntPtr.Zero);
            return found;
        }

        private delegate bool EnumWindowsProc(IntPtr window, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(uint process);
    }
}
