using System;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Tells a page that works all the time whether anybody can see it, and calls it once somebody can again. Nobody can while
    /// its window is minimized, closed to the tray or fully covered, or while the PC is locked or the screen is off
    /// (WindowSight.cs).
    /// </summary>
    internal sealed class SeenWatch
    {
        /// <summary>A test can stand in for what Windows says about a window.</summary>
        internal static Func<IntPtr, bool> CanBeSeen { get; set; } = WindowSight.CanBeSeen;

        private readonly FrameworkElement _page;
        private readonly Action _seenAgain;
        private Window? _window;
        private bool _unseen;

        // Windows doesn't tell when a covered window is free again, so that is looked at. A minimized or hidden one tells.
        private readonly DispatcherTimer _look = new(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(500) };

        internal SeenWatch(FrameworkElement page, Action seenAgain)
        {
            _page = page;
            _seenAgain = seenAgain;
            _look.Tick += (_, _) => Look();
            page.Loaded += (_, _) => Follow(Window.GetWindow(page));
            page.Unloaded += (_, _) => { Follow(null); _unseen = false; _look.Stop(); };
            page.IsVisibleChanged += (_, _) => Look();
        }

        /// <summary>Asked before each piece of work. After a no, the page is called as soon as it can be seen.</summary>
        internal bool Seen()
        {
            // A page without a window is being measured or drawn by somebody.
            if (PresentationSource.FromVisual(_page) is not HwndSource source) return true;
            bool away = !_page.IsVisible || _window is { WindowState: WindowState.Minimized };
            _unseen = away || !CanBeSeen(source.Handle);
            _look.IsEnabled = _unseen && !away;
            return !_unseen;
        }

        private void Look()
        {
            if (_unseen && Seen()) _seenAgain();
        }

        private void Follow(Window? window)
        {
            if (_window != null) { _window.StateChanged -= OnChanged; _window.Activated -= OnChanged; }
            _window = window;
            if (_window != null) { _window.StateChanged += OnChanged; _window.Activated += OnChanged; }
        }

        private void OnChanged(object? sender, EventArgs e) => Look();
    }
}
