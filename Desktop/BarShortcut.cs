using System;

namespace KillerShell.Desktop
{
    /// <summary>Win+Alt+X, which moves the keyboard to the taskbar. Win+T is Windows' own taskbar, and
    /// Windows takes Win+Alt+T and Win+Alt+W too. An S looks like a 5 in the interface font. Windows gives a shortcut to whoever asks first, so another
    /// program can already have this one. App Settings only names it when it works.</summary>
    internal static class BarShortcut
    {
        internal const int Message = 0x312;

        /// <summary>"0" when the running taskbar was refused the shortcut.</summary>
        internal const string Setting = "TaskbarShortcut";

        private const int AltWindowsOnce = 0x4009, Key = 'X', Claimed = 1, Trial = 2;

        /// <summary>Takes the shortcut for this process, and writes down whether Windows gave it.</summary>
        internal static void Claim()
            => App.SetSetting(Setting, DesktopNative.RegisterHotKey(IntPtr.Zero, Claimed, AltWindowsOnce, Key) ? "1" : "0");

        /// <summary>Whether the shortcut works now, or would once the taskbar is on.</summary>
        internal static bool Works(bool barIsOn)
        {
            if (barIsOn) return App.GetSetting(Setting) != "0";
            if (!DesktopNative.RegisterHotKey(IntPtr.Zero, Trial, AltWindowsOnce, Key)) return false;
            DesktopNative.UnregisterHotKey(IntPtr.Zero, Trial);
            return true;
        }
    }
}
