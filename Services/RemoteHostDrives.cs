#nullable enable
using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>
    /// The drives of the PC a remote desktop session is coming from. Remote Desktop brings them over as \\tsclient
    /// shares, which no drive letter here points at, so Explorer lists them by name ("C on SHREDDER") and so does
    /// KillerShell. Only the share list is read: a drive's space is a trip across the connection, and is left for when
    /// it is opened.
    /// </summary>
    internal static class RemoteHostDrives
    {
        internal const string Root = @"\\tsclient\";

        /// <summary>The host's drives, or none when this isn't a remote desktop session or it brought no drives.</summary>
        internal static IReadOnlyList<(string Path, string Name)> Read(string nameFormat)
        {
            try
            {
                if (GetSystemMetrics(0x1000) == 0) return [];   // SM_REMOTESESSION
                return From(HostName(), Shares(), nameFormat);
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException or ExternalException) { return []; }
        }

        /// <summary>The name of the PC this session is coming from, or "".</summary>
        internal static string HostName()
        {
            if (!WTSQuerySessionInformation(IntPtr.Zero, -1, 10, out IntPtr buffer, out int _)) return "";   // WTSClientName
            try { return Marshal.PtrToStringUni(buffer) ?? ""; }
            finally { WTSFreeMemory(buffer); }
        }

        internal static IReadOnlyList<(string Path, string Name)> From(string host, IEnumerable<string> shares, string nameFormat)
        {
            if (string.IsNullOrWhiteSpace(host)) return [];
            return [.. shares
                .Where(share => share.StartsWith(Root, StringComparison.OrdinalIgnoreCase) && share.Length > Root.Length
                                && share.IndexOf('\\', Root.Length) < 0)
                .Select(share => share.Substring(Root.Length))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(drive => drive, StringComparer.OrdinalIgnoreCase)
                .Select(drive => (Root + drive, string.Format(nameFormat, drive, host)))];
        }

        // The Remote Desktop network provider lists \\tsclient's shares the way Explorer's Network does.
        private static List<string> Shares()
        {
            var found = new List<string>();
            var server = new NetResource { RemoteName = Root.TrimEnd('\\') };
            if (WNetOpenEnum(2, 1, 0, server, out IntPtr list) != 0) return found;   // RESOURCE_GLOBALNET, RESOURCETYPE_DISK
            const int room = 16 * 1024;
            IntPtr buffer = Marshal.AllocHGlobal(room);
            try
            {
                while (true)
                {
                    int count = -1, size = room;
                    if (WNetEnumResource(list, ref count, buffer, ref size) != 0) break;   // ERROR_NO_MORE_ITEMS or a failure
                    int each = Marshal.SizeOf(typeof(NetResource));
                    for (int i = 0; i < count; i++)
                        if (Marshal.PtrToStructure<NetResource>(buffer + i * each).RemoteName is { } name) found.Add(name);
                }
            }
            finally
            {
                Marshal.FreeHGlobal(buffer);
                WNetCloseEnum(list);
            }
            return found;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private sealed class NetResource
        {
            public int Scope, Type, DisplayType, Usage;
            public string? LocalName, RemoteName, Comment, Provider;
        }

        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("wtsapi32.dll", CharSet = CharSet.Unicode)] private static extern bool WTSQuerySessionInformation(IntPtr server, int session, int what, out IntPtr buffer, out int bytes);
        [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)] private static extern int WNetOpenEnum(int scope, int type, int usage, NetResource resource, out IntPtr list);
        [DllImport("mpr.dll", CharSet = CharSet.Unicode)] private static extern int WNetEnumResource(IntPtr list, ref int count, IntPtr buffer, ref int size);
        [DllImport("mpr.dll")] private static extern int WNetCloseEnum(IntPtr list);
    }
}
