using System;

namespace KillerShell.Desktop
{
    /// <summary>Win+Alt+S, which moves the keyboard to the taskbar. Win+T is Windows' own taskbar, and
    /// Win+Alt+T belongs to its Game Bar. Windows gives a shortcut to whoever asks first, so another
    /// program can already have this one. App Settings only names it when it works.</summary>
    internal static class BarShortcut
    {
        internal const int Message = 0x312;

        /// <summary>"0" when the running taskbar was refused the shortcut.</summary>
        internal const string Setting = "TaskbarShortcut";

        private const int AltWindowsOnce = 0x4009, Claimed = 1, Trial = 2;

        /// <summary>Takes the shortcut for this process, and writes down whether Windows gave it.</summary>
        internal static void Claim()
            => App.SetSetting(Setting, DesktopNative.RegisterHotKey(IntPtr.Zero, Claimed, AltWindowsOnce, 'S') ? "1" : "0");

        /// <summary>Whether the shortcut works now, or would once the taskbar is on.</summary>
        internal static bool Works(bool barIsOn)
        {
            if (barIsOn) return App.GetSetting(Setting) != "0";
            if (!DesktopNative.RegisterHotKey(IntPtr.Zero, Trial, AltWindowsOnce, 'S')) return false;
            DesktopNative.UnregisterHotKey(IntPtr.Zero, Trial);
            return true;
        }
    }
}
