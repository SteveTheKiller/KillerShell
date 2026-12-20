using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Models;

// Dragging tabs between a pane's strip and its overflow list. Partial of MainWindow.
//
// Out of the list: pressing a row and moving past the drag threshold closes the list and carries
// a picture of the row under the pointer. Let go on the strip and the tab lands at the caret and
// becomes the active tab; let go over another pane or an edge and it goes there, as any dragged
// tab does (PaneDrag.cs); let go anywhere else and it stays in the list.
//
// Into the list: a strip tab dragged onto the chevron lights it, and letting go there sends the
// tab into the list (Tabs.cs Tab_DragUp). The strip keeps its length, so the next tab along takes
// the freed place. An active tab hands the active state to its strip neighbor first, because the
// active tab is the one tab the strip always shows (Tabs.cs ApplyTabWindow).
//
// The list itself never takes a drop at a position: a ContextMenu holds the mouse capture while it
// is open, so opening it mid-drag would end the drag. Its order is the pane's tab order.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private SearchTab? _overflowDragTab;
        private FilePane?  _overflowDragPane;

        /// <summary>
        /// Wires one overflow row for dragging. The press is remembered on the row; the drag
        /// starts once the pointer has moved past the system drag distance with the button held.
        /// </summary>
        private void WireOverflowRowDrag(FilePane p, SearchTab tab, MenuItem item, ContextMenu menu)
        {
            Point? press = null;
            item.PreviewMouseLeftButtonDown += (_, e) =>
            {
                press = InsideButton(e.OriginalSource) ? null : e.GetPosition(item);   // the row's x closes, never drags
            };
            item.PreviewMouseLeftButtonUp += (_, _) => press = null;
            item.PreviewMouseMove += (_, e) =>
            {
                if (press is not { } start || e.LeftButton != MouseButtonState.Pressed) return;
                var now = e.GetPosition(item);
                if (Math.Abs(now.X - start.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(now.Y - start.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                press = null;
                e.Handled = true;
                BeginOverflowDrag(p, tab, item, menu, start);
            };
        }

        private void BeginOverflowDrag(FilePane p, SearchTab t, MenuItem row, ContextMenu menu, Point grab)
        {
            var ghost = RowPicture(row);
            _overflowDragTab  = t;
            _overflowDragPane = p;
            _tabGrabDX = grab.X;
            menu.IsOpen = false;

            LiftGhost(ghost);   // PaneDrag.cs

            // The capture is taken once the menu has let go of its own, a dispatcher turn later.
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
            {
                if (_overflowDragTab is null) return;
                var band = p.TabBar;
                band.AddHandler(MouseMoveEvent, (MouseEventHandler)OverflowDrag_Move, true);
                band.AddHandler(MouseLeftButtonUpEvent, (MouseButtonEventHandler)OverflowDrag_Up, true);
                band.AddHandler(LostMouseCaptureEvent, (MouseEventHandler)OverflowDrag_LostCapture, true);
                if (Mouse.LeftButton != MouseButtonState.Pressed || !Mouse.Capture(band, CaptureMode.Element))
                    EndOverflowDrag();   // let go before the drag got going: the tab stays in the list
            }));
        }

        private void OverflowDrag_Move(object sender, MouseEventArgs e)
        {
            if (_overflowDragTab is not { } t || _overflowDragPane is not { } p) return;
            e.Handled = true;
            var at = e.GetPosition(DragLayer);
            Canvas.SetLeft(TabDragGhost, at.X - _tabGrabDX);
            Canvas.SetTop(TabDragGhost, at.Y - 10);
            if (DropAt(p, e) is { } drop) { ShowDrop(p, t, drop, e); return; }   // PaneDrag.cs
            HideDropPreview();
            // Over its own strip the tabs move apart where it would go, and it sits in the gap (PaneDrag.cs).
            if (OnStrip(p, e.GetPosition(p.TabStrip)) is { } slot)
            {
                TabDragGhost.Visibility = Visibility.Visible;
                PartStrip(p, slot, TabDragGhost.ActualWidth);
                var place = p.TabStrip.TransformToVisual(DragLayer).Transform(new Point(StripSlotX(p, slot), 0));
                Canvas.SetLeft(TabDragGhost, place.X);
                Canvas.SetTop(TabDragGhost, place.Y);
            }
            else { CloseStrip(); TabDragGhost.Visibility = Visibility.Visible; }
        }

        private void OverflowDrag_Up(object sender, MouseButtonEventArgs e)
        {
            if (_overflowDragTab is not { } t || _overflowDragPane is not { } p) return;
            e.Handled = true;
            var drop = DropAt(p, e);
            var strip = e.GetPosition(p.TabStrip);
            var band = e.GetPosition(p.TabBar);
            bool onStrip = band.X >= 0 && band.X <= p.TabBar.ActualWidth && band.Y >= 0 && band.Y <= p.TabBar.ActualHeight;
            EndOverflowDrag();

            if (drop != null)
            {
                FocusPane(p);          // Panes.cs - a move starts from the focused pane
                DropTab(t, drop, e);   // PaneDrag.cs
            }
            else if (onStrip) DropOverflowTabOnStrip(p, t, strip);
        }

        private void OverflowDrag_LostCapture(object sender, MouseEventArgs e)
        {
            if (_overflowDragTab != null) EndOverflowDrag();
        }

        private void EndOverflowDrag()
        {
            var p = _overflowDragPane;
            _overflowDragTab = null;
            _overflowDragPane = null;
            if (p != null)
            {
                var band = p.TabBar;
                band.RemoveHandler(MouseMoveEvent, (MouseEventHandler)OverflowDrag_Move);
                band.RemoveHandler(MouseLeftButtonUpEvent, (MouseButtonEventHandler)OverflowDrag_Up);
                band.RemoveHandler(LostMouseCaptureEvent, (MouseEventHandler)OverflowDrag_LostCapture);
                if (band.IsMouseCaptured) band.ReleaseMouseCapture();
            }
            HideDragFeedback();   // PaneDrag.cs
        }

        /// <summary>
        /// A still picture of the row the drag started on, on the menu's own card colors, for
        /// the ghost. The row's popup closes as the drag starts, so a live brush of it would
        /// draw nothing.
        /// </summary>
        private FrameworkElement RowPicture(MenuItem row)
        {
            int w = Math.Max(1, (int)Math.Ceiling(row.ActualWidth)), h = Math.Max(1, (int)Math.Ceiling(row.ActualHeight));
            var dpi = VisualTreeHelper.GetDpi(row);
            var bitmap = new RenderTargetBitmap((int)Math.Ceiling(w * dpi.DpiScaleX), (int)Math.Ceiling(h * dpi.DpiScaleY),
                dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
            bitmap.Render(row);
            bitmap.Freeze();
            var card = new Border
            {
                Width = w + 2,
                Height = h + 2,
                BorderThickness = new Thickness(1),
                Background = TryFindResource("MenuBackgroundBrush") as Brush,
                BorderBrush = TryFindResource("MenuBorderBrush") as Brush,
                Child = new Image { Source = bitmap, Width = w, Height = h },
            };
            card.Measure(new Size(w + 2, h + 2));
            card.Arrange(new Rect(0, 0, w + 2, h + 2));
            return card;
        }

        /// <summary>
        /// Puts an overflow tab into <paramref name="p"/>'s strip at the slot under
        /// <paramref name="stripLocal"/> and makes it the active tab. The strip keeps its length,
        /// so the tab at its far end goes into the list in exchange.
        /// </summary>
        internal void DropOverflowTabOnStrip(FilePane p, SearchTab t, Point stripLocal)
        {
            int from = p.Tabs.IndexOf(t);
            if (from < 0) return;
            int before = StripSlotIndex(p, stripLocal.X, t);
            var firstShown = p.Tabs.FirstOrDefault(x => x.IsStripVisible && !ReferenceEquals(x, t));
            int to = before > from ? before - 1 : before;
            if (to != from) p.Tabs.Move(from, to);

            // The run starts at whichever comes first, the dropped tab or the strip's old first
            // tab, so the tabs to the left of the drop stay where they were.
            p.TabWindow = firstShown is null ? to : Math.Min(to, p.Tabs.IndexOf(firstShown));
            FocusPane(p);      // Panes.cs
            SwitchToTab(t);    // Tabs.cs - the active tab is the one the strip always shows
            UpdateTabBar();
            CleanupTabTransforms();
        }

        /// <summary>
        /// Sends a strip tab into <paramref name="p"/>'s overflow list. Only while the pane has a
        /// list, and never the strip's last tab: the strip always shows at least one.
        /// </summary>
        internal void DropStripTabOnOverflow(FilePane p, SearchTab t)
        {
            if (p.TabOverflowBtn.Visibility != Visibility.Visible || !t.IsStripVisible) return;
            var shown = p.Tabs.Where(x => x.IsStripVisible).ToList();
            if (shown.Count < 2) return;

            FocusPane(p);
            if (ReferenceEquals(p.Active, t))
            {
                // The neighbor that slides into its place, the same choice closing a tab makes.
                int i = shown.IndexOf(t);
                SwitchToTab(i + 1 < shown.Count ? shown[i + 1] : shown[i - 1]);
                shown = p.Tabs.Where(x => x.IsStripVisible).ToList();
            }

            int cap = shown.Count;
            int from = p.Tabs.IndexOf(t);
            int start = p.Tabs.IndexOf(shown[0]);
            if (start > from) start--;                                     // indexes once t is lifted out
            start = Math.Max(0, Math.Min(start, p.Tabs.Count - 1 - cap));
            p.Tabs.Move(from, start + cap);                                // first place past the run
            p.TabWindow = start;
            UpdateTabBar();
            CleanupTabTransforms();
        }

        /// <summary>True while the pointer is over <paramref name="p"/>'s overflow chevron.</summary>
        private static bool OverOverflowChevron(FilePane p, MouseEventArgs e)
        {
            var chevron = p.TabOverflowBtn;
            if (chevron.Visibility != Visibility.Visible) return false;
            var at = e.GetPosition(chevron);
            return at.X >= 0 && at.Y >= 0 && at.X <= chevron.ActualWidth && at.Y <= chevron.ActualHeight;
        }

        /// <summary>
        /// The index in <paramref name="target"/>'s tabs that a drop at <paramref name="x"/> in its
        /// strip goes before. Only the tabs the strip shows count: the boundary is each one's
        /// middle, and past the last of them is the slot right after it. <paramref name="skip"/>
        /// leaves out the tab being dragged.
        /// </summary>
        internal static int StripSlotIndex(FilePane target, double x, SearchTab? skip)
        {
            SearchTab? last = null;
            foreach (var tab in target.Tabs)
            {
                if (!tab.IsStripVisible || ReferenceEquals(tab, skip)) continue;
                if (target.TabStrip.ItemContainerGenerator.ContainerFromItem(tab) is not FrameworkElement c || c.ActualWidth <= 0) continue;
                var slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(c);
                var left = c.TransformToAncestor(target.TabStrip).Transform(new Point(0, 0)).X
                           - (c.RenderTransform is TranslateTransform tt ? tt.X : 0);
                if (x < left + slot.Width / 2) return target.Tabs.IndexOf(tab);
                last = tab;
            }
            return last is null ? target.Tabs.Count : target.Tabs.IndexOf(last) + 1;
        }

        /// <summary>Where the caret for slot <paramref name="index"/> sits along the strip.</summary>
        private static double StripSlotX(FilePane target, int index)
        {
            FrameworkElement? Box(SearchTab tab) => tab.IsStripVisible
                ? target.TabStrip.ItemContainerGenerator.ContainerFromItem(tab) as FrameworkElement : null;
            double Left(FrameworkElement c) => c.TransformToAncestor(target.TabStrip).Transform(new Point(0, 0)).X
                                               - (c.RenderTransform is TranslateTransform tt ? tt.X : 0);

            if (index < target.Tabs.Count && Box(target.Tabs[index]) is { } at) return Left(at);
            for (int i = Math.Min(index, target.Tabs.Count) - 1; i >= 0; i--)
                if (Box(target.Tabs[i]) is { } prev) return Left(prev) + prev.ActualWidth;
            return 0;
        }
    }
}
