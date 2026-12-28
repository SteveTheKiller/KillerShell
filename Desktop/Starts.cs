using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// What was started and has no window yet. A second click on the same thing does nothing until its window appears, the start
    /// fails, or it has had its time, because some programs never open one. All of it runs on the bar's own thread.
    /// </summary>
    internal sealed class Starts
    {
        /// <summary>How long a program without a window counts as starting.</summary>
        internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(15);

        /// <summary>Windows can still be busy with the start itself then, as while its administrator prompt waits.</summary>
        internal static readonly TimeSpan Longest = TimeSpan.FromSeconds(60);

        private sealed class Start
        {
            internal string Key = "";
            internal Func<OpenWindow, bool> Opens = null!;
            internal HashSet<IntPtr> Before = [];
            internal TimeSpan Since;
            internal bool Launching = true, FromMenu;
            internal Action? Ended;
        }

        private readonly Func<TimeSpan> _clock;
        private readonly Action<Action> _away, _back;
        private readonly List<Start> _running = [];
        private HashSet<IntPtr> _open = [];
        private IntPtr _front;

        /// <param name="away">Runs a launch where it can take its time.</param>
        /// <param name="back">Brings its answer back to the bar's thread.</param>
        internal Starts(Func<TimeSpan> clock, Action<Action> away, Action<Action> back)
        {
            _clock = clock;
            _away = away;
            _back = back;
        }

        /// <summary>Something began to start or no longer does.</summary>
        internal event Action? Changed;

        internal bool Any => _running.Count > 0;
        internal bool FromMenu => _running.Any(start => start.FromMenu);
        internal bool Has(string key) => _running.Any(start => start.Key == key);

        /// <param name="opens">Whether a window is one this start could have opened.</param>
        /// <param name="again">Asked for on purpose, so it starts even while one is on its way.</param>
        /// <returns>False when it is starting already, and nothing was done.</returns>
        internal bool Begin(string key, Func<OpenWindow, bool> opens, Func<ShellOpenResult> launch, Action? failed = null, bool again = false, bool fromMenu = false, Action? ended = null)
        {
            if (Has(key))
            {
                if (!again) return false;
                End(_running.First(start => start.Key == key));
            }
            var start = new Start { Key = key, Opens = opens, Before = [.. _open], Since = _clock(), FromMenu = fromMenu, Ended = ended };
            _running.Add(start);
            Changed?.Invoke();
            _away(() =>
            {
                var result = launch();
                _back(() =>
                {
                    start.Launching = false;
                    if (result == ShellOpenResult.Opened) { Expire(); return; }
                    if (_running.Contains(start)) End(start);
                    if (result == ShellOpenResult.Failed) failed?.Invoke();
                });
            });
            return true;
        }

        /// <summary>The windows there are now. A new one ends the start it belongs to, and so does an older one that comes forward,
        /// which is how a program answers that opens no second window.</summary>
        internal void Look(IReadOnlyList<OpenWindow> windows, IntPtr front)
        {
            bool moved = front != _front;
            _front = front;
            _open = [.. windows.Select(window => window.Handle)];
            foreach (var start in _running.ToList())
                if (windows.Any(window => (!start.Before.Contains(window.Handle) || moved && window.Handle == front) && start.Opens(window))) End(start);
        }

        internal void Expire()
        {
            var now = _clock();
            foreach (var start in _running.Where(start => now - start.Since >= (start.Launching ? Longest : Patience)).ToList()) End(start);
        }

        private void End(Start start)
        {
            _running.Remove(start);
            start.Ended?.Invoke();
            Changed?.Invoke();
        }

        // The bar's own.

        private static Starts? _now;

        internal static Starts Now => _now ??= OfThisThread();

        private static Starts OfThisThread()
        {
            var ui = Dispatcher.CurrentDispatcher;
            var watch = Stopwatch.StartNew();
            var starts = new Starts(() => watch.Elapsed, DeskCommands.OffTheBeat, answer => ui.BeginInvoke(answer));
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
            timer.Tick += (_, _) => starts.Expire();
            starts.Changed += () => { if (starts.Any) timer.Start(); else timer.Stop(); };
            return starts;
        }

        /// <summary>For the tests, which bring their own clock.</summary>
        internal static void Use(Starts? starts) => _now = starts;

        /// <summary>A window of this program, by the name Windows has for it or by its file.</summary>
        internal static Func<OpenWindow, bool> WindowOf(TaskApp app)
            => window => window.App.Known && (window.App.Id == app.Id || app.Path.Length > 0 && string.Equals(window.App.Path, app.Path, StringComparison.OrdinalIgnoreCase));

        internal static string FileKey(string path) => "file " + path;

        /// <summary>A file, which can open in any program.</summary>
        internal static bool OpenFile(string path, Func<ShellOpenResult> launch, Action? failed = null, bool fromMenu = false, Action? ended = null)
            => Now.Begin(FileKey(path), _ => true, launch, failed, fromMenu: fromMenu, ended: ended);

        internal static string OwnKey(string arguments) => "own " + arguments;

        /// <summary>A new KillerShell window that shows something.</summary>
        internal static bool OpenOwn(string arguments, bool fromMenu = false, Action? ended = null)
            => Now.Begin(OwnKey(arguments),window => string.Equals(window.App.Path, typeof(App).Assembly.Location, StringComparison.OrdinalIgnoreCase),
                () => { BarMenu.Start("--new-window " + arguments); return ShellOpenResult.Opened; }, fromMenu: fromMenu, ended: ended);
    }

    /// <summary>The sign on a button or an icon whose program is starting: the family's running line at its foot, and Windows' pointer
    /// for work in the background over it. On 98SE it is the hourglass alone, as Windows 98 had it.</summary>
    public static class StartSign
    {
        public static readonly DependencyProperty IsOnProperty = DependencyProperty.RegisterAttached(
            "IsOn", typeof(bool), typeof(StartSign), new PropertyMetadata(false, (part, change) =>
            {
                if (part is not FrameworkElement element) return;
                if ((bool)change.NewValue) element.Cursor = ThemeManager.Current == Theme.SE98 ? Cursors.Wait : Cursors.AppStarting;
                else element.ClearValue(FrameworkElement.CursorProperty);
            }));

        public static bool GetIsOn(DependencyObject element) => (bool)element.GetValue(IsOnProperty);
        public static void SetIsOn(DependencyObject element, bool value) => element.SetValue(IsOnProperty, value);
    }
}
