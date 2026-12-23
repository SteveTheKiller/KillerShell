#nullable enable
using System;
using System.Runtime.CompilerServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Keeps tooltips shut while the view they belong to scrolls. A tooltip is a window of its own, and opening or
    /// resizing one makes the app wait until the whole screen is drawn. Without this, tiles that slide past a resting
    /// pointer open one after another, and that wait was up to half of the time the icon view took to scroll.
    ///
    /// <see cref="Register"/> runs once at startup (App.OnStartup) and covers every ScrollViewer in the app.
    /// </summary>
    public static class ScrollTips
    {
        // Shorter than the time the pointer has to rest before a tip opens, so a view that stops shows its tip as usual.
        private static readonly TimeSpan Rest = TimeSpan.FromMilliseconds(250);

        // The timer of a view runs while the view moves.
        private static readonly ConditionalWeakTable<ScrollViewer, DispatcherTimer> Moving = new();

        [ThreadStatic] private static DependencyObject? _asking;
        [ThreadStatic] private static ToolTip? _open;
        [ThreadStatic] private static DependencyObject? _owner;

        private static bool _registered;

        public static void Register()
        {
            if (_registered) return;
            _registered = true;
            // The wheel closes an open tip before the view is laid out again, or the tip is resized for the next tile first.
            EventManager.RegisterClassHandler(typeof(ScrollViewer), UIElement.PreviewMouseWheelEvent,
                new MouseWheelEventHandler((sender, _) => CloseIn((ScrollViewer)sender)), true);
            EventManager.RegisterClassHandler(typeof(ScrollViewer), ScrollViewer.ScrollChangedEvent, new ScrollChangedEventHandler(OnScrolled), true);
            EventManager.RegisterClassHandler(typeof(FrameworkElement), ToolTipService.ToolTipOpeningEvent, new ToolTipEventHandler(OnOpening));
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.OpenedEvent, new RoutedEventHandler(OnOpened));
            EventManager.RegisterClassHandler(typeof(ToolTip), ToolTip.ClosedEvent, new RoutedEventHandler(OnClosed));
        }

        private static void OnScrolled(object sender, ScrollChangedEventArgs e)
        {
            // The event also passes the views around the one that scrolled, and comes when only the size changed.
            if (!ReferenceEquals(sender, e.OriginalSource) || (e.VerticalChange == 0 && e.HorizontalChange == 0)) return;
            var view = (ScrollViewer)sender;
            var timer = Moving.GetValue(view, NewTimer);
            timer.Stop();
            timer.Start();
            CloseIn(view);
        }

        private static void CloseIn(ScrollViewer view)
        {
            if (_open is { } tip && IsInside(_owner, view)) tip.IsOpen = false;
        }

        // Background runs after input, so wheel notches that wait behind a slow frame keep the view moving.
        private static DispatcherTimer NewTimer(ScrollViewer view)
        {
            var timer = new DispatcherTimer(DispatcherPriority.Background, view.Dispatcher) { Interval = Rest };
            timer.Tick += (sender, _) => ((DispatcherTimer)sender!).Stop();
            return timer;
        }

        private static void OnOpening(object sender, ToolTipEventArgs e)
        {
            _asking = sender as DependencyObject;
            for (var at = _asking; at != null; at = Above(at))
                if (at is ScrollViewer view && Moving.TryGetValue(view, out var timer) && timer.IsEnabled) { e.Handled = true; return; }
        }

        private static void OnOpened(object sender, RoutedEventArgs e)
        {
            _open = (ToolTip)sender;
            _owner = _open.PlacementTarget ?? _asking;
        }

        private static void OnClosed(object sender, RoutedEventArgs e)
        {
            if (ReferenceEquals(_open, sender)) _open = null;
        }

        private static bool IsInside(DependencyObject? element, ScrollViewer view)
        {
            for (var at = element; at != null; at = Above(at))
                if (ReferenceEquals(at, view)) return true;
            return false;
        }

        private static DependencyObject? Above(DependencyObject at) =>
            (at is Visual or System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(at) : null) ?? LogicalTreeHelper.GetParent(at);
    }
}
