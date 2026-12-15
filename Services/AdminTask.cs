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
            script = "$ErrorActionPreference='Stop';try{" + script + ";exit 0}catch{exit 1}";
            try
            {
                ProcessStartInfo start;
                if (Shell.MainWindow.IsElevated) start = ElevatedStart.PowerShell(script);
                else
                {
                    start = ElevatedRelaunch.Info(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), @"WindowsPowerShell\v1.0\powershell.exe"),
                        ImmutablePowerShell.Arguments(script));
                    start.WindowStyle = ProcessWindowStyle.Hidden;
                }
                using var process = Process.Start(start);
                return process != null && process.WaitForExit(600000) && process.ExitCode == 0;
            }
            catch (Exception error) when (error is Win32Exception or SecurityException or InvalidOperationException or IOException) { return false; }
        }
    }
}
