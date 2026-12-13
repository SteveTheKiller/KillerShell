using System.Diagnostics;
using System.Threading.Tasks;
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

        /// <summary>From an ordinary start: the taskbar is on and nothing runs it, as after an install or when only the
        /// programs were closed. A second keeper leaves by itself, so starting beside the one from sign-in is harmless.
        /// The installed copy also takes over from a portable one, which is what runs it when it was just installed.</summary>
        internal static async Task StartIfMissing()
        {
            // Twice, because the one that was told to leave a moment ago, by an Exit, can still be on its way out.
            for (int looks = 0; looks < 2; looks++)
            {
                if (looks > 0) await Task.Delay(5000).ConfigureAwait(false);
                if (!IsOn || !CanTurnOn) return;
                using var current = Process.GetCurrentProcess();
                string image = current.MainModule!.FileName;
                if (DesktopSession.IsRunning())
                {
                    if (App.IsPortable() || DesktopSession.IsRunningFrom(image)) continue;
                    DesktopSession.Stop();
                }
                DesktopSession.Start(image);
            }
        }

        /// <summary>For Exit, which closes all of KillerShell. Being on is saved, so the taskbar is back with the next
        /// start or sign-in.</summary>
        internal static void CloseUntilNextStart()
        {
            if (IsOn && CanTurnOn) DesktopSession.Stop();
        }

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
