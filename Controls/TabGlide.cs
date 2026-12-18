using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace KillerShell.Controls
{
    /// <summary>
    /// Tabs that move or close glide to their new places instead of jumping there. When the strip's list changes,
    /// every tab is still drawn where it was; once the strip has laid itself out again, each one starts from that
    /// spot and slides to its new one. The overflow menu, Ctrl+Shift+PgUp, closing a tab and a tab arriving from
    /// another pane all go through the list, so this one hook covers them.
    ///
    /// A tab being dragged within its strip is left alone: the drag moves its neighbors live and slides them
    /// itself (Shell/Tabs.cs). The glide's transform is a group, never a bare TranslateTransform, because the drag
    /// code (Tabs.cs, Shell/PaneDrag.cs) takes over any TranslateTransform it finds on a tab, and must replace this
    /// one instead of animating inside it.
    /// </summary>
    internal static class TabGlide
    {
        internal static void Follow(ItemsControl strip)
        {
            Dictionary<object, Point>? before = null;
            ((INotifyCollectionChanged)strip.Items).CollectionChanged += (_, change) =>
            {
                if (change.Action == NotifyCollectionChangedAction.Reset || !Glides || !strip.IsVisible || strip.IsMouseCaptureWithin) return;
                before ??= Places(strip);
                strip.LayoutUpdated -= Land;
                strip.LayoutUpdated += Land;
            };

            void Land(object? sender, EventArgs e)
            {
                strip.LayoutUpdated -= Land;
                var from = before;
                before = null;
                if (from == null) return;
                foreach (var item in strip.Items)
                {
                    if (strip.ItemContainerGenerator.ContainerFromItem(item) is not UIElement tab) continue;
                    if (!from.TryGetValue(item, out var was)) continue;   // a new tab has its own way in (Shell/Tabs.cs)
                    var now = LaidOut(strip, tab);
                    double dx = was.X - now.X, dy = was.Y - now.Y;
                    if (Math.Abs(dx) < 0.5 && Math.Abs(dy) < 0.5) continue;
                    Slide(tab, dx, dy);
                }
            }
        }

        /// <summary>Whether tabs glide at all: not with motion off, nor with fades only.</summary>
        private static bool Glides => Anim.Enabled && Anim.Travel > 0;

        // Where each tab is drawn now, part-way through a glide or a drag's shift included: that is where it starts from.
        private static Dictionary<object, Point> Places(ItemsControl strip)
        {
            var places = new Dictionary<object, Point>();
            foreach (var item in strip.Items)
                if (strip.ItemContainerGenerator.ContainerFromItem(item) is UIElement tab && tab.IsVisible)
                    places[item] = tab.TranslatePoint(new Point(), strip);
            return places;
        }

        // Where the tab is laid out, without whatever transform is still on it. A finished glide or drag sets the
        // transform back to null (Anim.EndSlide, Shell/Tabs.cs), so null means nothing is moving it.
        private static Point LaidOut(ItemsControl strip, UIElement tab)
        {
            var at = tab.TranslatePoint(new Point(), strip);
            var moved = tab.RenderTransform?.Value ?? Matrix.Identity;
            at.Offset(-moved.OffsetX, -moved.OffsetY);
            return at;
        }

        private static void Slide(UIElement tab, double dx, double dy)
        {
            var move = new TranslateTransform(dx, dy);
            var glide = new TransformGroup { Children = { move } };
            tab.RenderTransform = glide;
            var length = Anim.Length(Anim.FadeMs + 50);
            var ease = new CubicEase { EasingMode = EasingMode.EaseOut };
            var x = new DoubleAnimation(dx, 0, length) { EasingFunction = ease };
            x.Completed += (_, _) => Anim.EndSlide(tab, glide);
            move.BeginAnimation(TranslateTransform.XProperty, x);
            move.BeginAnimation(TranslateTransform.YProperty, new DoubleAnimation(dy, 0, length) { EasingFunction = ease });
        }
    }
}
