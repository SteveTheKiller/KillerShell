using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <param name="Error">Windows' error number, 0 when the computer answered.</param>
    internal sealed record SharedFolders(int Error, IReadOnlyList<string> Names);

    /// <summary>The computers on the network, what they share, and the drive letters given to shares.</summary>
    internal interface INetwork
    {
        /// <summary>The computers as they answer, which can take half a minute. Needs an STA thread.</summary>
        IEnumerable<string> Computers();

        SharedFolders Shares(string computer);

        /// <summary>The error number Windows gives for opening this folder, 0 when it opens.</summary>
        int Check(string folder);

        /// <summary>Signs in to a share, with a drive letter when one is given. Windows itself asks for the account and password.</summary>
        int Connect(IntPtr window, string? letter, string share, bool keep, bool otherAccount);

        int Disconnect(string letter, bool force);

        /// <summary>The share behind a drive letter, or null for any other drive.</summary>
        string? Mapped(string letter);
    }

    internal sealed class WindowsNetwork : INetwork
    {
        internal const int Canceled = 1223, InUse = 2401, OpenFiles = 2404;

        // ── Deciding ────────────────────────────────────────────────────────────────────────────

        /// <summary>The computer, as \\name, when the path is only that. Null for anything else.</summary>
        internal static string? ComputerOf(string? path)
        {
            string name = (path ?? string.Empty).Replace('/', '\\').TrimEnd('\\');
            if (name.Length < 3 || !name.StartsWith(@"\\", StringComparison.Ordinal) || name.IndexOf('\\', 2) >= 0) return null;
            return name is @"\\?" or @"\\." || IsLinux(name) ? null : name;
        }

        /// <summary>The share a folder is on, as \\computer\share.</summary>
        internal static string? ShareOf(string path)
        {
            if (!path.StartsWith(@"\\", StringComparison.Ordinal)) return null;
            string[] parts = path.Substring(2).Split(['\\'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 2) return null;
            string computer = @"\\" + parts[0];
            return ComputerOf(computer) == null ? null : computer + "\\" + parts[1];
        }

        // The Linux folders look like a computer's, but there is nothing to list or sign in to.
        private static bool IsLinux(string computer)
            => computer.Equals(@"\\wsl$", StringComparison.OrdinalIgnoreCase) || computer.Equals(@"\\wsl.localhost", StringComparison.OrdinalIgnoreCase);

        /// <summary>A shared folder, and not a printer or one of the shares Windows keeps for administrators.</summary>
        internal static bool IsForPeople(string name, uint type)
            => (type & 0x80000000) == 0 && (type & 0x0FFFFFFF) == 0 && !name.EndsWith("$", StringComparison.Ordinal);

        /// <summary>The letters a share can take, highest first, as Windows offers them. Remembered mappings keep theirs.</summary>
        internal static IReadOnlyList<string> FreeLetters(IEnumerable<string> drives, IEnumerable<string> remembered)
        {
            var taken = new HashSet<char>(drives.Concat(remembered).Where(name => name.Length > 0).Select(name => char.ToUpperInvariant(name[0])));
            return [.. Enumerable.Range('D', 23).Reverse().Select(code => (char)code).Where(letter => !taken.Contains(letter)).Select(letter => letter + ":")];
        }

        internal static IReadOnlyList<string> FreeLetters()
        {
            using var remembered = Registry.CurrentUser.OpenSubKey("Network");
            return FreeLetters(Environment.GetLogicalDrives(), remembered?.GetSubKeyNames() ?? []);
        }

        /// <summary>Refused for want of the right account, so asking for one can help.</summary>
        internal static bool NeedsSignIn(int error) => error is 5 or 86 or 1326 or 1327 or 1330 or 1331 or 1907 or 1909 or 2202;

        // ── Asking Windows ──────────────────────────────────────────────────────────────────────

        // The shell's Network folder also lists devices, such as a television. Those have an id for a name.
        public IEnumerable<string> Computers()
            => ShellItems.In("shell:::{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}")
                .Select(item => ComputerOf(item.Name(ShellItems.ParsingName))).OfType<string>();

        public SharedFolders Shares(string computer)
        {
            var names = new List<string>();
            int resume = 0, result;
            do
            {
                result = NetShareEnum(computer, 1, out IntPtr list, -1, out int count, out _, ref resume);
                if (result is not (0 or MoreData)) return new(result, []);
                try
                {
                    int size = Marshal.SizeOf<Share>();
                    for (int i = 0; i < count; i++)
                    {
                        var share = Marshal.PtrToStructure<Share>(list + i * size);
                        if (IsForPeople(share.Name, share.Type)) names.Add(share.Name);
                    }
                }
                finally { NetApiBufferFree(list); }
            }
            while (result == MoreData);
            return new(0, names);
        }

        public int Check(string folder) => GetFileAttributesW(folder) == uint.MaxValue ? Marshal.GetLastWin32Error() : 0;

        public int Connect(IntPtr window, string? letter, string share, bool keep, bool otherAccount)
        {
            var resource = new Resource { Type = letter == null ? 0 : 1, LocalName = letter, RemoteName = share };
            return WNetAddConnection3W(window, ref resource, null, null, Interactive | (keep ? Remember : 0) | (otherAccount ? AlwaysAsk : 0));
        }

        public int Disconnect(string letter, bool force) => WNetCancelConnection2W(letter.TrimEnd('\\'), Remember, force);

        public string? Mapped(string letter)
        {
            int length = 1024;
            var share = new StringBuilder(length);
            // 1201 is a remembered mapping whose computer isn't there right now.
            return WNetGetConnectionW(letter.TrimEnd('\\'), share, ref length) is 0 or 1201 && share.Length > 0 ? share.ToString() : null;
        }

        // ── Windows ─────────────────────────────────────────────────────────────────────────────

        private const int MoreData = 234, Remember = 1, Interactive = 8, AlwaysAsk = 16;

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Share { public string Name; public uint Type; public string Remark; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Resource { public int Scope, Type, DisplayType, Usage; public string? LocalName, RemoteName, Comment, Provider; }

        [DllImport("netapi32.dll", CharSet = CharSet.Unicode)]
        private static extern int NetShareEnum(string server, int level, out IntPtr list, int preferred, out int count, out int total, ref int resume);

        [DllImport("netapi32.dll")]
        private static extern int NetApiBufferFree(IntPtr list);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFileAttributesW(string path);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        private static extern int WNetAddConnection3W(IntPtr window, ref Resource resource, string? password, string? user, int flags);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        private static extern int WNetCancelConnection2W(string name, int flags, bool force);

        [DllImport("mpr.dll", CharSet = CharSet.Unicode)]
        private static extern int WNetGetConnectionW(string letter, StringBuilder share, ref int length);
    }
}
