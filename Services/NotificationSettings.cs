using System;
using System.ComponentModel;
using System.Linq;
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
                foreach (var service in services.Where(service => service.ServiceName.StartsWith("WpnUserService_", StringComparison.OrdinalIgnoreCase)))
                {
                    if (service.Status == ServiceControllerStatus.Running)
                    {
                        service.Stop();
                        service.WaitForStatus(ServiceControllerStatus.Stopped, TimeSpan.FromSeconds(10));
                    }
                    service.Start();
                    service.WaitForStatus(ServiceControllerStatus.Running, TimeSpan.FromSeconds(10));
                }
                return true;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception or System.ServiceProcess.TimeoutException) { return false; }
            finally { foreach (var service in services) service.Dispose(); }
        }
    }
}
