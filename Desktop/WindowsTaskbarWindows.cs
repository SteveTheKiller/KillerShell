using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The Windows taskbar's own windows, one for each monitor. Hidden, they stay so until Windows shows them again,
    /// which it does when auto-hide changes. Start, quick settings and the notifications open without them.
    /// </summary>
    internal static class WindowsTaskbarWindows
    {
        private const int Hidden = 0, ShownAsItWas = 8;   // SW_HIDE, SW_SHOWNA

        private static readonly object Turn = new();
        private static bool _away;
        private static int _lent;

        /// <summary>Takes them off the monitors that have a bar of ours, or puts them all back.</summary>
        internal static void Away(bool away)
        {
            lock (Turn)
            {
                _away = away;
                if (away) Arrange();
                else foreach (var taskbar in All()) Show(taskbar, true);
            }
        }

        /// <summary>From the bar, whenever Windows shows one or another window comes to the front.</summary>
        internal static void LookAgain()
        {
            lock (Turn)
                if (_away && App.GetSetting(WindowsTaskbar.Gone) == "1") Arrange();
        }

        internal static void LetGo()
        {
            lock (Turn)
                if (_away) Away(false);
        }

        /// <summary>Puts them back for as long as the returned object lives, for what only they can open.</summary>
        internal static IDisposable Lend()
        {
            lock (Turn)
            {
                _lent++;
                if (_away) Show(WindowsTaskbar.Tray(), true);
            }
            return new Loan();
        }

        private sealed class Loan : IDisposable
        {
            public void Dispose()
            {
                lock (Turn) _lent--;
                LookAgain();
            }
        }

        private static void Arrange()
        {
            if (_lent > 0) return;
            var screens = DesktopNative.Screens();
            var ours = BarScreens.Pick(screens, App.GetSetting(BarScreens.Setting));
            DesktopNative.Rect[] places = [.. screens.Select(screen => screen.Bounds)];
            IntPtr main = WindowsTaskbar.Tray();
            foreach (var taskbar in All())
            {
                int at = taskbar == main ? screens.ToList().FindIndex(screen => screen.IsMain) : ScreenOf(DesktopNative.BoundsOf(taskbar), places);
                Show(taskbar, at < 0 || ours.All(screen => screen.Id != screens[at].Id));
            }
        }

        /// <summary>Which of these screens a taskbar is on, or -1. On auto-hide it lies mostly past its screen's edge, so the
        /// one it barely touches is its own, and the one that holds most of it is only next door.</summary>
        internal static int ScreenOf(DesktopNative.Rect taskbar, IReadOnlyList<DesktopNative.Rect> screens)
        {
            int found = -1;
            long least = long.MaxValue;
            for (int i = 0; i < screens.Count; i++)
            {
                long wide = Math.Min(taskbar.Right, screens[i].Right) - Math.Max(taskbar.Left, screens[i].Left);
                long high = Math.Min(taskbar.Bottom, screens[i].Bottom) - Math.Max(taskbar.Top, screens[i].Top);
                if (wide <= 0 || high <= 0 || wide * high >= least) continue;
                least = wide * high;
                found = i;
            }
            return found;
        }

        private static void Show(IntPtr taskbar, bool shown)
        {
            // Without waiting, because Explorer may be busy.
            if (taskbar != IntPtr.Zero && IsWindowVisible(taskbar) != shown) ShowWindowAsync(taskbar, shown ? ShownAsItWas : Hidden);
        }

        private static List<IntPtr> All()
        {
            var all = new List<IntPtr>();
            if (WindowsTaskbar.Tray() is var main && main != IntPtr.Zero) all.Add(main);
            for (var next = IntPtr.Zero; (next = FindWindowEx(IntPtr.Zero, next, "Shell_SecondaryTrayWnd", null)) != IntPtr.Zero;) all.Add(next);
            return all;
        }

        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindowAsync(IntPtr window, int how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    }
}
