using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace KillerShell.Tools
{
    /// <summary>Rows of settings beside each other in columns of the same width. Only what stands beside something tall is as
    /// tall as it, where a UniformGrid would make every row so.</summary>
    internal sealed class EvenColumns : Panel
    {
        private const double Between = 16;
        private int _columns = 1;

        internal int Columns
        {
            get => _columns;
            set
            {
                if (_columns == value) return;
                _columns = value;
                InvalidateMeasure();
            }
        }

        private UIElement[] Shown => [.. InternalChildren.Cast<UIElement>().Where(child => child.Visibility != Visibility.Collapsed)];

        private double Wide(double room) => Math.Max(0, (room - (_columns - 1) * Between) / _columns);

        protected override Size MeasureOverride(Size room)
        {
            var shown = Shown;
            foreach (var child in shown) child.Measure(new Size(double.IsInfinity(room.Width) ? room.Width : Wide(room.Width), double.PositiveInfinity));
            double wide = double.IsInfinity(room.Width) ? shown.Select(child => child.DesiredSize.Width).DefaultIfEmpty(0).Max() * _columns + (_columns - 1) * Between : room.Width;
            double high = 0;
            for (int first = 0; first < shown.Length; first += _columns) high += High(shown, first);
            return new Size(wide, high);
        }

        protected override Size ArrangeOverride(Size room)
        {
            var shown = Shown;
            double wide = Wide(room.Width), top = 0;
            for (int first = 0; first < shown.Length; first += _columns)
            {
                double high = High(shown, first);
                for (int at = first; at < Math.Min(shown.Length, first + _columns); at++)
                    shown[at].Arrange(new Rect((at - first) * (wide + Between), top, wide, high));
                top += high;
            }
            return room;
        }

        private double High(UIElement[] shown, int first) => shown.Skip(first).Take(_columns).Max(child => child.DesiredSize.Height);
    }
}
