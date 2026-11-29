using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

// Resizing the Performance Monitor's panels: the fifth part of PerformanceMonitorControl, beside
// moving and minimizing them (PerformanceMonitorCards.cs).
//
// The gap between two panel columns is a divider. Dragging it left or right widens one column and
// narrows the one beside it, live, in every band of the page at once, and no column gets narrower
// than SplitFloor. Double-clicking it goes back to the designed split, where a column is as wide as
// its heaviest card. A one-column page has no divider.
//
// The bottom edge of a panel card is a grip. Dragging it down makes the card's graphs taller, every
// graph in the card by its share of the card's graph height, so a device card's rows grow together;
// dragging it up shrinks them, to half their designed height at the least. Double-clicking it goes
// back to the designed height. A minimized card has no grip.
//
// Both are saved in the dashboard's one setting (Services/DashboardLayout.cs) when the drag ends,
// and Reset layout clears them with the rest.
namespace KillerShell.Tools
{
    internal sealed partial class PerformanceMonitorControl
    {
        /// <summary>The narrowest a panel column can be dragged, and is laid out, on a page of two or three.</summary>
        internal const double SplitFloor = 240;
        private const double GripThickness = 8;
        private const double MaxExtraHeight = 600;

        private readonly List<Grid> _splitBands = [];
        // A graph's designed height, kept on the graph so the card's grip can scale it from there.
        private static readonly DependencyProperty DesignedHeightProperty = DependencyProperty.RegisterAttached(
            "DesignedHeight", typeof(double), typeof(PerformanceMonitorControl), new PropertyMetadata(double.NaN));

        private static double Designed(FrameworkElement graph) => (double)graph.GetValue(DesignedHeightProperty);
        private readonly Dictionary<DashboardCard, FrameworkElement> _heightGrips = [];

        private Grid? _splitBand;
        private int _splitAt;
        private DashboardCard? _sizedCard;
        private double _sizedFrom, _sizedExtra;

        // ── Graph heights ───────────────────────────────────────
        /// <summary>Gives a graph its designed height and remembers it, so the card's grip can grow it.</summary>
        private static void GraphHeight(FrameworkElement host, double designed)
        {
            host.SetValue(DesignedHeightProperty, designed);
            host.Height = designed;
        }

        private List<FrameworkElement> GraphsOf(DashboardCard card)
        {
            var found = new List<FrameworkElement>();
            void Walk(object node)
            {
                if (node is FrameworkElement element && !double.IsNaN(Designed(element))) found.Add(element);
                if (node is DependencyObject parent)
                    foreach (object child in LogicalTreeHelper.GetChildren(parent)) Walk(child);
            }
            Walk(card.Frame);
            return found;
        }

        /// <summary>Lays the card's graphs out at their designed height plus the card's saved extra, shared
        /// out by each graph's part of the whole.</summary>
        private void ApplyHeight(DashboardCard card) => ApplyHeight(card, _layout.ExtraHeight(card.Id));

        private void ApplyHeight(DashboardCard card, double extra)
        {
            var graphs = GraphsOf(card);
            double total = graphs.Sum(graph => Designed(graph));
            if (total <= 0) return;
            double scale = Math.Max(0.5, 1 + extra / total);
            foreach (var graph in graphs) graph.Height = Math.Round(Designed(graph) * scale);
        }

        // ── The card's bottom grip ──────────────────────────────
        private void AddHeightGrip(DashboardCard card)
        {
            if (card.Frame.Child is not UIElement body) return;
            var grip = new Border
            {
                Height = GripThickness,
                VerticalAlignment = VerticalAlignment.Bottom,
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeNS,
                // Centered on the gap under the card (its CardMargin and the next card's), not inside the card's
                // bottom edge: the gap is where the eye aims, as the column divider is centered on its gap.
                Margin = new Thickness(0, 0, 0, -card.Frame.Padding.Bottom - card.Frame.BorderThickness.Bottom
                    - CardMargin.Bottom - GripThickness / 2),
            };
            Panel.SetZIndex(grip, 10);
            card.Frame.Child = null;
            var holder = new Grid();
            holder.Children.Add(body);
            holder.Children.Add(grip);
            card.Frame.Child = holder;
            _heightGrips[card] = grip;

            grip.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;   // never a card drag, and never the card's double-click fold
                _pressedCard = null;
                if (e.ClickCount == 2)
                {
                    ReloadLayout();
                    _layout.SetExtraHeight(card.Id, 0);
                    SaveLayout();
                    ApplyHeight(card);
                    return;
                }
                ReloadLayout();
                _sizedCard = card;
                _sizedFrom = e.GetPosition(this).Y;
                _sizedExtra = _layout.ExtraHeight(card.Id);
                grip.CaptureMouse();
            };
            grip.MouseMove += (_, e) =>
            {
                if (_sizedCard != card || !grip.IsMouseCaptured) return;
                double total = GraphsOf(card).Sum(graph => Designed(graph));
                double extra = Math.Min(MaxExtraHeight, Math.Max(-total / 2, _sizedExtra + e.GetPosition(this).Y - _sizedFrom));
                _layout.SetExtraHeight(card.Id, extra);
                ApplyHeight(card, extra);
            };
            grip.MouseLeftButtonUp += (_, e) =>
            {
                if (_sizedCard != card) return;
                e.Handled = true;
                grip.ReleaseMouseCapture();
            };
            grip.LostMouseCapture += (_, _) =>
            {
                if (_sizedCard != card) return;
                _sizedCard = null;
                SaveLayout();
            };
        }

