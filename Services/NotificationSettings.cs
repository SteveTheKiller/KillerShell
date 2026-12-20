using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.ServiceProcess;
using Microsoft.Win32;

namespace KillerShell.Services
{
    internal sealed record NotificationState(bool On, bool Sound, bool LockScreen);

    internal interface INotificationStore
    {
        NotificationState Read();
        bool SetOn(bool on);
        bool SetSound(bool on);
        bool SetLockScreen(bool on);
    }

    /// <summary>The switches of Windows' own Notifications page, written where it writes them. One nobody has touched isn't
    /// there, and is on. The switch for a single app is also kept in a database of Windows' own, so that one stays in Windows Settings.</summary>
    internal sealed class WindowsNotifications : INotificationStore
    {
        private const string Push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications", Settings = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings",
            SoundName = "NOC_GLOBAL_SETTING_ALLOW_NOTIFICATION_SOUND", LockName = "NOC_GLOBAL_SETTING_ALLOW_TOASTS_ABOVE_LOCK";

        public NotificationState Read() => new(IsOn(Push, "ToastEnabled"), IsOn(Settings, SoundName), IsOn(Settings, LockName));

        public bool SetOn(bool on) => Set(Push, "ToastEnabled", on) && ReadAgain();
        public bool SetSound(bool on) => Set(Settings, SoundName, on);
        public bool SetLockScreen(bool on) => Set(Settings, LockName, on) && Set(Push, "LockScreenToastEnabled", on);

        private static bool IsOn(string path, string name)
        {
            using var key = Registry.CurrentUser.OpenSubKey(path);
            return key?.GetValue(name) is not 0;
        }

        private static bool Set(string path, string name, bool on)
        {
            using var key = Registry.CurrentUser.CreateSubKey(path);
            if (key == null) return false;
            key.SetValue(name, on ? 1 : 0, RegistryValueKind.DWord);
            return true;
        }

        /// <summary>Windows' notification service reads its switch only as it starts, so it is started again. That needs no administrator.</summary>
        private static bool ReadAgain()
        {
            var services = ServiceController.GetServices();
            try
            {
                var each = services.Where(service => service.ServiceName.StartsWith("WpnUserService_", StringComparison.OrdinalIgnoreCase)).ToDictionary(service => service.ServiceName);
                using var self = Process.GetCurrentProcess();
                return RestartOwn(each.Select(one => (one.Key, SessionOf(one.Key))), self.SessionId, name => Restart(each[name]));
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception) { return false; }
            finally { foreach (var service in services) service.Dispose(); }
        }

        /// <summary>Everyone who is signed in has a copy of the service, and only this user's may be touched. One that
        /// isn't running has no session, and reads the switch when it starts.</summary>
        internal static bool RestartOwn(IEnumerable<(string Name, int? Session)> services, int session, Func<string, bool> restart)
            => services.Where(service => service.Session == session).All(service => restart(service.Name));

        private static bool Restart(ServiceController service)
        {
            try
            {
                service.Stop();
                service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                service.Start();
                service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                return true;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException) { return false; }
        }

        // ServiceController's own handle asks for every right there is, and only an administrator has those.
        internal static int? SessionOf(string name)
        {
            IntPtr manager = OpenSCManager(null, null, 1), service = IntPtr.Zero;   // SC_MANAGER_CONNECT
            try
            {
                if (manager != IntPtr.Zero) service = OpenService(manager, name, 4);   // SERVICE_QUERY_STATUS
                return service != IntPtr.Zero && QueryServiceStatusEx(service, 0, out var status, Marshal.SizeOf<ServiceStatus>(), out _)
                    && status.Process != 0 && ProcessIdToSessionId(status.Process, out int session) ? session : null;
            }
            finally
            {
                if (service != IntPtr.Zero) CloseServiceHandle(service);
                if (manager != IntPtr.Zero) CloseServiceHandle(manager);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ServiceStatus { public int Type, State, Accepted, Exit, OwnExit, CheckPoint, WaitHint, Process, Flags; }

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenSCManager(string? machine, string? database, int access);

        [DllImport("advapi32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr OpenService(IntPtr manager, string name, int access);

        [DllImport("advapi32.dll")]
        private static extern bool CloseServiceHandle(IntPtr handle);

        [DllImport("advapi32.dll")]
        private static extern bool QueryServiceStatusEx(IntPtr service, int level, out ServiceStatus status, int size, out int needed);

        [DllImport("kernel32.dll")]
        private static extern bool ProcessIdToSessionId(int process, out int session);
    }
}
