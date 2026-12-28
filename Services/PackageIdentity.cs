#nullable enable
using System;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>
    /// Gives KillerShell a package identity, which is what Windows asks of an app before it hands over other apps'
    /// notifications. The identity is a sparse package (Package\AppxManifest.xml), signed by release.ps1 and carried
    /// inside the exe. Each user gets it registered on their first run of a released build, with the install folder as
    /// its external location, and Windows treats KillerShell as that package from the next launch on. A build without
    /// the package, such as a developer's, has nothing to register and runs as it always has.
    /// </summary>
    internal static class PackageIdentity
    {
        internal const string PackageName = "KillerShell";
        private const string Resource = "KillerShell.Identity.msix";
        private const string RegisteredSetting = "PackageIdentityVersion";

        /// <summary>Whether this is the id Windows gives KillerShell while it runs as its package.</summary>
        internal static bool IsPackage(string id)
            => id.StartsWith(PackageName + "_", StringComparison.Ordinal) && id.EndsWith("!" + PackageName, StringComparison.Ordinal);

        /// <summary>True when this process runs as the packaged app.</summary>
        internal static bool IsPackaged
        {
            get
            {
                try
                {
                    int length = 0;
                    return GetCurrentPackageFullName(ref length, null) != 15700;   // APPMODEL_ERROR_NO_PACKAGE
                }
                catch (EntryPointNotFoundException) { return false; }
            }
        }

        /// <summary>
        /// Lets Windows' own taskbar know a window by KillerShell's file, as it does without a package. Windows draws a
        /// packaged app's button from picture files in the install folder. KillerShell is one file and has none there, so
        /// its button was a gray square. By its file, it gets the Start menu shortcut's icon and shares a button with a
        /// pinned KillerShell. Windows takes this from the window only: set for the whole process, the package wins.
        /// </summary>
        internal static void GoByFile(System.Windows.Window window)
        {
            IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            // The installer's windows have a name of their own already (Controls/TaskbarIdentity.cs).
            if (!IsPackaged || handle == IntPtr.Zero || WindowAppId.Of(handle).Length > 0) return;
            if (Process.GetCurrentProcess().MainModule?.FileName is not { } exe) return;
            WindowAppId.Set(handle, TaskbarId(exe));
            System.Windows.Interop.HwndSource.FromHwnd(handle)?.AddHook(TakeBack);
        }

        private static IntPtr TakeBack(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0002) WindowAppId.Set(window, null);   // WM_DESTROY
            return IntPtr.Zero;
        }

        internal static string TaskbarId(string exe) => TaskbarId(exe, Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles));

        /// <summary>The id Windows gives a program that has none of its own: its path, with Program Files as that folder's
        /// number. An id can have 128 characters.</summary>
        internal static string TaskbarId(string exe, string programFiles)
        {
            string id = exe.StartsWith(programFiles + @"\", StringComparison.OrdinalIgnoreCase)
                ? "{6D809377-6AF0-444B-8957-A3773F02200E}" + exe.Substring(programFiles.Length) : exe;
            return id.Length <= 128 ? id : "SteveTheKiller." + AppInfo.DisplayName;
        }

        private static string Mark(string version, string exeFolder) => version + "|" + exeFolder;

        /// <summary>The identity belongs to one folder, so a portable copy that gets installed has to register again.</summary>
        internal static bool NeedsRegistering(string? saved, string version, string exeFolder)
            => !string.Equals(saved, Mark(version, exeFolder), StringComparison.OrdinalIgnoreCase);

        /// <summary>Registers the identity for this user, in the background, when this build carries one and it isn't
        /// registered for this version in this folder yet.</summary>
        internal static void EnsureRegistered(string version)
        {
            if (IsPackaged) return;
            string? exe = Process.GetCurrentProcess().MainModule?.FileName;
            if (exe == null) return;
            string exeFolder = Path.GetDirectoryName(exe)!;
            if (!NeedsRegistering(App.GetSetting(RegisteredSetting), version, exeFolder)) return;
            using var package = typeof(PackageIdentity).Assembly.GetManifestResourceStream(Resource);
            if (package == null) return;

            string folder = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.DisplayName, "identity");
            string file = Path.Combine(folder, Resource);
            try
            {
                Directory.CreateDirectory(folder);
                using (var copy = File.Create(file)) package.CopyTo(copy);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return; }

            string script = "Add-AppxPackage -Path " + Quote(file) + " -ExternalLocation " + Quote(exeFolder) + " -ErrorAction Stop";
            Task.Run(() =>
            {
                if (RunPowerShell(script) == 0)
                    System.Windows.Application.Current?.Dispatcher.BeginInvoke(new Action(() => App.SetSetting(RegisteredSetting, Mark(version, exeFolder))));
            });
        }

        /// <summary>Takes the identity away from the user this runs as, for an uninstall. Removing a package ends its running
        /// processes, the uninstall's own among them, so this is left to a hidden PowerShell that waits for the uninstall to
        /// finish. An elevated uninstall names the copy that started it as <paramref name="other"/>: it still cleans up after
        /// this one, and it is the same user's when nobody else's password was typed.</summary>
        internal static void RemoveAfterExit(Process? other = null)
        {
            int own = Process.GetCurrentProcess().Id;
            // Opened, never created: an uninstall for one user has deleted them by now.
            RegistryKey? settings = null;
            try { settings = Registry.CurrentUser.OpenSubKey(App.RegKey, writable: true); }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            using (settings) Remove(other == null ? [own] : [own, other.Id], settings, script => Start(script)?.Dispose());
        }

        /// <summary>The removal itself, once <paramref name="processes"/> have closed. An uninstall for all users keeps this
        /// user's settings, and the note in them has to go, or the same version installed again would not register.</summary>
        internal static void Remove(int[] processes, RegistryKey? settings, Action<string> run)
        {
            try { settings?.DeleteValue(RegisteredSetting, throwOnMissingValue: false); }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or IOException) { }
            run(AfterExit("Get-AppxPackage -Name " + Quote(PackageName) + " | Remove-AppxPackage -ErrorAction SilentlyContinue", processes));
        }

        /// <summary>A script that runs <paramref name="step"/> once all of these processes have closed.</summary>
        internal static string AfterExit(string step, params int[] processes)
            => "Wait-Process -Id " + string.Join(",", processes) + " -Timeout 120 -ErrorAction SilentlyContinue; " + step;

        private static Process? Start(string script)
        {
            try
            {
                string encoded = Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
                return Process.Start(new ProcessStartInfo(
                    Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe"),
                    "-NoProfile -NonInteractive -ExecutionPolicy Bypass -EncodedCommand " + encoded)
                {
                    UseShellExecute = false,
                    CreateNoWindow = true,
                });
            }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return null; }
        }

        /// <summary>A PowerShell single-quoted string.</summary>
        internal static string Quote(string value) => "'" + value.Replace("'", "''") + "'";

        private static int RunPowerShell(string script)
        {
            using var run = Start(script);
            if (run == null) return -1;
            run.WaitForExit(60000);
            return run.HasExited ? run.ExitCode : -1;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern int GetCurrentPackageFullName(ref int length, StringBuilder? name);    }
}
