using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Security;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>A program that starts with Windows, for this account or for everyone on the PC.</summary>
    internal sealed record StartupApp(string Name, string Command, bool Everyone);

    /// <summary>The programs in the Run keys and the Startup folders. Windows has no documented way to ask which of them are
    /// turned off, so this doesn't say.</summary>
    internal static class StartupApps
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

        // These run something else, so their own name says nothing of what starts.
        private static readonly string[] Starters = ["rundll32", "cmd", "powershell", "pwsh", "wscript", "cscript", "mshta", "conhost", "explorer", "update"];

        internal static IReadOnlyList<StartupApp> Read()
        {
            var found = new List<StartupApp>();
            AddKey(found, RegistryHive.CurrentUser, RegistryView.Registry64);
            AddFolder(found, Environment.SpecialFolder.Startup, everyone: false);
            AddKey(found, RegistryHive.LocalMachine, RegistryView.Registry64);
            AddKey(found, RegistryHive.LocalMachine, RegistryView.Registry32);
            AddFolder(found, Environment.SpecialFolder.CommonStartup, everyone: true);
            return [.. found.OrderBy(one => one.Everyone).ThenBy(one => one.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        private static void AddKey(List<StartupApp> found, RegistryHive hive, RegistryView view)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var key = root.OpenSubKey(RunKey);
                foreach (string value in key?.GetValueNames() ?? [])
                    if (value.Length > 0 && key!.GetValue(value) is string command && command.Trim().Length > 0)
                        found.Add(new StartupApp(NameOf(value, command), command.Trim(), hive == RegistryHive.LocalMachine));
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { /* closed to this account */ }
        }

        private static void AddFolder(List<StartupApp> found, Environment.SpecialFolder folder, bool everyone)
        {
            try
            {
                string path = Environment.GetFolderPath(folder);
                if (path.Length == 0 || !Directory.Exists(path)) return;
                foreach (string file in Directory.GetFiles(path))
                    if (!Path.GetFileName(file).Equals("desktop.ini", StringComparison.OrdinalIgnoreCase))
                        found.Add(new StartupApp(Path.GetFileNameWithoutExtension(file),
                            (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget.RawPath(file) : null) ?? file, everyone));
            }
            catch (Exception error) when (error is UnauthorizedAccessException or IOException) { /* closed to this account */ }
        }

        /// <summary>The name in the program's own file, or the one it was registered under.</summary>
        internal static string NameOf(string value, string command)
        {
            string program = ProgramIn(command);
            try
            {
                // A program on another machine isn't asked, as that machine may be off.
                if (Path.IsPathRooted(program) && !ShortcutTarget.IsRemote(program)
                    && !Starters.Contains(Path.GetFileNameWithoutExtension(program), StringComparer.OrdinalIgnoreCase)
                    && FileVersionInfo.GetVersionInfo(program).FileDescription?.Trim() is { Length: > 0 } described) return described;
            }
            catch (Exception error) when (error is IOException or ArgumentException or NotSupportedException or UnauthorizedAccessException) { /* gone, or not a path */ }
            return value;
        }

        /// <summary>The program a command starts, which may have spaces in its path without quotes around it.</summary>
        internal static string ProgramIn(string command)
        {
            command = Environment.ExpandEnvironmentVariables(command).Trim();
            if (command.StartsWith("\"", StringComparison.Ordinal)) return command.Split('"')[1];
            var program = Regex.Match(command, @"^.*?\.(exe|com|cmd|bat)(?=\s|$)", RegexOptions.IgnoreCase);
            return program.Success ? program.Value : command.Split(' ')[0];
        }
    }
}
