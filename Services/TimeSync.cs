using System;
using System.Globalization;
using System.IO;
using System.Security;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>Whether Windows keeps the clock right by itself. Managed is a PC that takes its time from a work domain.</summary>
    internal enum TimeSyncState { Off, On, Managed }

    /// <summary>Where the PC's clock is set. Tests stand in for this, so only a test VM has its clock changed.</summary>
    internal interface ITimeSync
    {
        TimeSyncState Read();
        bool SetAutomatic(bool on);
        bool SyncNow();
        bool SetClock(DateTime time);
    }

    /// <summary>The Windows Time service, through its documented settings and w32tm. Every change takes an administrator.</summary>
    internal sealed class WindowsTimeSync : ITimeSync
    {
        private const string Settings = @"SYSTEM\CurrentControlSet\Services\W32Time\Parameters";
        private const string Tool = "&([Environment]::SystemDirectory+'\\w32tm.exe') ";

        public TimeSyncState Read()
        {
            try
            {
                using var key = Registry.LocalMachine.OpenSubKey(Settings);
                return StateOf(key?.GetValue("Type") as string);
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { return TimeSyncState.Managed; }
        }

        internal static TimeSyncState StateOf(string? type) => type?.ToUpperInvariant() switch
        {
            "NTP" => TimeSyncState.On,
            "NT5DS" or "ALLSYNC" => TimeSyncState.Managed,
            _ => TimeSyncState.Off,
        };

        public bool SetAutomatic(bool on) => AdminTask.Run(AutomaticScript(on));
        public bool SyncNow() => AdminTask.Run("Start-Service w32time;" + Tool + "/resync /force;if($LASTEXITCODE){exit 1}");
        public bool SetClock(DateTime time) => AdminTask.Run(ClockScript(time, DateTime.UtcNow));

        // The service may be stopped, and reads the setting when it starts.
        internal static string AutomaticScript(bool on)
            => $"Set-ItemProperty 'HKLM:\\{Settings}' Type {(on ? "NTP" : "NoSync")};" + (on ? "Start-Service w32time;" : "") + Tool + "/config /update|Out-Null";

        /// <param name="asked">When the time was chosen. The wait at Windows' permission prompt is added on.</param>
        internal static string ClockScript(DateTime time, DateTime? asked = null)
        {
            string waited = asked is { } then ? $"+([datetime]::UtcNow.Ticks-{then.Ticks.ToString(CultureInfo.InvariantCulture)})" : "";
            return $"Set-Date ([datetime]::new({time.Ticks.ToString(CultureInfo.InvariantCulture)}{waited}))|Out-Null";
        }
    }
}
