using System;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>
    /// What the bar asks other programs' windows to do. Everything is posted, never sent, so a frozen
    /// program can't hold the bar up. They are the title bar's own commands, because Windows refuses
    /// ShowWindow and WM_CLOSE from an ordinary program to an administrator's window and lets these by.
    /// </summary>
    internal static class WindowControl
    {
        private const int SysCommand = 0x112, Minimize = 0xF020, Restore = 0xF120, CloseCommand = 0xF060;

        internal static void Click(IntPtr window, IntPtr inFront)
        {
            switch (TaskWindows.Click(window == inFront, IsIconic(window)))
            {
                case TaskClick.Minimize:
                    PostMessage(window, SysCommand, new IntPtr(Minimize), IntPtr.Zero);
                    break;
                case TaskClick.Restore:
                    PostMessage(window, SysCommand, new IntPtr(Restore), IntPtr.Zero);
                    SetForegroundWindow(window);
                    break;
                default:
                    // A dialog the program has open is what takes the keyboard, not the window behind it.
                    SetForegroundWindow(GetLastActivePopup(window));
                    break;
            }
        }

        internal static void Close(IntPtr window) => PostMessage(window, SysCommand, new IntPtr(CloseCommand), IntPtr.Zero);

        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
