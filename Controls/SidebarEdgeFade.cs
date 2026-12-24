using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell.Controls
{
    // The fade of Killendar's and KillerShot's sidebars. Masks only visible content and follows the live theme.
    internal static class SidebarEdgeFade
    {
        /// <summary>How far in from an edge the content is less than whole.</summary>
        internal const double Reach = 28;

        private static readonly DependencyProperty StrengthProperty =
            DependencyProperty.RegisterAttached("Strength", typeof(double), typeof(SidebarEdgeFade),
                new PropertyMetadata(1d, (sender, _) => Update((FrameworkElement)sender)));

        internal static void Attach(FrameworkElement host)
        {
            host.SetResourceReference(StrengthProperty, "EdgeFadeOpacity");
            host.Loaded += (_, _) => Update(host);
            host.SizeChanged += (_, _) => Update(host);
            host.IsVisibleChanged += (_, _) => Update(host);
            host.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler((_, args) =>
                {
                    if (ReferenceEquals(args.OriginalSource, Resolve(host).Scroll)) Update(host);
                }));
        }

        // The scroll viewer and its viewport are found once per host and kept; a template swap or a
        // detached tree sends the next update back to the walk.
        private sealed class Parts
        {
            public ScrollViewer? Scroll;
            public ScrollContentPresenter? Viewport;
            public (bool, bool, double, double)? MaskKey;
            public Brush? Mask;
        }

        private static readonly DependencyProperty PartsProperty =
            DependencyProperty.RegisterAttached("Parts", typeof(Parts), typeof(SidebarEdgeFade));

        private static Parts Resolve(FrameworkElement host)
        {
            var parts = (Parts?)host.GetValue(PartsProperty);
            if (parts == null) host.SetValue(PartsProperty, parts = new Parts());
            if (parts.Scroll != null && parts.Viewport != null
                && ReferenceEquals(parts.Scroll.Template?.FindName("PART_ScrollContentPresenter", parts.Scroll), parts.Viewport)
                && (ReferenceEquals(parts.Scroll, host) || parts.Scroll.IsDescendantOf(host)))
                return parts;
            parts.Scroll = host as ScrollViewer ?? Find<ScrollViewer>(host);
            parts.Viewport = parts.Scroll?.Template?.FindName("PART_ScrollContentPresenter", parts.Scroll) as ScrollContentPresenter;
            parts.MaskKey = null;
            parts.Mask = null;
            return parts;
        }

        private static void Update(FrameworkElement host)
        {
            var parts = Resolve(host);
            var scroll = parts.Scroll;
            var viewport = parts.Viewport;
            if (scroll == null || viewport == null) return;
            double strength = host.GetValue(StrengthProperty) is double asked ? Math.Max(0, Math.Min(1, asked)) : 0;
            bool top = scroll.VerticalOffset > 0.5;
            bool bottom = scroll.ScrollableHeight - scroll.VerticalOffset > 0.5;
            double height = viewport.ActualHeight;
            if (strength <= 0 || height <= 0 || (!top && !bottom))
            {
                viewport.OpacityMask = null;
                parts.MaskKey = null;
                parts.Mask = null;
                return;
            }
            var key = (top, bottom, height, strength);
            if (parts.MaskKey == key && ReferenceEquals(viewport.OpacityMask, parts.Mask)) return;

            // Relative brush bounds include off-screen rows. Absolute coordinates keep the
            // gradient on the viewport while leaving the sibling scrollbars untouched.
            double edge = Math.Min(0.45, Reach / height);
            var faded = Color.FromArgb((byte)Math.Round(255 * (1 - strength)), 0, 0, 0);
            var mask = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = KillerShell.Services.GradientPoint.Px(0, 0),
                EndPoint = KillerShell.Services.GradientPoint.Px(0, height)
            };
            mask.GradientStops.Add(new GradientStop(top ? faded : Colors.Black, 0));
            mask.GradientStops.Add(new GradientStop(Colors.Black, edge));
            mask.GradientStops.Add(new GradientStop(Colors.Black, 1 - edge));
            mask.GradientStops.Add(new GradientStop(bottom ? faded : Colors.Black, 1));
            mask.Freeze();
            parts.MaskKey = key;
            parts.Mask = mask;
            viewport.OpacityMask = mask;
        }

        private static T? Find<T>(DependencyObject root) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                if (child is T found) return found;
                if (Find<T>(child) is T nested) return nested;
            }
            return null;
        }
    }
}
