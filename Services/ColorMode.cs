using System;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace KillerShell.Services
{
    /// <summary>Windows' light or dark mode: once for apps, once for Windows itself (the Start menu, the taskbar, the notifications).</summary>
    internal sealed record ColorModes(bool AppsDark, bool WindowsDark);

    internal interface IColorModeStore
    {
        ColorModes Read();
        bool Set(ColorModes modes);
    }

    /// <summary>The two switches Windows' own Personalization page writes, and the message it sends so open windows repaint.</summary>
    internal sealed class WindowsColorMode : IColorModeStore
    {
        private const string Key = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize";

        public ColorModes Read()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Key);
            return new(key?.GetValue("AppsUseLightTheme") is 0, key?.GetValue("SystemUsesLightTheme") is 0);
        }

        public bool Set(ColorModes modes)
        {
            using (var key = Registry.CurrentUser.CreateSubKey(Key))
            {
                if (key == null) return false;
                key.SetValue("AppsUseLightTheme", modes.AppsDark ? 0 : 1, RegistryValueKind.DWord);
                key.SetValue("SystemUsesLightTheme", modes.WindowsDark ? 0 : 1, RegistryValueKind.DWord);
            }
            Announce();
            return true;
        }

        /// <summary>Tells every window that Windows' colors are different now.</summary>
        internal static void Announce() => SendMessageTimeout((IntPtr)0xFFFF, 0x001A, IntPtr.Zero, "ImmersiveColorSet", 2, 3000, out _);   // WM_SETTINGCHANGE, abort if hung

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, uint message, IntPtr wParam, string lParam, uint flags, uint timeout, out IntPtr result);
    }
}
