using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using KillerShell.Services;

namespace KillerShell.Controls
{
    /// <summary>
    /// Lays the panes out the way its <see cref="PaneTree{T}"/> says, with a draggable divider in every gap, in
    /// pieces that move alone where two gaps cross. A pane is added once and shown or hidden from then on, so no layout
    /// change rebuilds one or costs it a tab or a scroll position. Which pane goes where is Shell/Tiling.cs's business.
    /// </summary>
    public sealed class PaneTiles : Panel
    {
        /// <summary>The gap between two panes, all of which grabs the divider.</summary>
        internal const double Gap = 8;

        /// <summary>The smallest a pane gets: a name and a column or two across, a few rows down.</summary>
        internal static readonly Size LeastPane = new(300, 120);
        internal static Size Least(FilePane pane) => LeastPane;

        private const double KeyStep = 10;

        /// <summary>How close a divider comes to the next one along before it goes level with it. Less than a key's
        /// step, so the arrow keys get away again.</summary>
        internal const double SnapReach = 6;

        // A solid line in the accent color fills the gap while the keyboard holds a divider.
        private static readonly Style DividerFocus = MakeDividerFocus();

        private static Style MakeDividerFocus()
        {
            var line = new FrameworkElementFactory(typeof(Border));
            line.SetResourceReference(Border.BackgroundProperty, "PrimaryBrush");
            line.SetValue(UIElement.OpacityProperty, 0.8);
            var style = new Style(typeof(Control));
            style.Setters.Add(new Setter(Control.TemplateProperty, new ControlTemplate(typeof(Control)) { VisualTree = line }));
            style.Seal();
            return style;
        }

        private PaneTree<FilePane>? _tree;
        private readonly List<Thumb> _dividers = [];
        private readonly Dictionary<FilePane, Rect> _drawn = [];
        private Size _size;

        internal PaneTree<FilePane> Tree => _tree ??= new PaneTree<FilePane>(InternalChildren.OfType<FilePane>().First());

        /// <summary>The dividers on screen. Read by tests.</summary>
        internal IReadOnlyList<Thumb> Dividers => _dividers;

        // A panel laid out a fraction of a pixel short gets a layout clip that cuts the panes' shadows off
        // (KillerFamily.Layout.UnclippedGrid has the same rule).
        protected override Geometry? GetLayoutClip(Size layoutSlotSize)
            => ClipToBounds ? base.GetLayoutClip(layoutSlotSize) : null;

        // ── Changing the layout ─────────────────────────────────

        /// <summary>
        /// Changes the layout and slides the panes to their new places. A pane that was not on screen is uncovered
        /// where it will stay, and <paramref name="leaving"/> is covered where it was; neither is squeezed on the way,
        /// because a list that is laid out again at every width on the way down empties long before it is gone.
        /// </summary>
        internal void Change(Action<PaneTree<FilePane>> change, FilePane? leaving = null, bool animate = true)
        {
            var from = new Dictionary<FilePane, Rect>(_drawn);
            change(Tree);
            Start(from, leaving, animate);
        }

        /// <summary>Puts a whole saved layout on screen.</summary>
        internal void Show(PaneTree<FilePane> tree)
        {
            _tree = tree;
            Start([], null, animate: false);
        }

        private void Start(Dictionary<FilePane, Rect> from, FilePane? leaving, bool animate)
        {
            _edgeFrom = null;
            animate &= IsVisible && from.Count > 0 && Motion.Slides;
            _from = animate ? from : null;
            _leaving = animate && leaving != null && from.ContainsKey(leaving) ? leaving : null;
            foreach (var pane in InternalChildren.OfType<FilePane>())
                pane.Visibility = Tree.Contains(pane) || ReferenceEquals(pane, _leaving) ? Visibility.Visible : Visibility.Collapsed;
            _held = null;

            // Replacing the clock drops the old slide, whose Completed then never comes; everything it would have
            // settled was set again above.
            if (!animate) { Land(); return; }
            var slide = new DoubleAnimation(0, 1, Anim.Length(Anim.SlideMs)) { EasingFunction = Anim.SlideEase };
            slide.Completed += (_, _) => { if (ReferenceEquals(_from, from)) Land(); };
            BeginAnimation(ProgressProperty, slide);
        }

        // ── The slide ───────────────────────────────────────────

