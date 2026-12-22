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
        private const int SysCommand = 0x112, MinimizeCommand = 0xF020, MaximizeCommand = 0xF030, RestoreCommand = 0xF120, CloseCommand = 0xF060, MoveCommand = 0xF010;
        private const long HasMaximize = 0x10000, HasMinimize = 0x20000;

        internal static void Click(IntPtr window, IntPtr inFront)
        {
            switch (TaskWindows.Click(window == inFront, IsIconic(window)))
            {
                case TaskClick.Minimize:
                    Minimize(window);
                    break;
                case TaskClick.Restore:
                    Restore(window);
                    break;
                default:
                    Switch(window);
                    break;
            }
        }

        /// <summary>Brings a window forward, out of the bar first if it is minimized.</summary>
        internal static void Show(IntPtr window) { if (IsIconic(window)) Restore(window); else Switch(window); }

        internal static bool IsMinimized(IntPtr window) => IsIconic(window);

        // A dialog the program has open is what takes the keyboard, not the window behind it.
        private static void Switch(IntPtr window) => SetForegroundWindow(GetLastActivePopup(window));

        internal static void Minimize(IntPtr window) => Send(window, MinimizeCommand);

        internal static void Maximize(IntPtr window) { Send(window, MaximizeCommand); SetForegroundWindow(window); }

        internal static void Restore(IntPtr window) { Send(window, RestoreCommand); SetForegroundWindow(window); }

        internal static void Close(IntPtr window) => Send(window, CloseCommand);

        /// <summary>Windows' own Move: the arrow keys move the window, Enter leaves it there and Escape puts it back.
        /// It ends when another window takes the keyboard, so the window comes to the front first.</summary>
        internal static void Move(IntPtr window) { Switch(window); Send(window, MoveCommand); }

        internal static bool CanMove(IntPtr window) => !CanRestore(window);

        internal static bool CanMinimize(IntPtr window) => !IsIconic(window) && (Style(window) & HasMinimize) != 0;

        internal static bool CanMaximize(IntPtr window) => !IsZoomed(window) && (Style(window) & HasMaximize) != 0;

        internal static bool CanRestore(IntPtr window) => IsIconic(window) || IsZoomed(window);

        private static long Style(IntPtr window) => GetWindowLongPtr(window, -16).ToInt64();

        private static void Send(IntPtr window, int command) => PostMessage(window, SysCommand, new IntPtr(command), IntPtr.Zero);

        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool PostMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);
    }
}
