using System.Diagnostics;
using KillerFamily.Deployment;

namespace KillerShell.Desktop
{
    /// <summary>Turns the KillerShell taskbar on and off, now and at every sign-in.</summary>
    internal static class TaskbarSwitch
    {
        internal static bool IsOn => StartupRegistration.IsEnabled(DesktopSession.RunEntry);

        /// <summary>False from an administrator's window, which must not start the taskbar: everything
        /// opened from it would run as administrator.</summary>
        internal static bool CanTurnOn => !DesktopSession.IsAdministratorHalf();

        /// <summary>Waits for the taskbar to leave when turning it off, so call it off the window's thread.</summary>
        internal static void Set(bool on)
        {
            if (!StartupRegistration.Set(DesktopSession.RunEntry, on, DesktopSession.KeeperArgument)) return;
            if (!on) { DesktopSession.Stop(); return; }
            App.SetSetting(DesktopSession.FailuresSetting, "");   // asked for again, so it gets all its tries back
            App.SetSetting(BarShortcut.Setting, BarShortcut.Works(false) ? "1" : "0");   // until the bar says for itself
            using var current = Process.GetCurrentProcess();
            DesktopSession.Start(current.MainModule!.FileName);
        }
    }
}
