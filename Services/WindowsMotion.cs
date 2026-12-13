using System;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>
    /// Whether bars and panels may slide. Windows has one switch for what moves inside a window and another for
    /// windows themselves, and tuning a PC for performance often clears only the first. Someone who wants
    /// nothing to move has both off. Windows is asked each time, because WPF's SystemParameters kept its old
    /// answer when the second one changed under a running taskbar.
    /// </summary>
    internal static class WindowsMotion
    {
        private const int GetClientAreaAnimation = 0x1042, GetAnimation = 0x48;

        internal static bool Allowed
        {
            get
            {
                if (SystemParametersInfo(GetClientAreaAnimation, 0, out int inside, 0) && inside != 0) return true;
                var windows = new AnimationInfo { Size = Marshal.SizeOf(typeof(AnimationInfo)) };
                return SystemParametersInfo(GetAnimation, windows.Size, ref windows, 0) && windows.Minimize != 0;
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct AnimationInfo { internal int Size, Minimize; }

        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfo(int action, int size, out int value, int change);
        [DllImport("user32.dll", EntryPoint = "SystemParametersInfoW")]
        private static extern bool SystemParametersInfo(int action, int size, ref AnimationInfo value, int change);
    }
}