        // ── The column divider ──────────────────────────────────
        private FrameworkElement SplitGrip(Grid band, int at)
        {
            // Centered on the gap between column at and the next, over the cards' own margins.
            var grip = new Border
            {
                Width = GripThickness,
                HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(0, 0, -GripThickness / 2, 0),
                Background = Brushes.Transparent,
                Cursor = Cursors.SizeWE,
            };
            Grid.SetColumn(grip, at);
            Panel.SetZIndex(grip, 10);
            grip.MouseLeftButtonDown += (_, e) =>
            {
                e.Handled = true;
                _pressedCard = null;
                int count = band.ColumnDefinitions.Count;
                if (e.ClickCount == 2)
                {
                    ReloadLayout();
                    _layout.SetSplit(count, null);
                    SaveLayout();
                    ArrangePanels();
                    return;
                }
                ReloadLayout();
                _splitBand = band;
                _splitAt = at;
                grip.CaptureMouse();
            };
            grip.MouseMove += (_, e) =>
            {
                if (_splitBand != band || !grip.IsMouseCaptured) return;
                DragSplit(band, at, e.GetPosition(band).X);
            };
            grip.MouseLeftButtonUp += (_, e) =>
            {
                if (_splitBand != band) return;
                e.Handled = true;
                grip.ReleaseMouseCapture();
            };
            grip.LostMouseCapture += (_, _) =>
            {
                if (_splitBand != band) return;
                _splitBand = null;
                SaveLayout();
            };
            return grip;
        }

        /// <summary>Puts the divider after column <paramref name="at"/> at <paramref name="x"/> in the band,
        /// between the floors of the two columns it parts, and gives every band of the page those widths.</summary>
        private void DragSplit(Grid band, int at, double x)
        {
            var widths = band.ColumnDefinitions.Select(column => column.ActualWidth).ToArray();
            double total = widths.Sum();
            if (total <= 0 || at + 1 >= widths.Length) return;
            double left = widths.Take(at).Sum();
            double pair = widths[at] + widths[at + 1];
            if (pair < 2 * SplitFloor) return;
            widths[at] = Math.Min(pair - SplitFloor, Math.Max(SplitFloor, x - left));
            widths[at + 1] = pair - widths[at];
            var shares = widths.Select(width => width / total).ToArray();
            _layout.SetSplit(widths.Length, shares);
            foreach (var other in _splitBands)
            {
                if (other.ColumnDefinitions.Count != shares.Length) continue;
                for (int c = 0; c < shares.Length; c++)
                    other.ColumnDefinitions[c].Width = new GridLength(shares[c], GridUnitType.Star);
            }
        }

        // ── Test hooks ──────────────────────────────────────────
        internal void TestDragSplit(int at, double x)
        {
            ReloadLayout();
            var band = _splitBands.First(b => b.ColumnDefinitions.Count > at + 1);
            DragSplit(band, at, x);
            SaveLayout();
            band.UpdateLayout();
        }

        internal double[] TestColumnWidths()
            => _splitBands.FirstOrDefault()?.ColumnDefinitions.Select(column => column.ActualWidth).ToArray() ?? [];

        internal void TestDragHeight(string id, double extra)
        {
            var card = _panelCards.First(c => c.Id == id);
            ReloadLayout();
            double total = GraphsOf(card).Sum(graph => Designed(graph));
            extra = Math.Min(MaxExtraHeight, Math.Max(-total / 2, extra));
            _layout.SetExtraHeight(card.Id, extra);
            ApplyHeight(card, extra);
            SaveLayout();
        }

        /// <summary>Hit-tests the middle of every gap a grip should own: under each open panel card, and
        /// down each column divider. Names each spot that does not land on its grip.</summary>
        internal List<string> TestGripMisses()
        {
            var misses = new List<string>();
            UpdateLayout();
            foreach (var pair in _heightGrips)
            {
                var card = pair.Key;
                var grip = pair.Value;
                if (grip.Visibility != Visibility.Visible || !card.Frame.IsVisible) continue;
                var frame = card.Frame.TransformToAncestor(this).TransformBounds(new Rect(card.Frame.RenderSize));
                var at = new Point(frame.Left + frame.Width / 2, frame.Bottom + CardMargin.Bottom);
                if (at.Y >= ActualHeight - GripThickness) continue;   // scrolled past the page's bottom edge
                if (!Hits(at, grip)) misses.Add("height " + card.Id + " at " + at);
            }
            foreach (var band in _splitBands)
            {
                double x = 0;
                for (int c = 0; c < band.ColumnDefinitions.Count - 1; c++)
                {
                    x += band.ColumnDefinitions[c].ActualWidth;
                    var grip = band.Children.OfType<Border>().First(b => b.Cursor == Cursors.SizeWE && Grid.GetColumn(b) == c);
                    var at = band.TransformToAncestor(this).Transform(new Point(x, Math.Min(40, band.ActualHeight / 2)));
                    if (!Hits(at, grip)) misses.Add("split " + c + " at " + at);
                }
            }
            return misses;

            bool Hits(Point at, Visual grip)
                => InputHitTest(at) is Visual hit && (ReferenceEquals(hit, grip) || hit.IsDescendantOf(grip));
        }

        internal double[] TestGraphHeights(string id)
            => GraphsOf(_panelCards.First(c => c.Id == id)).Select(graph => graph.Height).ToArray();
    }
}
