using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// What lies over a bar. Windows puts its own taskbar back on top when an app that filled the screen closes, after
    /// ours, so on a shared edge its hidden one slides out over ours. It also doesn't always say that such an app is gone.
    /// </summary>
    internal static class BarOrder
    {
        private const int Foreground = 3, Shown = 0x8002, Reordered = 0x8004, Moved = 0x800B;

        private delegate void WinEvent(IntPtr hook, int what, IntPtr window, int item, int child, int thread, int time);

        private static readonly WinEvent Seen = OnEvent;   // Windows keeps only the address
        private static Action? _look;
        private static IntPtr _front, _show, _order, _move;
        private static int _thread;

        // The window in front, and the one that was there before it.
        private static IntPtr _last, _before;

        // A closing window is still there for a moment after it has lost the keyboard, so each change is looked at twice.
        private static readonly DispatcherTimer Again = new() { Interval = TimeSpan.FromMilliseconds(300) };

        /// <summary>Calls <paramref name="look"/> whenever the Windows taskbar moves or is shown, or another window comes to the front.</summary>
        internal static void Start(Action look)
        {
            _look = look;
            _last = DesktopNative.GetForegroundWindow();
            if (_front == IntPtr.Zero)
            {
                _front = SetWinEventHook(Foreground, Foreground, IntPtr.Zero, Seen, 0, 0, 0);
                Again.Tick += SecondLook;
            }
            FollowExplorer();
        }

        private static void SecondLook(object? sender, EventArgs e)
        {
            Again.Stop();
            _look?.Invoke();
        }

        /// <summary>Before the process ends. .NET still answers Windows' messages while it shuts down, and a call to code that
        /// is no longer there then ends as a crash.</summary>
        internal static void Stop()
        {
            foreach (var hook in new[] { _front, _show, _order, _move })
                if (hook != IntPtr.Zero) UnhookWinEvent(hook);
            _front = _show = _order = _move = IntPtr.Zero;
            _thread = 0;
            _look = null;
            Again.Stop();
            Again.Tick -= SecondLook;
        }

        /// <summary>Again after Explorer restarts, because only its taskbar's thread is listened to. Everything on the
        /// screen moves all the time.</summary>
        internal static void FollowExplorer()
        {
            int thread = GetWindowThreadProcessId(WindowsTaskbar.Tray(), out int process);
            if (_look == null || thread == 0 || thread == _thread) return;
            if (_show != IntPtr.Zero) UnhookWinEvent(_show);
            if (_order != IntPtr.Zero) UnhookWinEvent(_order);
            if (_move != IntPtr.Zero) UnhookWinEvent(_move);
            _thread = thread;
            _show = SetWinEventHook(Shown, Shown, IntPtr.Zero, Seen, process, thread, 0);
            _order = SetWinEventHook(Reordered, Reordered, IntPtr.Zero, Seen, process, thread, 0);
            _move = SetWinEventHook(Moved, Moved, IntPtr.Zero, Seen, process, thread, 0);
        }

        private static void OnEvent(IntPtr hook, int what, IntPtr window, int item, int child, int thread, int time)
        {
            if (what != Foreground && (item != 0 || child != 0)) return;
            Heard(what, window);
        }

        // A look is waiting in the queue.
        private static bool _queued;

        /// <summary>Notes what happened, and looks once Windows has let go. The hook is called from inside Windows' own
        /// message handling, where any error ends the whole process and takes the taskbar with it.</summary>
        internal static void Heard(int what, IntPtr window)
        {
            // Win+B goes to a part of the Windows taskbar first, and then to the whole.
            if (what == Foreground && (window = GetAncestor(window, 2)) != _last) (_before, _last) = (_last, window);   // GA_ROOT
            if (what != Foreground && !IsWindowsTaskbar(window)) return;
            if (_queued) return;
            _queued = true;
            Again.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() =>
            {
                _queued = false;
                _look?.Invoke();
                if (!Again.IsEnabled) Again.Start();
            }));
        }

        /// <summary>True while the Windows taskbar is in front of this bar and wasn't asked for. Win+B asks for it, and
        /// leaves the window that had the keyboard where it was. When that window closed or was minimized, Windows only
        /// had nothing else to give the keyboard to.</summary>
        internal static bool IsUnderWindowsTaskbar(IntPtr bar)
        {
            if (IsWindowsTaskbar(DesktopNative.GetForegroundWindow()) && IsWindowVisible(_before) && !IsIconic(_before)) return false;
            for (var above = GetWindow(bar, 3); above != IntPtr.Zero; above = GetWindow(above, 3))   // GW_HWNDPREV
                if (IsWindowsTaskbar(above) && IsWindowVisible(above)) return true;
            return false;
        }

        /// <summary>The window of the app in front on this screen if it fills it, as a game or a video does. One that fills the screen
        /// behind other windows doesn't count: a remote desktop can lie over every screen all day.</summary>
        internal static IntPtr Filler(DesktopNative.Rect screen)
        {
            var filler = IntPtr.Zero;
            EnumWindows((window, _) =>   // from front to back
            {
                if (Fills(window, screen)) filler = window;
                return filler == IntPtr.Zero && !IsAppOn(window, screen);
            }, IntPtr.Zero);
            return filler;
        }

        // A window kept above all others, such as a meter, doesn't say what is in use under it. Neither does an app's own dialog.
        private static bool IsAppOn(IntPtr window, DesktopNative.Rect screen)
            => (DesktopNative.ExtendedStyle(window) & 8) == 0 && !IsIconic(window) && OpenWindows.GetsButton(window)
                && DesktopNative.ScreenOf(DesktopNative.BoundsOf(window)).Equals(screen);

        internal static bool Fills(IntPtr window, DesktopNative.Rect screen)
        {
            if (!IsWindowVisible(window) || IsIconic(window)) return false;
            var at = DesktopNative.BoundsOf(window);
            if (at.Left > screen.Left || at.Top > screen.Top || at.Right < screen.Right || at.Bottom < screen.Bottom) return false;
            const long clickedThrough = 0x20;   // WS_EX_TRANSPARENT: a layer some programs draw over everything
            if ((DesktopNative.ExtendedStyle(window) & clickedThrough) != 0 || GetProp(window, "NonRudeHWND") != IntPtr.Zero) return false;
            if (DwmGetWindowAttribute(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0) return false;   // on another virtual desktop, or asleep
            if (ClassOf(window) is "Progman" or "WorkerW") return false;   // Windows' desktop
            // A maximized window covers the screen too when no taskbar takes space. It still has its title bar.
            const long titleBar = 0xC00000;   // WS_CAPTION
            return !(IsZoomed(window) && (GetWindowLongPtr(window, -16).ToInt64() & titleBar) == titleBar);
        }

        private static bool IsWindowsTaskbar(IntPtr window) => ClassOf(window) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd";

        /// <summary>The nearest window in front of this one that can be seen, or none.</summary>
        internal static IntPtr Above(IntPtr window)
        {
            do window = GetWindow(window, 3); while (window != IntPtr.Zero && (!IsWindowVisible(window) || DesktopNative.IsCloaked(window)));   // GW_HWNDPREV
            return window;
        }

        internal static string ClassOf(IntPtr window)
        {
            var name = new StringBuilder(64);
            return GetClassName(window, name, name.Capacity) > 0 ? name.ToString() : "";
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);

        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(int first, int last, IntPtr module, WinEvent seen, int process, int thread, int flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll")] private static extern IntPtr GetAncestor(IntPtr window, uint which);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder name, int room);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    }
}
