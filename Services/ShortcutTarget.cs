using System;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;

namespace KillerShell.Services
{
    /// <summary>
    /// Reads a .lnk's target and icon location without resolving either, so a caller can tell
    /// whether drawing the shortcut's icon would make the shell reach out to another machine.
    /// </summary>
    internal static class ShortcutTarget
    {
        /// <summary>True when the link's icon location or target is on a remote host.</summary>
        internal static bool ReachesRemote(string lnkPath)
        {
            object? link = null;
            try
            {
                link = new CShellLink();
                ((IPersistFile)link).Load(lnkPath, 0);   // STGM_READ
                var shell = (IShellLinkW)link;

                var sb = new StringBuilder(1024);
                shell.GetIconLocation(sb, sb.Capacity, out _);
                if (IsRemote(sb.ToString())) return true;

                foreach (uint flags in new uint[] { SLGP_RAWPATH, 0 })
                {
                    sb.Clear();
                    shell.GetPath(sb, sb.Capacity, IntPtr.Zero, flags);
                    if (IsRemote(sb.ToString())) return true;
                }
                return false;
            }
            catch
            {
                // A link the shell cannot read is drawn with the generic icon rather than asked about.
                return true;
            }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }

        /// <summary>The link's stored target path, read without resolving it, or null when the link
        /// has no path target (a web place, for one) or cannot be read.</summary>
        internal static string? RawPath(string lnkPath)
        {
            object? link = null;
            try
            {
                link = new CShellLink();
                ((IPersistFile)link).Load(lnkPath, 0);   // STGM_READ
                var sb = new StringBuilder(1024);
                ((IShellLinkW)link).GetPath(sb, sb.Capacity, IntPtr.Zero, SLGP_RAWPATH);
                string path = Environment.ExpandEnvironmentVariables(sb.ToString());
                return path.Length == 0 ? null : path;
            }
            catch { return null; }
            finally
            {
                if (link != null) Marshal.ReleaseComObject(link);
            }
        }

        /// <summary>Saves a new shortcut. A program starts in its own folder.</summary>
        internal static void Create(string lnkPath, string target, string arguments)
        {
            var link = new CShellLink();
            try
            {
                var shell = (IShellLinkW)link;
                shell.SetPath(target);
                if (arguments.Length > 0) shell.SetArguments(arguments);
                if (System.IO.File.Exists(target)) shell.SetWorkingDirectory(System.IO.Path.GetDirectoryName(target) ?? "");
                ((IPersistFile)link).Save(lnkPath, true);
            }
            finally { Marshal.ReleaseComObject(link); }
        }

        internal static bool IsRemote(string? location)
        {
            if (string.IsNullOrWhiteSpace(location)) return false;
            string s = Environment.ExpandEnvironmentVariables(location!.Trim().Trim('"'));
            if (s.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase)) return true;
            if (s.StartsWith(@"\\?\", StringComparison.Ordinal) || s.StartsWith(@"\\.\", StringComparison.Ordinal)) return false;
            if (s.StartsWith(@"\\", StringComparison.Ordinal) || s.StartsWith("//", StringComparison.Ordinal)) return true;
            return s.IndexOf("://", StringComparison.Ordinal) > 0
                || s.StartsWith("file:", StringComparison.OrdinalIgnoreCase);
        }

        private const uint SLGP_RAWPATH = 0x4;

        [ComImport, Guid("00021401-0000-0000-C000-000000000046")]
        private class CShellLink { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("000214F9-0000-0000-C000-000000000046")]
        private interface IShellLinkW
        {
            void GetPath([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszFile, int cch, IntPtr pfd, uint fFlags);
            void GetIDList(out IntPtr ppidl);
            void SetIDList(IntPtr pidl);
            void GetDescription([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszName, int cch);
            void SetDescription([MarshalAs(UnmanagedType.LPWStr)] string pszName);
            void GetWorkingDirectory([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszDir, int cch);
            void SetWorkingDirectory([MarshalAs(UnmanagedType.LPWStr)] string pszDir);
            void GetArguments([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszArgs, int cch);
            void SetArguments([MarshalAs(UnmanagedType.LPWStr)] string pszArgs);
            void GetHotkey(out short pwHotkey);
            void SetHotkey(short wHotkey);
            void GetShowCmd(out int piShowCmd);
            void SetShowCmd(int iShowCmd);
            void GetIconLocation([Out, MarshalAs(UnmanagedType.LPWStr)] StringBuilder pszIconPath, int cch, out int piIcon);
            void SetIconLocation([MarshalAs(UnmanagedType.LPWStr)] string pszIconPath, int iIcon);
            void SetRelativePath([MarshalAs(UnmanagedType.LPWStr)] string pszPathRel, uint dwReserved);
            void Resolve(IntPtr hwnd, uint fFlags);
            void SetPath([MarshalAs(UnmanagedType.LPWStr)] string pszFile);
        }
    }
}
