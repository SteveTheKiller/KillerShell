using System;
using System.Collections;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>
    /// A program that can be uninstalled. A desktop one carries the <paramref name="Command"/> its own installer left for that, a
    /// Store app its <paramref name="Package"/> name. <paramref name="Icon"/> is a program or picture file, or nothing.
    /// </summary>
    internal sealed record InstalledProgram(string Name, string Publisher, string Version, long Size, DateTime? Installed, string Command, string Package, string Icon);

    /// <summary>The programs of Windows' own Installed apps page: what installers registered, and the Store's.</summary>
    internal static class InstalledPrograms
    {
        private const string Uninstall = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";

        internal static IReadOnlyList<InstalledProgram> Read()
        {
            var found = new List<InstalledProgram>();
            foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
            {
                using var root = RegistryKey.OpenBaseKey(hive, view);
                using var all = root.OpenSubKey(Uninstall);
                foreach (string name in all?.GetSubKeyNames() ?? [])
                    using (var key = all!.OpenSubKey(name))
                        if (key != null && Desktop(name, key) is { } program) found.Add(program);
            }
            found.AddRange(Store());
            return [.. found.GroupBy(one => (one.Name, one.Version, one.Command, one.Package)).Select(same => same.First()).OrderBy(one => one.Name, StringComparer.CurrentCultureIgnoreCase)];
        }

        private static InstalledProgram? Desktop(string id, RegistryKey key)
        {
            string Said(string name) => (Convert.ToString(key.GetValue(name), CultureInfo.InvariantCulture) ?? "").Trim();
            string name = Said("DisplayName"), command = Said("UninstallString");
            // Parts of Windows, parts of other programs, and updates aren't listed there either.
            if (name.Length == 0 || command.Length == 0 || key.GetValue("SystemComponent") is 1 || Said("ParentKeyName").Length > 0) return null;
            string icon = Regex.Replace(Environment.ExpandEnvironmentVariables(Said("DisplayIcon")), @",\s*-?\d+$", "").Trim('"', ' ');
            return new(name, Said("Publisher"), Said("DisplayVersion"), key.GetValue("EstimatedSize") is int kilobytes ? (uint)kilobytes * 1024L : 0,
                Day(Said("InstallDate")), UninstallCommand(command, key.GetValue("WindowsInstaller") is 1, id), "", icon);
        }

        private static List<InstalledProgram> Store()
        {
            var found = new List<InstalledProgram>();
            try
            {
                object manager = Activator.CreateInstance(WinRt.Class("Windows.Management.Deployment.PackageManager"))!;
                foreach (object package in (IEnumerable)WinRt.Call(manager, "FindPackagesForUser", "")!)
                    try
                    {
                        // Frameworks and language packs are parts, and Windows' own parts can't be removed.
                        if (WinRt.Get(package, "IsFramework") is true || WinRt.Get(package, "IsResourcePackage") is true || Convert.ToInt32(WinRt.Get(package, "SignatureKind")) == 4) continue;
                        object id = WinRt.Get(package, "Id")!;
                        if (!IsListed((string)WinRt.Get(id, "Name")!)) continue;
                        string name = (string)WinRt.Get(package, "DisplayName")!;
                        if (name.Length == 0) continue;
                        found.Add(new(name, WinRt.Get(package, "PublisherDisplayName") as string ?? "", VersionOf(WinRt.Get(id, "Version")!), 0,
                            WinRt.Get(package, "InstalledDate") is DateTimeOffset day ? day.LocalDateTime : null, "", (string)WinRt.Get(id, "FullName")!,
                            WinRt.Get(package, "Logo") is Uri { IsFile: true } logo ? logo.LocalPath : ""));
                    }
                    catch (TargetInvocationException) { /* half removed, so it has no name to read */ }
            }
            catch (Exception error) when (error is TargetInvocationException or TypeLoadException or FileNotFoundException or InvalidCastException) { /* a copy of Windows with no Store apps */ }
            return found;
        }

        /// <summary>KillerShell's package identity is a part of KillerShell, which is in the list as a program already.</summary>
        internal static bool IsListed(string packageName) => packageName != PackageIdentity.PackageName;

        private static string VersionOf(object version)
        {
            string Part(string name) => Convert.ToString(version.GetType().GetField(name)?.GetValue(version), CultureInfo.InvariantCulture) ?? "";
            return string.Join(".", Part("Major"), Part("Minor"), Part("Build"), Part("Revision"));
        }

        /// <summary>Installer packages often register the command that repairs them, which also asks about removing. This one removes.</summary>
        internal static string UninstallCommand(string command, bool installerPackage, string key)
            => installerPackage && Regex.IsMatch(key, @"\A\{[0-9A-Fa-f-]{36}\}\z") ? "msiexec.exe /X" + key : command;

        /// <summary>A command as a program and what it is told.</summary>
        internal static (string Program, string Arguments) Split(string command)
        {
            command = Environment.ExpandEnvironmentVariables(command).Trim();
            string program = StartupApps.ProgramIn(command);
            int length = command.StartsWith("\"", StringComparison.Ordinal) ? program.Length + 2 : program.Length;
            return (program, command.Length > length ? command.Substring(length).Trim() : "");
        }

        /// <summary>The day in a year, month, day number, or nothing for anything else an installer wrote.</summary>
        internal static DateTime? Day(string? text)
            => DateTime.TryParseExact(text, "yyyyMMdd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) ? day : null;

        /// <summary>Removes a Store app, or starts a desktop program's own uninstaller, which takes it from there.</summary>
        internal static bool Remove(InstalledProgram program)
        {
            if (program.Package.Length > 0) return AdminTask.RunAsUser("Remove-AppxPackage -Package " + PowerShellText.Literal(program.Package));
            try
            {
                var (file, arguments) = Split(program.Command);
                using var started = Process.Start(new ProcessStartInfo(file, arguments) { UseShellExecute = true });
                return true;
            }
            catch (Exception error) when (error is Win32Exception or FileNotFoundException or InvalidOperationException) { return false; }   // gone, or the user said no
        }
    }
}
