using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>A time zone by Windows' id for it and the name Windows shows, which starts with its offset.</summary>
    internal sealed record TimeZoneChoice(string Id, string Name)
    {
        /// <summary>The name without the offset, which is what someone types to find it in a list.</summary>
        internal string Place => Name.StartsWith("(", StringComparison.Ordinal) && Name.IndexOf(") ", StringComparison.Ordinal) is > 0 and var end
            ? Name.Substring(end + 2) : Name;
    }

    /// <summary>The PC's time zone. Tests stand in for this, so only a test VM has its zone changed.</summary>
    internal interface ITimeZones
    {
        IReadOnlyList<TimeZoneChoice> All();
        string Current();
        bool Set(string id);
    }

    /// <summary>The time zone through kernel32, which lets a standard user change it unless a policy says otherwise.</summary>
    internal sealed class WindowsTimeZones : ITimeZones
    {
        public IReadOnlyList<TimeZoneChoice> All()
        {
            // .NET has the names in Windows' own language and order. Only a zone Windows also lists can be set.
            var known = new HashSet<string>(Zones().Select(zone => zone.Key), StringComparer.OrdinalIgnoreCase);
            return [.. TimeZoneInfo.GetSystemTimeZones().Where(zone => known.Contains(zone.Id)).Select(zone => new TimeZoneChoice(zone.Id, zone.DisplayName))];
        }

        public string Current() => GetDynamicTimeZoneInformation(out var zone) == Invalid ? "" : zone.Key;

        public bool Set(string id)
        {
            foreach (var found in Zones())
            {
                if (!string.Equals(found.Key, id, StringComparison.OrdinalIgnoreCase)) continue;
                var zone = found;
                if (!WithPrivilege(() => SetDynamicTimeZoneInformation(ref zone))) return false;
                TimeZoneInfo.ClearCachedData();
                SendMessageTimeout(new IntPtr(0xFFFF), 0x1A, IntPtr.Zero, "intl", 2, 2000, out _);   // tells Explorer and everything else
                return true;
            }
            return false;
        }

        private static IEnumerable<Zone> Zones()
        {
            for (int i = 0; EnumDynamicTimeZoneInformation(i, out var zone) == 0; i++) yield return zone;
        }

        /// <summary>Windows gives every user the right to change the time zone, switched off until it is asked for.</summary>
        private static bool WithPrivilege(Func<bool> change)
        {
            if (!OpenProcessToken(GetCurrentProcess(), 0x28, out IntPtr token)) return false;   // adjust privileges, query
            try
            {
                if (!LookupPrivilegeValue(null, "SeTimeZonePrivilege", out long luid)) return false;
                var state = new Privileges { Count = 1, Luid = luid, Attributes = 2 };
                if (!AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero) || Marshal.GetLastWin32Error() != 0) return false;
                try { return change(); }
                finally
                {
                    state.Attributes = 0;
                    AdjustTokenPrivileges(token, false, ref state, 0, IntPtr.Zero, IntPtr.Zero);
                }
            }
            finally { CloseHandle(token); }
        }

        private const int Invalid = -1;

        [StructLayout(LayoutKind.Sequential)]
        private struct Moment
        {
            internal short Year, Month, DayOfWeek, Day, Hour, Minute, Second, Milliseconds;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Zone
        {
            internal int Bias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string StandardName;
            internal Moment StandardDate;
            internal int StandardBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string DaylightName;
            internal Moment DaylightDate;
            internal int DaylightBias;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Key;
            [MarshalAs(UnmanagedType.U1)] internal bool DynamicDaylightDisabled;
        }

        [StructLayout(LayoutKind.Sequential, Pack = 4)]
        private struct Privileges
        {
            internal int Count;
            internal long Luid;
            internal int Attributes;
        }

        [DllImport("advapi32.dll")] private static extern int EnumDynamicTimeZoneInformation(int index, out Zone zone);
        [DllImport("kernel32.dll")] private static extern int GetDynamicTimeZoneInformation(out Zone zone);
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool SetDynamicTimeZoneInformation(ref Zone zone);
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll", CharSet = CharSet.Unicode, EntryPoint = "LookupPrivilegeValueW")] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool LookupPrivilegeValue(string? system, string name, out long luid);
        [DllImport("advapi32.dll", SetLastError = true)] [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool AdjustTokenPrivileges(IntPtr token, [MarshalAs(UnmanagedType.Bool)] bool disableAll, ref Privileges state, int length, IntPtr previous, IntPtr returned);
        [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, string lParam, int flags, int milliseconds, out IntPtr result);
    }
}
