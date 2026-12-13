using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The Windows taskbar's own windows, one for each monitor. Hidden, they stay so until Windows shows them again,
    /// which it does when auto-hide changes. Start, quick settings and the notifications open without them.
    /// </summary>
    /// <remarks>
    /// They are see-through while they come, go or are lent out, so nobody sees one move. Never for longer: it stays with
    /// the window when this process is killed, and Windows would bring back a taskbar that nobody can see.
    /// </remarks>
    internal static class WindowsTaskbarWindows
    {
        private const int Hidden = 0, ShownAsItWas = 8;   // SW_HIDE, SW_SHOWNA

        private static readonly object Turn = new();
        private static bool _away;
        private static int _lent;

        /// <summary>Takes them off the monitors that have a bar of ours, or puts them all back. Not from the bar's own thread:
        /// what is seen of them is Explorer's to change, and the bar must not stop with it.</summary>
        internal static void Look(TaskbarView view)
        {
            List<IntPtr> staying = [], going = [];
            lock (Turn)
            {
                if (view != TaskbarView.Clear) _away = view == TaskbarView.Gone;
                if (view == TaskbarView.Gone)
                {
                    foreach (var (taskbar, stays) in Places()) (stays ? staying : going).Add(taskbar);
                    if (_lent == 0) Arrange();
                }
                else (view == TaskbarView.Clear ? going : staying).AddRange(All());
                if (view == TaskbarView.Back) foreach (var taskbar in staying) Show(taskbar, true);
            }
            if (view == TaskbarView.Clear) foreach (var taskbar in going) SeeThrough(taskbar);
            else
            {
                SolidOnceStill(staying, shown: true);
                SolidOnceStill(going, shown: false);
            }
        }

        private static void SolidOnceStill(List<IntPtr> taskbars, bool shown)
        {
            if (!taskbars.Any(IsSeeThrough)) return;
            WaitUntilStill(taskbars, shown);
            lock (Turn)
                foreach (var taskbar in taskbars)
                    if (shown || _lent == 0 || taskbar != WindowsTaskbar.Tray()) Solid(taskbar);   // one that is lent out waits for its return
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
                if (!_away) return;
            Look(TaskbarView.Back);
        }

        /// <summary>Has the main one there, see-through, for as long as the returned object lives, for what only it can open.</summary>
        internal static Loan Lend()
        {
            lock (Turn)
            {
                _lent++;
                if (_away)
                {
                    SeeThrough(WindowsTaskbar.Tray());
                    Show(WindowsTaskbar.Tray(), true);
                }
            }
            return new Loan();
        }

        internal sealed class Loan : IDisposable
        {
            /// <summary>For when the user has to work in it directly.</summary>
            internal void Reveal() => Solid(WindowsTaskbar.Tray());

            public void Dispose()
            {
                bool away;
                lock (Turn) { _lent--; away = _away; }
                LookAgain();
                SolidOnceStill([WindowsTaskbar.Tray()], shown: !away);
            }
        }

        private static void Arrange()
        {
            if (_lent > 0) return;
            foreach (var (taskbar, stays) in Places()) Show(taskbar, stays);
        }

        /// <summary>Every taskbar, and whether it stays because its monitor has no bar of ours.</summary>
        private static List<(IntPtr Taskbar, bool Stays)> Places()
        {
            var found = new List<(IntPtr, bool)>();
            var screens = DesktopNative.Screens();
            var ours = BarScreens.Pick(screens, App.GetSetting(BarScreens.Setting));
            DesktopNative.Rect[] places = [.. screens.Select(screen => screen.Bounds)];
            IntPtr main = WindowsTaskbar.Tray();
            foreach (var taskbar in All())
            {
                int at = taskbar == main ? screens.ToList().FindIndex(screen => screen.IsMain) : ScreenOf(DesktopNative.BoundsOf(taskbar), places);
                found.Add((taskbar, at < 0 || ours.All(screen => screen.Id != screens[at].Id)));
            }
            return found;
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

        /// <summary>Until they are all shown, or all hidden, and have stopped moving, or a second has gone by.</summary>
        private static void WaitUntilStill(List<IntPtr> taskbars, bool shown)
        {
            DesktopNative.Rect[] last = [];
            for (int tries = 0, still = 0; tries < 20 && still < 4; tries++)
            {
                DesktopNative.Rect[] now = [.. taskbars.Select(DesktopNative.BoundsOf)];
                still = taskbars.All(taskbar => IsWindowVisible(taskbar) == shown) && now.SequenceEqual(last) ? still + 1 : 0;
                last = now;
                Thread.Sleep(50);
            }
        }

        private const long Layered = 0x80000;   // WS_EX_LAYERED
        private const int ByAlpha = 2;          // LWA_ALPHA

        /// <summary>One that another program made see-through its own way is left as it is.</summary>
        private static void SeeThrough(IntPtr taskbar)
        {
            if (taskbar == IntPtr.Zero || (DesktopNative.ExtendedStyle(taskbar) & Layered) != 0) return;
            DesktopNative.AddExtendedStyle(taskbar, Layered);
            SetLayeredWindowAttributes(taskbar, 0, 0, ByAlpha);
        }

        private static bool IsSeeThrough(IntPtr taskbar)
            => (DesktopNative.ExtendedStyle(taskbar) & Layered) != 0
                && GetLayeredWindowAttributes(taskbar, out _, out byte alpha, out int how) && (how & ByAlpha) != 0 && alpha == 0;

        private static void Solid(IntPtr taskbar)
        {
            if (!IsSeeThrough(taskbar)) return;
            SetLayeredWindowAttributes(taskbar, 0, 255, ByAlpha);
            DesktopNative.RemoveExtendedStyle(taskbar, Layered);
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
        [DllImport("user32.dll")] private static extern bool SetLayeredWindowAttributes(IntPtr window, int color, byte alpha, int how);
        [DllImport("user32.dll")] private static extern bool GetLayeredWindowAttributes(IntPtr window, out int color, out byte alpha, out int how);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
    }
}
