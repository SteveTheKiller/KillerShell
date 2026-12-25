using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace KillerShell
{
    // A WrapPanel that virtualizes. WPF ships VirtualizingStackPanel and a plain WrapPanel, and
    // there is no combination of the two: put an ItemsControl in a WrapPanel and every item is
    // realized, so the icon view of a 100k-result search would build 100k tiles up front and die.
    // The results list routinely reaches that size, which is why this exists rather than the
    // WrapPanel the folder picker gets away with (that one lists a single directory).
    //
    // The simplifying assumption is uniform tile size: every item occupies exactly
    // ItemWidth x ItemHeight, like Explorer's icon views. That turns "which items are visible"
    // into arithmetic instead of a layout pass, which is the whole trick - the panel never has to
    // measure an unrealized item to know where it lands.
    //
    // Scrolling is pixel-based (IScrollInfo) and runs along one axis only. Horizontal orientation
    // (icons view) fills rows left to right, wraps to the viewport width and scrolls vertically.
    // Vertical orientation (Compact List, Explorer's List) fills columns top to bottom, wraps to
    // the viewport height and scrolls horizontally, so a folder of any size only realizes the
    // columns on screen. The mouse wheel follows the scrolling axis in both.
    //
    // Container recycling is supported and is what the results list uses
    // (VirtualizingPanel.VirtualizationMode="Recycling"): tiles that scroll out are handed back
    // first, so the files that scroll in take them over. A tile taken over stays in the tree, since
    // building one from its template, or taking it out and putting it back, is what makes scrolling slow.
    public class VirtualizingWrapPanel : VirtualizingPanel, IScrollInfo
    {
        // ── Tile size ────────────────────────────────────────────
        public static readonly DependencyProperty ItemWidthProperty =
            DependencyProperty.Register(nameof(ItemWidth), typeof(double), typeof(VirtualizingWrapPanel),
                new FrameworkPropertyMetadata(120.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public static readonly DependencyProperty ItemHeightProperty =
            DependencyProperty.Register(nameof(ItemHeight), typeof(double), typeof(VirtualizingWrapPanel),
                new FrameworkPropertyMetadata(120.0, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public double ItemWidth
        {
            get => (double)GetValue(ItemWidthProperty);
            set => SetValue(ItemWidthProperty, value);
        }

        public double ItemHeight
        {
            get => (double)GetValue(ItemHeightProperty);
            set => SetValue(ItemHeightProperty, value);
        }

        public static readonly DependencyProperty OrientationProperty =
            DependencyProperty.Register(nameof(Orientation), typeof(Orientation), typeof(VirtualizingWrapPanel),
                new FrameworkPropertyMetadata(Orientation.Horizontal, FrameworkPropertyMetadataOptions.AffectsMeasure));

        public Orientation Orientation
        {
            get => (Orientation)GetValue(OrientationProperty);
            set => SetValue(OrientationProperty, value);
        }

        private bool IsVertical => Orientation == Orientation.Vertical;

        // Which way the list moves, for Home, End, Page Up and Page Down. Without an answer WPF takes every list for
        // one that moves up and down, and then those keys can't leave the files in view in the compact list.
        protected override bool HasLogicalOrientation => IsVertical;
        protected override Orientation LogicalOrientation => Orientation.Horizontal;

        // ── Layout arithmetic ────────────────────────────────────
        // A "line" is a row in horizontal orientation and a column in vertical orientation;
        // _perLine is how many items fit across one before it wraps.
        private int    _perLine   = 1;
        private int    _itemCount;
        private double _pixelStep = 16;   // one wheel/line unit, recomputed from the item size

        private double LineSize  => Math.Max(1, IsVertical ? ItemWidth : ItemHeight);
        private double ScrollPos => IsVertical ? _offset.X : _offset.Y;
        private double ViewSpan  => IsVertical ? _viewport.Width : _viewport.Height;

        private int PerLineFor(Size available)
        {
            double item  = IsVertical ? ItemHeight : ItemWidth;
            double space = IsVertical ? available.Height : available.Width;
            if (item <= 0 || double.IsInfinity(space) || space <= 0) return 1;
            return Math.Max(1, (int)Math.Floor(space / item));
        }

        // The files that get a tile. That is always as many lines as the view can touch, which is one more than
        // fit into it, so scrolling needs the same number of tiles wherever it stops and never builds or drops any.
        private (int First, int Last) TiledRange(int lines)
        {
            int touched = (int)Math.Ceiling(ViewSpan / LineSize) + 1;
            int line    = Math.Max(0, Math.Min((int)Math.Floor(ScrollPos / LineSize), lines - touched));
            return (line * _perLine, Math.Min(_itemCount, (line + touched) * _perLine) - 1);
        }

        // ── Measure ──────────────────────────────────────────────
        protected override Size MeasureOverride(Size availableSize)
        {
            // Touching InternalChildren is what instantiates the ItemContainerGenerator. It has to
            // happen before ItemContainerGenerator is used, on every pass, not just the first.
            var children  = InternalChildren;
            var itemsCtrl = ItemsControl.GetItemsOwner(this);
            if (itemsCtrl == null) return new Size(0, 0);

            _itemCount = itemsCtrl.Items.Count;
            _perLine   = PerLineFor(availableSize);
            _pixelStep = Math.Max(1, LineSize / 3);

            int lines = _perLine > 0 ? (int)Math.Ceiling((double)_itemCount / _perLine) : 0;

            var extent = IsVertical
                ? new Size(lines * ItemWidth, _perLine * ItemHeight)
                : new Size(_perLine * ItemWidth, lines * ItemHeight);
            var viewport = new Size(
                double.IsInfinity(availableSize.Width)  ? extent.Width  : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? extent.Height : availableSize.Height);

            UpdateScrollInfo(extent, viewport);

            if (_itemCount == 0)
            {
                RemoveInternalChildRange(0, children.Count);
                _shown.Clear();
                return new Size(0, 0);
            }

            var (first, last) = TiledRange(lines);
            CleanUpOutside(first, last, GetVirtualizationMode(itemsCtrl) == VirtualizationMode.Recycling);
            RealizeRange(first, last);

            var tile = new Size(ItemWidth, ItemHeight);
            foreach (var child in _shown) child.Measure(tile);

            return new Size(
                double.IsInfinity(availableSize.Width)  ? extent.Width  : availableSize.Width,
                double.IsInfinity(availableSize.Height) ? extent.Height : availableSize.Height);
        }

        // The tiles in use, in item order, which is how the generator counts them. InternalChildren holds the
        // same tiles in the same order, because Home, End and Tab go by it, and for a moment also those
        // handed back.
        private readonly List<UIElement> _shown = [];

        // How WPF's own list panel gives a reused row its new place. It isn't public, but without it the
        // tile has to leave the tree and come back, which is slow.
        private static readonly Action<UIElementCollection, Visual, Visual?>? MoveChild =
            (Action<UIElementCollection, Visual, Visual?>?)typeof(UIElementCollection)
                .GetMethod("MoveVisualChild", BindingFlags.Instance | BindingFlags.NonPublic)
                ?.CreateDelegate(typeof(Action<UIElementCollection, Visual, Visual?>));

        // Puts a tile in front of the one of the next file, or last without one.
        private void PutBefore(UIElement? next, UIElement child)
        {
            if (ReferenceEquals(VisualTreeHelper.GetParent(child), this))
            {
                if (MoveChild != null) { MoveChild(InternalChildren, child, next); return; }
                TakeOut(child);
            }
            if (next == null) AddInternalChild(child);
            else InsertInternalChild(InternalChildren.IndexOf(next), child);
        }

        // Generates containers for [first, last], reusing whatever the generator hands back.
        private void RealizeRange(int first, int last)
        {
            var generator = ItemContainerGenerator;
            var startPos  = generator.GeneratorPositionFromIndex(first);

            // Offset 0 means the position IS a realized container, so we insert AT its index;
            // anything else means we are between containers and the new one goes after.
            int index = startPos.Offset == 0 ? startPos.Index : startPos.Index + 1;

            using (generator.StartAt(startPos, GeneratorDirection.Forward, true))
            {
                for (int i = first; i <= last; i++, index++)
                {
                    if (generator.GenerateNext(out _) is not UIElement child) break;
                    var next = index < _shown.Count ? _shown[index] : null;
                    if (ReferenceEquals(next, child)) continue;   // it was there already

                    // Built just now, or handed back a moment ago and still a child.
                    PutBefore(next, child);
                    _shown.Insert(index, child);
                    generator.PrepareItemContainer(child);
                }
            }
        }

        // Hands back the containers whose items have scrolled out of range, as many as there are files
        // without a tile, and takes the others out for good. The generator would keep one that nobody
        // takes over, and WPF gives up on the bindings of a new tile that is out of the tree for a
        // moment, so it would come back with a name and no icon. Walking backwards keeps the indices
        // stable as entries are removed. The tile with the keyboard focus is taken out for good too,
        // or the focus would move on to whichever file got the tile next.
        private void CleanUpOutside(int first, int last, bool reuse)
        {
            var generator = ItemContainerGenerator;
            int wanted = last - first + 1;
            for (int index = 0; index < _shown.Count; index++)
            {
                int itemIndex = generator.IndexFromGeneratorPosition(new GeneratorPosition(index, 0));
                if (itemIndex >= first && itemIndex <= last) wanted--;
            }

            for (int index = _shown.Count - 1; index >= 0; index--)
            {
                var pos       = new GeneratorPosition(index, 0);
                int itemIndex = generator.IndexFromGeneratorPosition(pos);
                if (itemIndex >= first && itemIndex <= last) continue;

                var child = _shown[index];
                _shown.RemoveAt(index);
                if (reuse && wanted > 0 && !child.IsKeyboardFocusWithin && generator is IRecyclingItemContainerGenerator recycler)
                {
                    recycler.Recycle(pos, 1);
                    wanted--;
                    continue;
                }
                generator.Remove(pos, 1);
                TakeOut(child);
            }
        }

        private void TakeOut(UIElement child) => RemoveInternalChildRange(InternalChildren.IndexOf(child), 1);

        // ── Arrange ──────────────────────────────────────────────
        protected override Size ArrangeOverride(Size finalSize)
        {
            var generator = ItemContainerGenerator;
            _perLine = PerLineFor(finalSize);
            KeepOffsetInside();

            for (int index = 0; index < _shown.Count; index++)
            {
                var child     = _shown[index];
                int itemIndex = generator.IndexFromGeneratorPosition(new GeneratorPosition(index, 0));
                if (itemIndex < 0) continue;

                int line = itemIndex / _perLine;
                int slot = itemIndex % _perLine;

                child.Arrange(IsVertical
                    ? new Rect((line * ItemWidth) - _offset.X, slot * ItemHeight, ItemWidth, ItemHeight)
                    : new Rect(slot * ItemWidth, (line * ItemHeight) - _offset.Y, ItemWidth, ItemHeight));
            }
            return finalSize;
        }

        // A shrinking collection can leave the offset past the new end, and recycled containers
        // must be dropped on a Reset or they come back bound to the wrong item.
        protected override void OnItemsChanged(object sender, ItemsChangedEventArgs args)
        {
            switch (args.Action)
            {
                case NotifyCollectionChangedAction.Remove:
                    Forget(args.Position.Index, args.ItemUICount);
                    break;
                case NotifyCollectionChangedAction.Move:
                    Forget(args.OldPosition.Index, args.ItemUICount);   // Position is where it went, which has no tile yet
                    break;
                case NotifyCollectionChangedAction.Replace:
                    Replace(args.Position, args.ItemUICount);
                    break;
                case NotifyCollectionChangedAction.Reset:
                    RemoveInternalChildRange(0, InternalChildren.Count);
                    _shown.Clear();
                    SetVerticalOffset(0);
                    SetHorizontalOffset(0);
                    break;
            }
            InvalidateMeasure();
        }

        private void Forget(int index, int count)
        {
            for (; count > 0; count--)
            {
                TakeOut(_shown[index]);
                _shown.RemoveAt(index);
            }
        }

        // The generator already counts the new item as shown, so its tile goes in here and not at the next measure.
        private void Replace(GeneratorPosition at, int count)
        {
            if (count == 0) return;
            var generator = ItemContainerGenerator;
            using (generator.StartAt(at, GeneratorDirection.Forward, true))
            {
                for (int index = at.Index; count > 0; count--, index++)
                {
                    if (generator.GenerateNext(out _) is not UIElement child) break;
                    if (!ReferenceEquals(_shown[index], child))
                    {
                        PutBefore(_shown[index], child);
                        TakeOut(_shown[index]);
                        _shown[index] = child;
                    }
                    generator.PrepareItemContainer(child);
                }
            }
        }

        // ── IScrollInfo ──────────────────────────────────────────
        private Size  _extent   = new(0, 0);
        private Size  _viewport = new(0, 0);
        private Point _offset;

        public bool CanVerticallyScroll   { get; set; }
        public bool CanHorizontallyScroll { get; set; }   // accepted; the orientation decides the axis

        public double ExtentWidth      => _extent.Width;
        public double ExtentHeight     => _extent.Height;
        public double ViewportWidth    => _viewport.Width;
        public double ViewportHeight   => _viewport.Height;
        public double HorizontalOffset => _offset.X;
        public double VerticalOffset   => _offset.Y;

        public ScrollViewer? ScrollOwner { get; set; }

        private void UpdateScrollInfo(Size extent, Size viewport)
        {
            bool changed = false;

            if (extent != _extent)     { _extent = extent;     changed = true; }
            if (viewport != _viewport) { _viewport = viewport; changed = true; }

            if (changed) ScrollOwner?.InvalidateScrollInfo();
        }

        // Shrinking content (a new search, a filter) can strand the offset past the end. This waits for the arrange,
        // because a ScrollViewer first measures without its scroll bar. More files fit across then, so the list is
        // shorter for a moment, and an offset cut to that length kept End from ever reaching the last file.
        private void KeepOffsetInside()
        {
            double y = Math.Min(_offset.Y, Math.Max(0, _extent.Height - _viewport.Height));
            double x = Math.Min(_offset.X, Math.Max(0, _extent.Width - _viewport.Width));
            if (y == _offset.Y && x == _offset.X) return;

            _offset = new Point(x, y);
            ScrollOwner?.InvalidateScrollInfo();
        }

        public void SetVerticalOffset(double offset)
        {
            double maxY = Math.Max(0, _extent.Height - _viewport.Height);
            offset = Math.Max(0, Math.Min(offset, maxY));
            if (Math.Abs(offset - _offset.Y) < 0.01) return;

            _offset.Y = offset;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();   // a new offset means a different realized range
        }

        // Only the vertical orientation scrolls sideways; a horizontal panel wraps to the width.
        public void SetHorizontalOffset(double offset)
        {
            if (!IsVertical) return;

            double maxX = Math.Max(0, _extent.Width - _viewport.Width);
            offset = Math.Max(0, Math.Min(offset, maxX));
            if (Math.Abs(offset - _offset.X) < 0.01) return;

            _offset.X = offset;
            ScrollOwner?.InvalidateScrollInfo();
            InvalidateMeasure();   // a new offset means a different realized range
        }

        // Moves along whichever axis this orientation scrolls.
        private void ScrollBy(double delta)
        {
            if (IsVertical) SetHorizontalOffset(_offset.X + delta);
            else            SetVerticalOffset(_offset.Y + delta);
        }

        public void LineUp()   { if (!IsVertical) SetVerticalOffset(_offset.Y - _pixelStep); }
        public void LineDown() { if (!IsVertical) SetVerticalOffset(_offset.Y + _pixelStep); }
        public void PageUp()   { if (!IsVertical) SetVerticalOffset(_offset.Y - _viewport.Height); }
        public void PageDown() { if (!IsVertical) SetVerticalOffset(_offset.Y + _viewport.Height); }

        // The wheel follows the scrolling axis, so a plain wheel moves Compact List's columns.
        public void MouseWheelUp()   => ScrollBy(-(_pixelStep * 3));
        public void MouseWheelDown() => ScrollBy(_pixelStep * 3);

        public void LineLeft()  { if (IsVertical) SetHorizontalOffset(_offset.X - _pixelStep); }
        public void LineRight() { if (IsVertical) SetHorizontalOffset(_offset.X + _pixelStep); }
        public void PageLeft()  { if (IsVertical) SetHorizontalOffset(_offset.X - _viewport.Width); }
        public void PageRight() { if (IsVertical) SetHorizontalOffset(_offset.X + _viewport.Width); }
        public void MouseWheelLeft()  { if (IsVertical) SetHorizontalOffset(_offset.X - (_pixelStep * 3)); }
        public void MouseWheelRight() { if (IsVertical) SetHorizontalOffset(_offset.X + (_pixelStep * 3)); }

        // Keyboard navigation and SelectedItem changes route through here. Movement is along the
        // scrolling axis only, so this scrolls the target's row (or column) just inside the
        // viewport.
        public Rect MakeVisible(Visual visual, Rect rectangle)
        {
            if (visual is not UIElement child) return rectangle;

            int index = _shown.IndexOf(child);
            if (index < 0) return rectangle;

            int itemIndex = ItemContainerGenerator.IndexFromGeneratorPosition(
                new GeneratorPosition(index, 0));
            if (itemIndex < 0) return rectangle;

            ScrollLineIntoView(itemIndex);

            int line = itemIndex / _perLine;
            int slot = itemIndex % _perLine;
            return IsVertical
                ? new Rect((line * ItemWidth) - _offset.X, slot * ItemHeight, ItemWidth, ItemHeight)
                : new Rect(slot * ItemWidth, (line * ItemHeight) - _offset.Y, ItemWidth, ItemHeight);
        }

        private void ScrollLineIntoView(int itemIndex)
        {
            double start = (itemIndex / _perLine) * LineSize;
            double end   = start + LineSize;

            if (start < ScrollPos)                  ScrollTo(start);
            else if (end > ScrollPos + ViewSpan)    ScrollTo(end - ViewSpan);
        }

        private void ScrollTo(double pos)
        {
            if (IsVertical) SetHorizontalOffset(pos);
            else            SetVerticalOffset(pos);
        }

        // ListBox.ScrollIntoView lands here when the target item has no container yet, which is
        // the normal case in a large folder: scroll its line into range so the next layout pass
        // realizes it.
        protected override void BringIndexIntoView(int index)
        {
            if (index < 0 || index >= _itemCount) return;
            ScrollLineIntoView(index);
            UpdateLayout();
        }
    }
}
