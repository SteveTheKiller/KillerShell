using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Desktop
{
    /// <summary>Clear is there with nothing of it to see, Gone is off the screen, and Back is how Windows has it.</summary>
    internal enum TaskbarView { Clear, Gone, Back }

    /// <summary>
    /// Takes the Windows taskbar off the screen while the KillerShell one is in use, and puts it back. It also goes on
    /// auto-hide, which is what gives its room to the windows. What it was is saved before anything changes, so any
    /// KillerShell process can put it back after the one that hid it has crashed.
    /// </summary>
    /// <remarks>
    /// Windows writes this setting down only when Explorer closes cleanly. After a restore, an Explorer
    /// that crashes can come back hidden, so the record stays until a later start has looked once more.
    /// </remarks>
    internal sealed class WindowsTaskbar
    {
        /// <summary>"1" when the user asked for the Windows taskbar to hide.</summary>
        internal const string Setting = "TaskbarHidesWindows";

        /// <summary>"hidden:state" while it is hidden, "restored:state:explorer" once it is back.</summary>
        internal const string Record = "WindowsTaskbar";

        /// <summary>"1" while it is off the screen, which says nothing about auto-hide: the user may have had that on.</summary>
        internal const string Gone = "WindowsTaskbarGone";

        private const int AutoHide = 1;

        private readonly Func<int?> _state;       // null while Explorer isn't running
        private readonly Action<int> _set;
        private readonly Func<long> _explorer;    // a different number for every Explorer
        private readonly Func<string, string?> _read;
        private readonly Action<string, string> _write;
        private readonly Action<TaskbarView> _look;
        private readonly int _wait;

        internal WindowsTaskbar(Func<int?> state, Action<int> set, Func<long> explorer,
            Func<string, string?> read, Action<string, string> write, Action<TaskbarView> look, int waitMilliseconds = 2000)
        {
            _state = state; _set = set; _explorer = explorer; _read = read; _write = write; _look = look; _wait = waitMilliseconds;
        }

        internal void Hide()
        {
            if (_state() is not int now) return;
            if (_read(Gone) != "1") _write(Gone, "1");
            bool kept = _read(Gone) == "1";
            if (kept && (now & AutoHide) == 0) _look(TaskbarView.Clear);   // Windows shows it and slides it out when this changes
            Tuck(now);
            if (kept) _look(TaskbarView.Gone);
        }

        private void Tuck(int now)
        {
            var (kind, original, explorer) = Saved();
            bool leftover = kind == "restored" && explorer != _explorer();   // hidden by us, brought back by a crash
            if (kind != "hidden" && !leftover)
            {
                if ((now & AutoHide) != 0) { Forget(); return; }             // the user's own choice
                original = now;
            }
            string record = "hidden:" + original.ToString(CultureInfo.InvariantCulture);
            if (_read(Record) != record) _write(Record, record);   // a write wakes the bar, which calls this again
            if (_read(Record) == record && (now & AutoHide) == 0) _set(now | AutoHide);
        }

        /// <summary>True when there is nothing left to put back.</summary>
        internal bool Restore()
        {
            bool gone = !string.IsNullOrEmpty(_read(Gone));
            if (gone) _look(TaskbarView.Clear);
            bool restored = Untuck();   // while there is nothing to see, so it comes back already in its place
            if (gone)
            {
                _write(Gone, "restoring");   // not "1", or a bar that is still running takes it away again
                _look(TaskbarView.Back);
                _write(Gone, "");            // only once it is solid, so a kill in between is finished later
            }
            return restored;
        }

        private bool Untuck()
        {
            var (kind, original, explorer) = Saved();
            if (kind == "") return true;
            if (_state() is not int now) return false;
            if (kind == "hidden")
            {
                if (!Put(original)) return false;
                _write(Record, string.Format(CultureInfo.InvariantCulture, "restored:{0}:{1}", original, _explorer()));
                return true;
            }
            if (explorer == _explorer()) return true;
            if ((now & AutoHide) != 0 && !Put(original)) return false;
            Forget();
            return true;
        }

        /// <summary>For --restore-taskbar, which has to work even when the record is gone.</summary>
        internal bool ShowAnyway()
        {
            bool restored = Restore() && _state() is int now && ((now & AutoHide) == 0 || Put(now & ~AutoHide));
            _look(TaskbarView.Back);
            return restored;
        }

        private bool Put(int state)
        {
            _set(state);
            var waited = Stopwatch.StartNew();
            while (_state() is not int now || (now & AutoHide) != (state & AutoHide))
            {
                if (waited.ElapsedMilliseconds >= _wait) return false;
                Thread.Sleep(20);
            }
            return true;
        }

        private void Forget() { if (!string.IsNullOrEmpty(_read(Record))) _write(Record, ""); }

        private (string Kind, int State, long Explorer) Saved()
        {
            string[] parts = (_read(Record) ?? "").Split(':');
            if (parts.Length >= 2 && int.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out int state))
            {
                if (parts[0] == "hidden" && parts.Length == 2) return ("hidden", state, 0);
                if (parts[0] == "restored" && parts.Length == 3
                    && long.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out long explorer)) return ("restored", state, explorer);
            }
            return ("", 0, 0);
        }

        /// <summary>Whether it should be hidden now: asked for, and a bar of ours is on the main monitor, where it
        /// sits. Without one, hiding it would leave that monitor with no taskbar in view.</summary>
        internal static bool Wanted(string? setting, IReadOnlyList<DesktopNative.Screen> connected, string? chosen)
            => setting == "1" && BarScreens.Pick(connected, chosen).Any(screen => screen.IsMain);

        // The real one.

        private static WindowsTaskbar Real() => new(StateNow, state => Ask(10, state), ExplorerNow, App.GetSetting, App.SetSetting, WindowsTaskbarWindows.Look);

        /// <summary>From the running bar: hides the Windows taskbar or puts it back, as the setting says.</summary>
        internal static void Follow()
        {
            // An Explorer that is starting shows its desktop seconds before it answers about its taskbar, so the desktop goes
            // first, and has a turn of its own that nobody waiting for that answer is holding.
            AloneWithDesktop(() =>
            {
                if (_leaving) return true;
                if (Desks.Cover) WindowsDesktop.Real.Hide();
                else WindowsDesktop.Real.Restore();
                return true;
            });
            Alone(() =>
            {
                if (_leaving) return true;
                if (Wanted(App.GetSetting(Setting), DesktopNative.Screens(), App.GetSetting(BarScreens.Setting))) Real().Hide();
                else
                {
                    Real().Restore();
                    WindowsTaskbarWindows.LetGo();   // --restore-taskbar may have put it back, and this bar taken it away once more
                }
                return true;
            });
        }

        private static volatile bool _leaving;   // looked at only once it is this process's turn

        /// <summary>The last thing a keeper or bar does. This process won't hide it again.</summary>
        internal static bool PutBack()
        {
            _leaving = true;
            return Alone(RestoreBoth);
        }

        private static bool RestoreBoth() => AloneWithDesktop(WindowsDesktop.Real.Restore) & Real().Restore();   // both, whatever the first one says

        /// <summary>From an ordinary start, or after everything was asked to stop: puts back what a crash left
        /// hidden, unless a keeper or bar is running and still wants it so.</summary>
        internal static bool PutBackIfNobodyElseWill()
            => (string.IsNullOrEmpty(App.GetSetting(Record)) && string.IsNullOrEmpty(App.GetSetting(Gone)) && !WindowsDesktop.Real.IsHidden) || Alone(() => DesktopSession.IsRunning() || RestoreBoth());

        /// <summary>For as long as a KillerShell window is open: puts back what a keeper and bar that were ended left hidden.
        /// The wait comes first each time, for one that is starting beside this or replacing another.</summary>
        internal static void KeepPuttingBack()
            => new Thread(() =>
            {
                while (true)
                {
                    Thread.Sleep(10000);
                    PutBackIfNobodyElseWill();
                    DesktopSession.WaitForOneToEnd();
                }
            }) { IsBackground = true, Name = "Windows taskbar watch" }.Start();

        /// <summary>By hand. The settings go off too, or a running bar would hide them again.</summary>
        internal static bool PutBackByHand()
        {
            if (App.GetSetting(Setting) == "1") App.SetSetting(Setting, "0");
            if (App.GetSetting(Desks.Setting) == "1") App.SetSetting(Desks.Setting, "0");
            return Alone(() => AloneWithDesktop(WindowsDesktop.Real.Restore) & Real().ShowAnyway());
        }

        private static bool Alone(Func<bool> work) => Alone(DesktopSession.WindowsTaskbarLock(), work);

        /// <summary>Asked for while holding the taskbar's turn, and never the other way around, so the two can't wait for each other.</summary>
        private static bool AloneWithDesktop(Func<bool> work) => Alone(DesktopSession.WindowsDesktopLock(), work);

        private static bool Alone(System.Threading.Mutex mutex, Func<bool> work)
        {
            using var turn = mutex;
            if (!DesktopStart.Acquire(turn, 10000)) return false;
            try { return work(); }
            finally { turn.ReleaseMutex(); }
        }

        private static int? StateNow() => Tray() == IntPtr.Zero ? null : Ask(4, 0);

        private static long ExplorerNow()
        {
            GetWindowThreadProcessId(Tray(), out int id);
            try
            {
                using var process = Process.GetProcessById(id);
                return process.StartTime.ToUniversalTime().Ticks;
            }
            catch (Exception error) when (error is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return id; }
        }

        private static int Ask(int message, int state)
        {
            var data = new DesktopNative.AppBarData { Size = Marshal.SizeOf(typeof(DesktopNative.AppBarData)), Window = Tray(), Parameter = new IntPtr(state) };
            return DesktopNative.SHAppBarMessage(message, ref data).ToInt32();
        }

        internal static IntPtr Tray() => FindWindow("Shell_TrayWnd", null);

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindow(string className, string? title);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
    }
}
