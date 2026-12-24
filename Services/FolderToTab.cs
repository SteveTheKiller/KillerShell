#nullable enable
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>
    /// A folder opened from Explorer ("Open folders in KillerShell", FolderOpenerSetting.cs) goes to the KillerShell
    /// window in front as a new tab, the same way a tab dragged onto that window arrives (TabHandoff.cs). Only when no
    /// window takes it, because none is open, it is hung, or it is elevated where this launch is not, does the folder
    /// get a window of its own as before.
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

        /// <summary>True when an open KillerShell window took the folder, and this launch should end.</summary>
        internal static bool TryHandOver(string folder) => TryHandOverTab(Handoff(folder));

        /// <summary>The same for any tab, named by its arguments. Waits for the windows' answers.</summary>
        internal static bool TryHandOverTab(string args)
        {
            try
            {
                using var me = Process.GetCurrentProcess();
                // From the front of the screen back, so the window last used gets it. The taskbar and the desktop are
                // KillerShell too, and turn it down.
                foreach (var (window, pid) in WindowsInFront(me.ProcessName, me.Id))
                {
                    AllowSetForegroundWindow((uint)pid);
                    if (Shell.MainWindow.SendHandoffArgs(args, window)) return true;
                }
            }
            catch (Exception error) when (error is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            return false;
        }

        private static List<(IntPtr Window, int Pid)> WindowsInFront(string processName, int ownPid)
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
                    try { using var process = Process.GetProcessById(pid); ours = string.Equals(process.ProcessName, processName, StringComparison.OrdinalIgnoreCase); }
                    catch (ArgumentException) { ours = false; }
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