        private static readonly DependencyProperty ProgressProperty = DependencyProperty.Register(
            "Progress", typeof(double), typeof(PaneTiles),
            new FrameworkPropertyMetadata(1.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        private Dictionary<FilePane, Rect>? _from;
        private FilePane? _leaving;

        /// <summary>Ends a slide at once, with every pane where it was going.</summary>
        internal void Land()
        {
            if (_leaving is { } gone && !Tree.Contains(gone)) gone.Visibility = Visibility.Collapsed;
            _from = null;
            _leaving = null;
            BeginAnimation(ProgressProperty, null);
            foreach (var pane in InternalChildren.OfType<FilePane>()) pane.ClearValue(ClipProperty);
            InvalidateMeasure();
        }

        private static Rect Between(Rect a, Rect b, double at) => new(
            a.X + (b.X - a.X) * at, a.Y + (b.Y - a.Y) * at,
            a.Width + (b.Width - a.Width) * at, a.Height + (b.Height - a.Height) * at);

        // What the moving panes leave uncovered of a pane that is coming or going. The shadow's reach is inside the
        // clip, so a pane at the edge of the window keeps the shadow it casts over the footer while it slides.
        private Geometry Uncovered(FilePane pane, Rect place)
        {
            const double shadow = 24;
            var all = place;
            all.Inflate(shadow, shadow);
            Geometry clip = new RectangleGeometry(Local(all));
            foreach (var pair in _drawn)
            {
                if (ReferenceEquals(pair.Key, pane) || _from == null || !_from.ContainsKey(pair.Key)
                    || ReferenceEquals(pair.Key, _leaving)) continue;
                var cover = pair.Value;
                cover.Inflate(Gap, Gap);
                clip = new CombinedGeometry(GeometryCombineMode.Exclude, clip, new RectangleGeometry(Local(cover)));
            }
            clip.Freeze();
            return clip;

            Rect Local(Rect r) { r.Offset(-place.X, -place.Y); return r; }
        }

        // ── The window edge ─────────────────────────────────────

        private (PaneTree<FilePane> Tree, Size Size)? _edgeFrom;

        /// <summary>
        /// Set while the user drags the window's edge. The panes along that edge then take the change and the others
        /// hold still; a snap, a maximize or the sidebar opening keeps every pane's share instead. Worked out from
        /// where the drag began, so going in and back out again leaves the layout as it was.
        /// </summary>
        internal void SetEdgeDragging(bool dragging)
        {
            if (!dragging) _edgeFrom = null;
            else if (_edgeFrom == null && _size.Width > 0 && _size.Height > 0) _edgeFrom = (Tree.Map(pane => pane), _size);
        }

        // ── Layout ──────────────────────────────────────────────

        protected override Size MeasureOverride(Size availableSize)
        {
            var least = Tree.Minimum(Least, Gap);
            var size = new Size(double.IsInfinity(availableSize.Width) ? least.Width : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? least.Height : availableSize.Height);
            if (_edgeFrom is { } edge && size != _size)
            {
                _tree = edge.Tree.Map(pane => pane);
                _tree.Absorb(new Rect(edge.Size), new Rect(size), Least, Gap);
            }
            _size = size;
            var bars = Place(size);
            foreach (var pair in _drawn) pair.Key.Measure(pair.Value.Size);
            for (int i = 0; i < _dividers.Count; i++) _dividers[i].Measure(bars[i].Size);
            // Nothing asked for: the panes fill what they are given, and the window's own minimum keeps that enough.
            return default;
        }

        protected override Size ArrangeOverride(Size finalSize)
        {
            var bars = Place(finalSize);
            foreach (var pair in _drawn)
            {
                if (_from != null)
                {
                    if (ReferenceEquals(pair.Key, _leaving) || !_from.ContainsKey(pair.Key)) pair.Key.Clip = Uncovered(pair.Key, pair.Value);
                    else pair.Key.ClearValue(ClipProperty);
                }
                pair.Key.Arrange(pair.Value);
            }
            for (int i = 0; i < _dividers.Count; i++) _dividers[i].Arrange(bars[i]);
            return finalSize;
        }

        // Works out where everything is drawn right now and points each divider at the gap it moves.
        private List<Rect> Place(Size size)
        {
            var arrangement = Tree.Arrange(new Rect(size), Least, Gap);
            double progress = _from == null ? 1 : (double)GetValue(ProgressProperty);
            _drawn.Clear();
            foreach (var pair in arrangement.Panes)
            {
                var to = Snap(pair.Value, size);
                _drawn[pair.Key] = _from != null && _from.TryGetValue(pair.Key, out var was) ? Between(was, to, progress) : to;
            }
            if (_leaving != null && _from != null && !_drawn.ContainsKey(_leaving)) _drawn[_leaving] = _from[_leaving];

            SyncDividers(arrangement);
            var bars = new List<Rect>();
            for (int i = 0; i < _dividers.Count; i++)
            {
                var divider = arrangement.Dividers[i];
                _dividers[i].Tag = divider;
                _dividers[i].Cursor = divider.Cross != null ? Cursors.SizeAll : divider.Columns ? Cursors.SizeWE : Cursors.SizeNS;
                // From the keyboard the pieces around a crossing reach everything it does.
                _dividers[i].Focusable = divider.Cross == null;
                bars.Add(Snap(divider.Bounds, size));
            }
            return bars;
        }

        // Edges on whole pixels, worked out from the edge and not the size, so the gaps all come out the same.
        // The outer ones stay where the room ends: at a larger app size a rounded one lay over the footer's edge.
        private Rect Snap(Rect r, Size room)
        {
            var dpi = VisualTreeHelper.GetDpi(this);
            double Whole(double v, double end, double pixels) => _zoom != 1 && Math.Abs(v - end) < 0.001 ? end : Math.Round(v * pixels) / pixels;
            double X(double v) => Whole(v, room.Width, dpi.DpiScaleX * _zoom);
            double Y(double v) => Whole(v, room.Height, dpi.DpiScaleY * _zoom);
            return new Rect(new Point(X(r.Left), Y(r.Top)), new Point(X(r.Right), Y(r.Bottom)));
        }

        private double _zoom = 1;

        /// <summary>The app size, which makes one unit here that many pixels.</summary>
        internal double Zoom
        {
            get => _zoom;
            set
            {
                if (_zoom == value) return;
                _zoom = value;
                InvalidateMeasure();
            }
        }

        // ── Dividers ────────────────────────────────────────────

        // The divider last moved, by mouse or keys. Lines come level and part as they move, which changes how many
        // dividers there are and their order, and the one in the hand has to stay the one in the hand.
        private Thumb? _held;

        /// <summary>A drag nested the layout another way, which can change the least room it needs.</summary>
        internal event Action? Renested;

        // One per piece of a gap and one per crossing.
        private void SyncDividers(PaneTree<FilePane>.Arrangement arrangement)
        {
            int wanted = arrangement.Dividers.Count;
            while (_dividers.Count > wanted)
            {
                var spare = _dividers.Last(divider => _dividers.Count == 1 || !ReferenceEquals(divider, _held));
                InternalChildren.Remove(spare);
                _dividers.Remove(spare);
            }
            while (_dividers.Count < wanted)
            {
                var surface = new FrameworkElementFactory(typeof(Border));
                surface.SetValue(Border.BackgroundProperty, Brushes.Transparent);
                var divider = new Thumb
                {
                    Template = new ControlTemplate(typeof(Thumb)) { VisualTree = surface },
                    Focusable = true,
                    // The stock dotted focus box read as a dashed line between the panes. WPF draws this one only when
                    // the keyboard brought focus, so a drag leaves nothing behind.
                    FocusVisualStyle = DividerFocus,
                };
                divider.SetResourceReference(AutomationProperties.NameProperty, "Str_Pane_Divider");
                divider.DragStarted += (_, _) => Land();
                divider.DragDelta += (_, e) => Move(divider, e.HorizontalChange, e.VerticalChange);
                divider.KeyDown += Divider_KeyDown;
                SetZIndex(divider, 1);
                _dividers.Add(divider);
                InternalChildren.Add(divider);
            }
            if (_held is { Tag: PaneTree<FilePane>.Divider old } && _dividers.Contains(_held) && arrangement.Find(old) is { } now)
            {
                _dividers.Remove(_held);
                _dividers.Insert(arrangement.Dividers.IndexOf(now), _held);
            }
        }

        private void Move(Thumb divider, double across, double down)
        {
            if (divider.Tag is not PaneTree<FilePane>.Divider gap) return;
            var area = new Rect(_size);
            if (Tree.Arrange(area, Least, Gap).Find(gap) is not { } now) return;
            // A Thumb reports the pointer against where it is drawn, and two moves can arrive before the next layout.
            var drawn = VisualTreeHelper.GetOffset(divider);
            double x = drawn.X + across - now.Bounds.X, y = drawn.Y + down - now.Bounds.Y;
            var moved = now.Cross != null ? Tree.MoveCross(now, x, y, area, Least, Gap)
                : Tree.MoveDivider(now, now.Columns ? x : y, area, Least, Gap, SnapReach);
            divider.Tag = moved;
            _held = divider;
            InvalidateMeasure();
            if (!ReferenceEquals(moved.Branch, now.Branch)) Renested?.Invoke();
        }

        private void Divider_KeyDown(object sender, KeyEventArgs e)
        {
            if (Keyboard.Modifiers != ModifierKeys.None || sender is not Thumb { Tag: PaneTree<FilePane>.Divider gap } divider) return;
            double step = e.Key switch
            {
                Key.Left when gap.Columns => -KeyStep,
                Key.Right when gap.Columns => KeyStep,
                Key.Up when !gap.Columns => -KeyStep,
                Key.Down when !gap.Columns => KeyStep,
                _ => 0,
            };
            if (step == 0) return;
            // The layout mirrors with the language, and the arrow still has to move the divider its own way.
            if (gap.Columns && FlowDirection == FlowDirection.RightToLeft) step = -step;
            Move(divider, step, step);
            e.Handled = true;
        }
    }
}
