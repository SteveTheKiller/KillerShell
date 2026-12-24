using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;

namespace KillerShell.Controls
{
    /// <summary>A frame in the accent color around the setting that Settings' search went to. It goes away by itself.</summary>
    internal sealed class SpotMark : Adorner
    {
        private static SpotMark? _now;
        private readonly DispatcherTimer _end = new() { Interval = TimeSpan.FromSeconds(1.6) };

        /// <summary>What is around its place, for a test. Null while there is none.</summary>
        internal static UIElement? Around => _now?.AdornedElement;

        private SpotMark(UIElement spot) : base(spot)
        {
            IsHitTestVisible = false;
            _end.Tick += (_, _) =>
            {
                _end.Stop();
                if (!Anim.Enabled) { Remove(); return; }
                var fade = new DoubleAnimation(0, Anim.Length(300));
                fade.Completed += (_, _) => Remove();
                BeginAnimation(OpacityProperty, fade);
            };
        }

        /// <summary>The whole row a setting's words are in, with its control.</summary>
        internal static FrameworkElement RowOf(FrameworkElement setting)
        {
            for (var at = setting; at != null; at = at.Parent as FrameworkElement)
                if (at is ButtonBase or Tools.PcRow) return at;
            return setting is TextBlock { Parent: Grid { ColumnDefinitions.Count: > 1, RowDefinitions.Count: 0 } or DockPanel } text ? (FrameworkElement)text.Parent : setting;
        }

        internal static void Show(FrameworkElement spot)
        {
            _now?.Remove();
            // The page may have to lay itself out before there is a place to mark.
            spot.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                if (AdornerLayer.GetAdornerLayer(spot) is not { } layer) return;
                _now?.Remove();
                _now = new SpotMark(spot);
                layer.Add(_now);
                _now._end.Start();
            }));
        }

        private void Remove()
        {
            _end.Stop();
            (Parent as AdornerLayer)?.Remove(this);
            if (_now == this) _now = null;
        }

        protected override void OnRender(DrawingContext drawing)
        {
            if (TryFindResource("PrimaryBrush") is not Brush accent) return;
            var around = new Rect(AdornedElement.RenderSize);
            around.Inflate(4.5, 1.5);
            drawing.PushOpacity(0.14);
            drawing.DrawRoundedRectangle(accent, null, around, 4, 4);
            drawing.Pop();
            drawing.DrawRoundedRectangle(null, new Pen(accent, 1), around, 4, 4);
        }
    }
}
