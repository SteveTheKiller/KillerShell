using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>Where a file in a synced folder is, as its row shows it.</summary>
    public enum CloudState { None, OnlineOnly, OnThisPc, AlwaysKept, NotSynced }

    /// <summary>
    /// The state of files in a folder that OneDrive, or any program using Windows' own cloud files,
    /// keeps in step. It is read from the folder listing, so nothing here opens or downloads a file.
    /// </summary>
    internal static class CloudFiles
    {
        private const FileAttributes Pinned = (FileAttributes)0x80000;
        private const uint Placeholder = 0x1, InSync = 0x8;

        /// <param name="cloud">Windows' placeholder state, or null when it would not say.</param>
        internal static CloudState StateOf(FileAttributes attributes, uint? cloud, bool directory)
        {
            bool online = FileThumbnails.IsOnlineOnly(attributes), kept = (attributes & Pinned) != 0;
            if (cloud is { } state && (state & (Placeholder | InSync)) != (Placeholder | InSync)) return CloudState.NotSynced;
            if (online) return kept ? CloudState.NotSynced : CloudState.OnlineOnly;
            if (kept) return CloudState.AlwaysKept;
            // A folder can be here while the files inside it are not, so it gets no mark of its own.
            return directory || cloud == null ? CloudState.None : CloudState.OnThisPc;
        }

        /// <summary>The mark an icon or a row carries.</summary>
        internal static string GlyphOf(CloudState state) => state switch
        {
            CloudState.OnlineOnly => ((char)0xE753).ToString(),
            CloudState.OnThisPc => ((char)0xE930).ToString(),
            CloudState.AlwaysKept => ((char)0xEC61).ToString(),
            CloudState.NotSynced => ((char)0xE895).ToString(),
            _ => string.Empty,
        };

        /// <summary>The mark in words.</summary>
        internal static string LabelOf(CloudState state) => state == CloudState.None ? string.Empty : Shell.MainWindow.LocStatic("Str_Cloud_" + state);

        /// <summary>True when reading this file would download it first.</summary>
        internal static bool IsOnlineOnly(string path)
        {
            try { return FileThumbnails.IsOnlineOnly(File.GetAttributes(path)); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
        }

        /// <summary>True for a folder some program keeps in step with the cloud.</summary>
        internal static bool IsSynced(string folder)
        {
            // Windows 10 before 1709 has no cldapi.dll.
            try { return CfGetSyncRootInfoByPath(folder, 0, out _, sizeof(long), IntPtr.Zero) == 0; }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return false; }
        }

        /// <summary>The state of everything in a synced folder by name, and nothing for any other folder.</summary>
        internal static Dictionary<string, CloudState> Read(string folder)
            => IsSynced(folder) ? Find(Path.Combine(folder, "*")) : [];

        /// <summary>The state of one item. The caller has checked that its folder is synced.</summary>
        internal static CloudState ReadOne(string path)
        {
            foreach (var found in Find(path)) return found.Value;
            return CloudState.None;
        }

        private static Dictionary<string, CloudState> Find(string pattern)
        {
            var states = new Dictionary<string, CloudState>(StringComparer.OrdinalIgnoreCase);
            // Windows hides the sync state from ordinary programs unless the thread asks to see it.
            sbyte before = RtlSetThreadPlaceholderCompatibilityMode(2);
            try
            {
                IntPtr search = FindFirstFile(pattern, out var item);
                if (search == new IntPtr(-1)) return states;
                try
                {
                    do
                    {
                        if (item.Name is "." or "..") continue;
                        uint? cloud = before < 0 ? null : CfGetPlaceholderStateFromAttributeTag(item.Attributes, item.Tag);
                        if (cloud == uint.MaxValue) cloud = null;
                        states[item.Name] = StateOf((FileAttributes)item.Attributes, cloud,
                            ((FileAttributes)item.Attributes & FileAttributes.Directory) != 0);
                    }
                    while (FindNextFile(search, out item));
                }
                finally { FindClose(search); }
            }
            finally { if (before >= 0) RtlSetThreadPlaceholderCompatibilityMode(before); }
            return states;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode, Pack = 4)]
        private struct FoundItem
        {
            public uint Attributes;
            public long Created, Accessed, Written;
            public uint SizeHigh, SizeLow, Tag, Reserved;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)] public string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 14)] public string ShortName;
        }

        [DllImport("cldapi.dll", CharSet = CharSet.Unicode)]
        private static extern int CfGetSyncRootInfoByPath(string path, int infoClass, out long info, int length, IntPtr returned);

        [DllImport("cldapi.dll")]
        private static extern uint CfGetPlaceholderStateFromAttributeTag(uint attributes, uint tag);

        [DllImport("ntdll.dll")]
        private static extern sbyte RtlSetThreadPlaceholderCompatibilityMode(sbyte mode);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr FindFirstFile(string pattern, out FoundItem item);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindNextFile(IntPtr search, out FoundItem item);

        [DllImport("kernel32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool FindClose(IntPtr search);
    }
}
