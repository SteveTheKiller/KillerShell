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
    /// <summary>Where Windows was told to start a program.</summary>
    internal enum StartupPlace { UserRun, UserFolder, MachineRun, MachineRun32, MachineFolder }

    /// <summary>A program that starts with Windows. Entry is what it is registered under, and File is empty when its
    /// program can't be found.</summary>
    internal sealed record StartupApp(string Name, string Command, StartupPlace Place, string Entry, bool On = true, string File = "")
    {
        /// <summary>For every account on the PC, which takes an administrator to change.</summary>
        internal bool Everyone => Place >= StartupPlace.MachineRun;
    }

    /// <summary>
    /// The programs in the Run keys and the Startup folders, and whether each is turned on. Windows has no call for that
    /// last part. It is kept in the StartupApproved keys, which Task Manager and Windows Settings write the same way.
    /// </summary>
    internal static class StartupApps
    {
        private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
        private const string ApprovedKey = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\";

        // These run something else, so their own name says nothing of what starts.
        private static readonly string[] Starters = ["rundll32", "cmd", "powershell", "pwsh", "wscript", "cscript", "mshta", "conhost", "explorer", "update"];

        internal static IReadOnlyList<StartupApp> Read()
        {
            var found = new List<StartupApp>();
            AddKey(found, StartupPlace.UserRun, RegistryView.Registry64);
            AddFolder(found, StartupPlace.UserFolder, Environment.SpecialFolder.Startup);
            AddKey(found, StartupPlace.MachineRun, RegistryView.Registry64);
            AddKey(found, StartupPlace.MachineRun32, RegistryView.Registry32);
            AddFolder(found, StartupPlace.MachineFolder, Environment.SpecialFolder.CommonStartup);
            return [.. found.OrderBy(one => one.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        /// <summary>Turns a program on or off for the next sign-in, as Task Manager does. Asks for an administrator when it
        /// starts for everyone, so call it off the window's thread.</summary>
        internal static bool Set(StartupApp app, bool on)
        {
            byte[] mark = Mark(on, DateTime.UtcNow);
            if (app.Everyone && !Shell.MainWindow.IsElevated) return AdminTask.Run(MarkScript(app, mark));
            try
            {
                using var root = Root(app.Place);
                using var key = root.CreateSubKey(Approved(app.Place));
                key.SetValue(app.Entry, mark, RegistryValueKind.Binary);
                return true;
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { return false; }
        }

        internal static string MarkScript(StartupApp app, byte[] mark)
            => $"[Microsoft.Win32.Registry]::SetValue({PowerShellText.Literal(@"HKEY_LOCAL_MACHINE\" + Approved(app.Place))},{PowerShellText.Literal(app.Entry)},[byte[]]({string.Join(",", mark)}),'Binary')";

        /// <summary>An odd first byte is off. Anything else is on, and so is a program with no mark.</summary>
        internal static bool IsOn(byte[]? mark) => mark is not { Length: > 0 } || (mark[0] & 1) == 0;

        /// <summary>Twelve bytes: 2 for on, or 3 for off and when it was turned off.</summary>
        internal static byte[] Mark(bool on, DateTime now)
            => on ? [2, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0] : [3, 0, 0, 0, .. BitConverter.GetBytes(now.ToFileTimeUtc())];

        private static string Approved(StartupPlace place) => ApprovedKey + place switch
        {
            StartupPlace.UserRun or StartupPlace.MachineRun => "Run",
            StartupPlace.MachineRun32 => "Run32",
            _ => "StartupFolder",
        };

        private static RegistryKey Root(StartupPlace place)
            => RegistryKey.OpenBaseKey(place >= StartupPlace.MachineRun ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, RegistryView.Registry64);

        private static bool IsOn(StartupPlace place, string entry)
        {
            using var root = Root(place);
            using var key = root.OpenSubKey(Approved(place));
            return IsOn(key?.GetValue(entry) as byte[]);
        }

        private static void AddKey(List<StartupApp> found, StartupPlace place, RegistryView view)
        {
            try
            {
                using var root = RegistryKey.OpenBaseKey(place == StartupPlace.UserRun ? RegistryHive.CurrentUser : RegistryHive.LocalMachine, view);
                using var key = root.OpenSubKey(RunKey);
                foreach (string value in key?.GetValueNames() ?? [])
                    if (value.Length > 0 && key!.GetValue(value) is string command && command.Trim().Length > 0)
                        found.Add(new StartupApp(NameOf(value, command), command.Trim(), place, value, IsOn(place, value), FileIn(command)));
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { /* closed to this account */ }
        }

        private static void AddFolder(List<StartupApp> found, StartupPlace place, Environment.SpecialFolder folder)
        {
            try
            {
                string path = Environment.GetFolderPath(folder);
                if (path.Length == 0 || !Directory.Exists(path)) return;
                foreach (string file in Directory.GetFiles(path))
                {
                    string entry = Path.GetFileName(file);
                    if (entry.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                    string target = (Path.GetExtension(file).Equals(".lnk", StringComparison.OrdinalIgnoreCase) ? ShortcutTarget.RawPath(file) : null) ?? file;
                    found.Add(new StartupApp(Path.GetFileNameWithoutExtension(file), target, place, entry, IsOn(place, entry), Found(target)));
                }
            }
            catch (Exception error) when (error is SecurityException or UnauthorizedAccessException or IOException) { /* closed to this account */ }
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

        /// <summary>The file of the program a command starts, or nothing when it isn't there.</summary>
        internal static string FileIn(string command)
        {
            string program = ProgramIn(command);
            try
            {
                if (program.Length == 0 || Path.IsPathRooted(program)) return Found(program);
                string system = Path.Combine(Environment.SystemDirectory, program);
                return Found(system) is { Length: > 0 } file ? file : Found(system + ".exe");
            }
            catch (ArgumentException) { return ""; }   // not a path
        }

        private static string Found(string file) => file.Length > 0 && !ShortcutTarget.IsRemote(file) && File.Exists(file) ? file : "";
    }
}
