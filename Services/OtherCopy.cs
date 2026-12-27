using System;
using System.IO;
using KillerFamily.Deployment;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>
    /// KillerShell can be installed for one account and for everyone at once. Both copies use the settings in the account's
    /// key and its one entry for starting with Windows, so uninstalling a copy leaves those to the one that stays.
    /// </summary>
    internal static class OtherCopy
    {
        /// <summary>Takes a copy's own marks out of the app's key. The last copy takes the whole key.</summary>
        internal static void RemoveSettings(RegistryKey hive, string path, string[] markers, bool stays)
        {
            if (!stays)
            {
                hive.DeleteSubKeyTree(path, throwOnMissingSubKey: false);
                return;
            }
            using var key = hive.OpenSubKey(path, writable: true);
            foreach (string marker in markers) key?.DeleteValue(marker, throwOnMissingValue: false);
        }

        /// <summary>Both entries of this account, for the app and for its taskbar.</summary>
        internal static void LeaveStartup(string removed, string? stays)
        {
            using var run = Registry.CurrentUser.OpenSubKey(StartupRegistration.RunKeyPath, writable: true);
            LeaveStartup(run, AppInfo.DisplayName, removed, stays);
            LeaveStartup(run, Desktop.DesktopSession.RunEntry, removed, stays);
        }

        /// <summary>An entry that starts the removed copy starts the one that stays from now on, or goes when there is none.
        /// One that starts another copy, a portable one too, is left alone unless its file is gone.</summary>
        internal static void LeaveStartup(RegistryKey? run, string name, string removed, string? stays)
        {
            if (run?.GetValue(name) is not string command || command.Length == 0) return;
            // Written by StartupRegistration.Command, so the program is in quotes.
            int end = command.StartsWith("\"", StringComparison.Ordinal) ? command.IndexOf('"', 1) : -1;
            string exe = end > 0 ? command.Substring(1, end - 1) : command;
            if (!string.Equals(exe, removed, StringComparison.OrdinalIgnoreCase) && (ShortcutTarget.IsRemote(exe) || File.Exists(exe) || string.Equals(exe, stays, StringComparison.OrdinalIgnoreCase))) return;
            if (stays == null) run.DeleteValue(name, throwOnMissingValue: false);
            else run.SetValue(name, StartupRegistration.Command(stays, end > 0 ? command.Substring(end + 1).Trim() : ""), RegistryValueKind.String);
        }
    }
}
