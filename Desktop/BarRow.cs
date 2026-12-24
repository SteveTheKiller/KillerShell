using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>The bar's parts side by side in the order chosen, the apps' buttons taking what the others leave. The
    /// children are in that order too, so Tab, the arrows and Narrator go along the bar the way it looks. For a dock it
    /// says how long the bar has to be.</summary>
    internal sealed class BarRow(TaskStrip tasks) : Panel
    {
        private bool _upright;
        private double _asked;

        /// <summary>The longest a dock may get, or no number for a bar that fills its edge.</summary>
        internal double Most { private get; set; } = double.NaN;

        /// <summary>How long a dock has to be for everything on it. Known once it is measured.</summary>
        internal double Wanted { get; private set; }

        /// <summary>A dock needs another length, as when the clock's text gets wider.</summary>
        internal event Action? Wants;

        internal void Put(IEnumerable<UIElement> parts, bool upright)
        {
            _upright = upright;
            InvalidateMeasure();
            if (parts.SequenceEqual(Children.Cast<UIElement>())) return;
            Children.Clear();
            foreach (var part in parts) Children.Add(part);
        }

        private double Along(Size size) => _upright ? size.Height : size.Width;

        private Size Sized(double along, Size across) => _upright ? new Size(across.Width, along) : new Size(along, across.Height);

        protected override Size MeasureOverride(Size available)
        {
            double used = 0, have = Along(available);
            bool dock = !double.IsNaN(Most);
            foreach (UIElement part in InternalChildren)
            {
                if (part == tasks) continue;
                // A clock takes at most a third of a level bar, which keeps the room for the apps and the tray. It shrinks to fit.
                part.Measure(Sized(part is BarClock && !_upright ? (dock ? Most : have) / 3 : double.PositiveInfinity, available));
                used += Along(part.DesiredSize);
            }
            tasks.Room = Math.Max(0, (dock ? Most : have) - used);
            tasks.Measure(Sized(Math.Max(0, have - used), available));
            Wanted = dock ? Math.Min(Most, used + tasks.Natural) : have;
            return Sized(double.IsInfinity(have) ? Wanted : have, new Size());
        }

        protected override Size ArrangeOverride(Size final)
        {
            double rest = Along(final) - InternalChildren.Cast<UIElement>().Where(part => part != tasks).Sum(part => Along(part.DesiredSize)), start = 0;
            foreach (UIElement part in InternalChildren)
            {
                double length = part == tasks ? Math.Max(0, rest) : Along(part.DesiredSize);
                part.Arrange(_upright ? new Rect(0, start, final.Width, length) : new Rect(start, 0, length, final.Height));
                start += length;
            }
            if (!double.IsNaN(Most) && Math.Abs(Wanted - _asked) > 0.5)
            {
                _asked = Wanted;
                Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => Wants?.Invoke()));
            }
            return final;
        }
    }
}
