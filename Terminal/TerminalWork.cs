using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Terminal
{
    /// <summary>
    /// What runs in a terminal besides its idle shell, for a question before something ends it. Windows knows the programs a shell
    /// started. What the shell does by itself, such as a script, shows only in whether it is back at its prompt.
    /// </summary>
    internal static class TerminalWork
    {
        // cmd's own prompt, a folder and a >. With a prompt of the user's making it never counts as idle.
        private static readonly Regex CmdPrompt = new(@"^([A-Za-z]:\\|\\\\)[^>]*>", RegexOptions.CultureInvariant);

        // These only stand between the terminal and what the user started.
        private static readonly string[] Shells = ["cmd", "powershell", "pwsh"];

        /// <param name="shell">The program the terminal was started with.</param>
        /// <param name="atPrompt">The shell reported its prompt, and nothing was entered since.</param>
        /// <param name="cursorLine">The line the cursor is on.</param>
        /// <param name="programs">What <see cref="Programs"/> found.</param>
        /// <returns>Its name, or an empty text when something seems to run and can't be named. Null when nothing does.</returns>
        internal static string? Running(TerminalShellKind kind, string shell, bool atPrompt, string cursorLine, IReadOnlyList<string> programs)
        {
            if (kind == TerminalShellKind.Custom) return Path.GetFileNameWithoutExtension(shell);   // nobody knows when that one is idle
            if (kind == TerminalShellKind.Wsl) return atPrompt ? null : string.Empty;               // Windows doesn't see Linux programs
            if (programs.Count > 0) return string.Join(", ", programs.Distinct(StringComparer.OrdinalIgnoreCase));
            return (kind == TerminalShellKind.Cmd ? CmdPrompt.IsMatch(cursorLine) : atPrompt) ? null : string.Empty;
        }

        /// <summary>The console programs this shell started and that still run. One with windows of its own goes on without the shell.</summary>
        internal static IReadOnlyList<string> Programs(int shell)
        {
            var all = new List<Entry>();
            using (var list = CreateToolhelp32Snapshot(2 /* processes */, 0))
            {
                if (list.IsInvalid) throw new Win32Exception(Marshal.GetLastWin32Error());
                var entry = new Entry { Size = Marshal.SizeOf<Entry>() };
                for (bool more = Process32FirstW(list, ref entry); more; more = Process32NextW(list, ref entry)) all.Add(entry);
            }
            var found = new List<string>();
            Under(shell, 0);
            return found;

            bool Under(int parent, int depth)
            {
                bool any = false;
                long started = Look(parent).Started;
                foreach (var child in all)
                {
                    if (child.Parent != parent || child.Id == parent || depth > 16) continue;
                    string name = Path.GetFileNameWithoutExtension(child.File);
                    if (name.Equals("conhost", StringComparison.OrdinalIgnoreCase) || name.Equals("OpenConsole", StringComparison.OrdinalIgnoreCase)) continue;
                    var (path, since) = Look(child.Id);
                    if (since != 0 && since < started) continue;   // its real parent had the same number before
                    if (path.Length > 0 && OpensWindows(path)) continue;
                    any = true;
                    if (!Shells.Contains(name, StringComparer.OrdinalIgnoreCase) || !Under(child.Id, depth + 1)) found.Add(name);
                }
                return any;
            }
        }

        /// <summary>A program's file and when it started. Empty and 0 when Windows won't say, as for one that runs as administrator.</summary>
        private static (string Path, long Started) Look(int id)
        {
            using var process = OpenProcess(0x1000 /* limited information */, false, id);
            if (process.IsInvalid) return (string.Empty, 0);
            var path = new StringBuilder(1024);
            int length = path.Capacity;
            return (QueryFullProcessImageNameW(process, 0, path, ref length) ? path.ToString() : string.Empty,
                GetProcessTimes(process, out long started, out _, out _, out _) ? started : 0);
        }

        /// <summary>True for a program that Windows starts without a console. False also when its file can't be read.</summary>
        internal static bool OpensWindows(string path)
        {
            try
            {
                using var file = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                using var read = new BinaryReader(file);
                file.Position = 0x3C;
                file.Position = read.ReadUInt32() + 92;   // IMAGE_OPTIONAL_HEADER.Subsystem, in the same place for 32 and 64 bit
                return read.ReadUInt16() == 2;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Entry
        {
            public int Size, Usage, Id;
            public IntPtr Heap;
            public int Module, Threads, Parent, Priority, Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string File;
        }

        private sealed class Snapshot() : SafeHandleZeroOrMinusOneIsInvalid(true)
        {
            protected override bool ReleaseHandle() => CloseHandle(handle);
        }

        [DllImport("kernel32.dll", SetLastError = true)] private static extern Snapshot CreateToolhelp32Snapshot(uint what, int process);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32FirstW(Snapshot list, ref Entry entry);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)] private static extern bool Process32NextW(Snapshot list, ref Entry entry);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern SafeProcessHandle OpenProcess(uint access, bool inherit, int id);
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GetProcessTimes(SafeProcessHandle process, out long created, out long exited, out long kernel, out long user);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool QueryFullProcessImageNameW(SafeProcessHandle process, int flags, StringBuilder path, ref int length);
    }
}
