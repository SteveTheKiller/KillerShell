using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Security;

namespace KillerShell.Services
{
    /// <summary>Runs a short script as administrator, for the settings Windows keeps from everyone else. Windows asks the
    /// user first, unless KillerShell is running as administrator already.</summary>
    internal static class AdminTask
    {
        /// <summary>True when the script ran to its end. False when it failed or the user said no. Waits, so call it off the window's thread.</summary>
        internal static bool Run(string script)
        {
            if (Shell.MainWindow.IsElevated) return RunElevated(script);
            try
            {
                var start = ElevatedRelaunch.Info(PowerShell, ImmutablePowerShell.Arguments(ToItsEnd(script)));
                start.WindowStyle = ProcessWindowStyle.Hidden;
                return Finished(start, 10);
            }
            catch (Exception error) when (error is Win32Exception or SecurityException or InvalidOperationException or IOException) { return false; }
        }

        /// <summary>The same in a process that runs as administrator already.</summary>
        /// <param name="minutes">How long it may take, for the few that run longer than a setting does.</param>
        internal static bool RunElevated(string script, int minutes = 10)
        {
            try { return Finished(ElevatedStart.PowerShell(ToItsEnd(script)), minutes); }
            catch (Exception error) when (error is Win32Exception or SecurityException or InvalidOperationException or IOException) { return false; }
        }

        private static string ToItsEnd(string script) => "$ErrorActionPreference='Stop';try{" + script + ";exit 0}catch{exit 1}";

        /// <summary>The same for what the user's own account may do, with no question from Windows.</summary>
        internal static bool RunAsUser(string script)
        {
            script = ToItsEnd(script);
            try
            {
                return Finished(Shell.MainWindow.IsElevated ? ElevatedStart.PowerShell(script)
                    : new ProcessStartInfo(PowerShell, ImmutablePowerShell.Arguments(script)) { UseShellExecute = false, CreateNoWindow = true }, 10);
            }
            catch (Exception error) when (error is Win32Exception or SecurityException or InvalidOperationException or IOException) { return false; }
        }

        private static string PowerShell => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe");

        private static bool Finished(ProcessStartInfo start, int minutes)
        {
            using var process = Process.Start(start);
            return process != null && process.WaitForExit(minutes * 60000) && process.ExitCode == 0;
        }
    }
}
