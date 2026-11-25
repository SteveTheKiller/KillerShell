using System;
using System.ComponentModel;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <summary>
    /// An open handle on a folder that is about to be written into or deleted from, held for as
    /// long as that work runs.
    /// </summary>
    /// <remarks>
    /// A path checked once can be swapped for a junction before it is used, and an admin window
    /// working in a folder the user can write would then copy into, or delete from, wherever
    /// the junction points. The handle is opened on the folder entry itself (never through a
    /// reparse point) and without FILE_SHARE_DELETE, so while it is held nobody can rename or
    /// delete the folder, and the folder it names is confirmed by its final path against the
    /// one the operation planned.
    /// </remarks>
    internal sealed class PinnedDirectory : IDisposable
    {
        private readonly SafeFileHandle _handle;
        private PinnedDirectory(SafeFileHandle handle) { _handle = handle; }
        public void Dispose() => _handle.Dispose();

        /// <summary>
        /// Opens <paramref name="dir"/> and confirms it is a real folder whose final path is
        /// <paramref name="expectedFinal"/> (when given). Throws IOException otherwise.
        /// </summary>
        internal static PinnedDirectory Open(string dir, string? expectedFinal)
        {
            SafeFileHandle h = OpenEntry(dir);
            try
            {
                if (!GetFileInformationByHandle(h, out var info))
                    throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
                if ((info.Attributes & FileAttributeReparsePoint) != 0)
                    throw new IOException("'" + dir + "' turned into a link while it was being worked on, so it was left alone.");
                if ((info.Attributes & FileAttributeDirectory) == 0)
                    throw new IOException("'" + dir + "' is no longer a folder.");
                if (expectedFinal != null)
                {
                    string final = FinalPath(h);
                    if (!SamePath(final, expectedFinal))
                        throw new IOException("'" + dir + "' now leads somewhere else, so it was left alone.");
                }
                return new PinnedDirectory(h);
            }
            catch { h.Dispose(); throw; }
        }

        /// <summary>The folder's final path now, or null when it cannot be opened.</summary>
        internal static string? FinalPathOf(string dir)
        {
            try
            {
                // Opened THROUGH reparse points here on purpose: a link the user already had in
                // the path when the operation was planned is part of what they chose.
                using var h = CreateFile(dir, FileReadAttributes, ShareAll, IntPtr.Zero, OpenExisting,
                                         FileFlagBackupSemantics, IntPtr.Zero);
                if (h.IsInvalid) return null;
                return FinalPath(h);
            }
            catch { return null; }
        }

        /// <summary>The planned final path of <paramref name="path"/> under a root whose final path is known.</summary>
        internal static string? Expected(string? rootFinal, string root, string path)
        {
            if (rootFinal == null) return null;
            string r = root.TrimEnd('\\', '/');
            string p = path.TrimEnd('\\', '/');
            if (string.Equals(p, r, StringComparison.OrdinalIgnoreCase)) return rootFinal;
            if (!p.StartsWith(r + "\\", StringComparison.OrdinalIgnoreCase)) return null;
            return rootFinal.TrimEnd('\\') + p.Substring(r.Length);
        }

        private static SafeFileHandle OpenEntry(string dir)
        {
            // FILE_LIST_DIRECTORY as well: a handle holding only FILE_READ_ATTRIBUTES takes no
            // part in sharing checks, so it would not stop a rename of the folder at all.
            var h = CreateFile(dir, FileReadAttributes | FileListDirectory, FileShareRead | FileShareWrite, IntPtr.Zero, OpenExisting,
                               FileFlagBackupSemantics | FileFlagOpenReparsePoint, IntPtr.Zero);
            if (h.IsInvalid)
            {
                int err = Marshal.GetLastWin32Error();
                h.Dispose();
                throw new IOException(new Win32Exception(err).Message, unchecked((int)0x80070000) | err);
            }
            return h;
        }

        private static string FinalPath(SafeFileHandle h)
        {
            var sb = new StringBuilder(1024);
            uint n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0);
            if (n > sb.Capacity) { sb = new StringBuilder((int)n + 1); n = GetFinalPathNameByHandle(h, sb, (uint)sb.Capacity, 0); }
            if (n == 0) throw new IOException(new Win32Exception(Marshal.GetLastWin32Error()).Message);
            return sb.ToString(0, (int)n);
        }

        private static bool SamePath(string a, string b)
            => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        private const uint FileReadAttributes = 0x80;
        private const uint FileListDirectory = 0x1;
        private const uint FileShareRead = 1, FileShareWrite = 2, ShareAll = 7;
        private const uint OpenExisting = 3;
        private const uint FileFlagBackupSemantics = 0x02000000;
        private const uint FileFlagOpenReparsePoint = 0x00200000;
        private const uint FileAttributeDirectory = 0x10;
        private const uint FileAttributeReparsePoint = 0x400;

        [StructLayout(LayoutKind.Sequential)]
        private struct ByHandleFileInformation
        {
            public uint Attributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME Created, Accessed, Written;
            public uint VolumeSerial, SizeHigh, SizeLow, Links, IndexHigh, IndexLow;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security,
            uint disposition, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool GetFileInformationByHandle(SafeFileHandle h, out ByHandleFileInformation info);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern uint GetFinalPathNameByHandle(SafeFileHandle h, StringBuilder path, uint size, uint flags);
    }
}
