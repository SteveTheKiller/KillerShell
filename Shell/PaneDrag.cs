using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;

// Dragging a tab onto another pane, or onto an edge to give it a pane of its own. Partial of MainWindow.
//
// A tab is already self-contained: it owns its results, its history, its search config and,
// for a shell tab, a live pty. So a move is a move - take it out of one pane's collection and
// put it in another's. Nothing is rebuilt, which is what lets a running command carry on
// through the drag without noticing.
//
// The reorder-within-a-pane drag lives in Tabs.cs and is untouched; this only takes over when
// the drop would land somewhere else.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // How far off its own strip a tab can wander and still be reordering. Right beside the strip is also the
        // pane's nearest edge, and a hand that dips a little while reordering did not ask for a split.
        private const double ReorderSlack = 24;

        /// <summary>
        /// What letting go here would do with a tab of <paramref name="source"/>: join another pane, split one, or
        /// take a whole side of the window. Null where the drag is still the strip's own business, or means nothing.
        /// </summary>
        private PaneDrop<FilePane>? DropAt(FilePane source, MouseEventArgs e)
        {
            if (source.TabBar.Visibility == Visibility.Visible)
            {
                var strip = e.GetPosition(source.TabBar);
                if (strip.X >= 0 && strip.X <= source.TabBar.ActualWidth
                    && strip.Y >= -ReorderSlack && strip.Y <= source.TabBar.ActualHeight + ReorderSlack) return null;
            }
            return DropAt(source, e.GetPosition(PaneHost));
        }

        /// <summary>The same for a point among the panes, with the strip's own reordering out of the picture.</summary>
        internal PaneDrop<FilePane>? DropAt(FilePane source, Point at)
            => PaneDrop<FilePane>.Find(PaneHost.Tree, source, source.Tabs.Count == 1, at,
                new Rect(PaneHost.RenderSize), PaneBody, PaneTiles.Least, PaneTiles.LeastPane, PaneTiles.Gap);

        private Rect PaneBody(FilePane pane)
            => pane.ResultsPane.TransformToVisual(PaneHost).TransformBounds(new Rect(pane.ResultsPane.RenderSize));

        // ═══════════════════════════════════════════════════════════
        //  DRAG FEEDBACK
        // ═══════════════════════════════════════════════════════════
        // Within a strip the REAL tab slides under the pointer, which is feedback enough. Anywhere
        // else the tab is still parked in the strip it came from, and nothing follows the hand. So
        // a ghost takes over for the journey, the area the tab would fill is shaded, and over a
        // strip a caret shows the slot it would take.
        private bool _ghostShown;
        private Rect _previewAt = Rect.Empty;

        /// <summary>
        /// Called on every drag move. Shows the feedback while letting go would move the tab and hides it again the
        /// moment it would not, so a drag that wanders out and back hands control cleanly to the in-strip reorder.
        /// </summary>
        private void UpdateDragFeedback(SearchTab t, MouseEventArgs e, PaneDrop<FilePane>? drop)
        {
            if (drop == null) { HideDragFeedback(); return; }

            if (!_ghostShown)
            {
                _ghostShown = true;
                TabDragGhost.Source = TabSnapshot(TabContainer(t));
                DragLayer.Visibility = Visibility.Visible;
                Anim.FadeIn(DragLayer);          // Anim.cs
            }

            // Positioned by the same grab offset the in-strip drag uses, so the ghost sits
            // under the pointer exactly where the tab did when it was picked up.
            var p = e.GetPosition(DragLayer);
            Canvas.SetLeft(TabDragGhost, p.X - _tabGrabDX);
            Canvas.SetTop(TabDragGhost, p.Y - 10);

            ShowDrop(drop, e);
        }

        /// <summary>The tab as it looks when picked up, to carry about: a copy of its pixels, which stays put while the
        /// tab itself is drawn differently behind it.</summary>
        private FrameworkElement? TabSnapshot(FrameworkElement? tab)
        {
            if (tab is not { ActualWidth: > 0, ActualHeight: > 0 }) return tab;
            var scale = VisualTreeHelper.GetDpi(tab);
            var pixels = new System.Windows.Media.Imaging.RenderTargetBitmap((int)Math.Ceiling(tab.ActualWidth * scale.DpiScaleX),
                (int)Math.Ceiling(tab.ActualHeight * scale.DpiScaleY), scale.PixelsPerInchX, scale.PixelsPerInchY, PixelFormats.Pbgra32);
            var copy = new DrawingVisual();
            using (var draw = copy.RenderOpen())
                draw.DrawRectangle(new VisualBrush(tab) { Stretch = Stretch.None, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top }, null, new Rect(tab.RenderSize));
            pixels.Render(copy);
            pixels.Freeze();
            var picture = new System.Windows.Controls.Image { Source = pixels, Width = tab.ActualWidth, Height = tab.ActualHeight, Stretch = Stretch.Fill };
            picture.Measure(new Size(picture.Width, picture.Height));
            picture.Arrange(new Rect(0, 0, picture.Width, picture.Height));
            return picture;
        }

        /// <summary>Puts a picture under the pointer for a tab that is not in a strip: an overflow row (OverflowDrag.cs)
        /// or a lone tab (LoneTabGrip.cs).</summary>
        private void LiftGhost(FrameworkElement picture)
        {
            _ghostShown = true;
            TabDragGhost.Visibility = Visibility.Visible;
            TabDragGhost.Source = picture;
            DragLayer.Visibility = Visibility.Visible;
            Anim.FadeIn(DragLayer);   // Anim.cs
        }

        // The page whose tab is on the move, drawn live where it would land; null means the focused pane's.
        private FrameworkElement? _liveSource;

        // A strip whose tabs moved apart to make room, and where the room is.
        private FilePane? _partedPane;
        private int _partedAt = -1;

        /// <summary>Shows where the tab is really going. Over another strip that strip's tabs move apart and the tab
        /// sits in the gap. Anywhere else the tab grows into the place it would take, with its own page in it.</summary>
        private void ShowDrop(PaneDrop<FilePane> drop, MouseEventArgs e) => ShowDrop(drop, e.GetPosition);

        /// <summary>The drag's feedback for a pointer at <paramref name="at"/> in the pane area, as a drag of
        /// <paramref name="t"/> out of <paramref name="source"/> would show it. False where the strip's own reorder
        /// takes over. For the window tests, which have no mouse to hold.</summary>
        internal bool ShowDragAt(FilePane source, SearchTab t, Point at)
        {
            if (DropAt(source, at) is not { } drop) { HideDragFeedback(); return false; }
            if (!_ghostShown && TabSnapshot(TabContainer(t)) is { } picture) { _tabGrabDX = picture.Width / 2; LiftGhost(picture); }
            UpdateLayout();
            var onLayer = PaneHost.TranslatePoint(at, DragLayer);
            Canvas.SetLeft(TabDragGhost, onLayer.X - _tabGrabDX);
            Canvas.SetTop(TabDragGhost, onLayer.Y - 10);
            ShowDrop(drop, element => PaneHost.TranslatePoint(at, element));
            return true;
        }

        /// <summary>Ends what <see cref="ShowDragAt"/> showed.</summary>
        internal void EndDragPreview() => HideDragFeedback();

        private void ShowDrop(PaneDrop<FilePane> drop, Func<UIElement, Point> pointer)
        {
            TabDropCaret.Visibility = Visibility.Collapsed;
            if (drop is { Side: null, Pane: { } target } && OnStrip(target, pointer(target.TabStrip)) is { } slot)
            {
                HideDropPreview();
                TabDragGhost.Visibility = Visibility.Visible;
                TabDragGhost.Opacity = 1;   // in its slot it is the tab, as it will be
                PartStrip(target, slot, TabDragGhost.ActualWidth);
                var at = target.TabStrip.TransformToVisual(DragLayer).Transform(new Point(StripSlotX(target, slot), 0));   // OverflowDrag.cs
                Canvas.SetLeft(TabDragGhost, at.X);
                Canvas.SetTop(TabDragGhost, at.Y);
                return;
            }
            CloseStrip();
            TabDragGhost.Opacity = 0.82;
            if (_previewAt.IsEmpty)
            {
                // It grows out of the tab in the hand.
                double x = Canvas.GetLeft(TabDragGhost), y = Canvas.GetTop(TabDragGhost);
                if (!double.IsNaN(x) && !double.IsNaN(y)) _previewAt = new Rect(x, y, Math.Max(1, TabDragGhost.ActualWidth), Math.Max(1, TabDragGhost.ActualHeight));
                foreach (var (property, value) in new[] { (Canvas.LeftProperty, _previewAt.X), (Canvas.TopProperty, _previewAt.Y), (WidthProperty, _previewAt.Width), (HeightProperty, _previewAt.Height) })
                    if (!_previewAt.IsEmpty) { TabDropPreview.BeginAnimation(property, null); TabDropPreview.SetValue(property, value); }
            }
            var page = _liveSource ?? Pane.ResultsPane;
            if (TabDropLive.Background is not VisualBrush { Visual: var shown } || !ReferenceEquals(shown, page))
                TabDropLive.Background = new VisualBrush(page) { Stretch = Stretch.UniformToFill, AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top };
            TabDropTint.Opacity = 0.12;
            TabDragGhost.Visibility = Visibility.Hidden;
            ShowDropPreview(drop.Preview);
        }

        /// <summary>The slot under a point on a strip that is showing, or null off it.</summary>
        private static int? OnStrip(FilePane target, Point strip)
            => target.TabBar.Visibility == Visibility.Visible && strip.Y >= 0 && strip.Y <= target.TabBar.ActualHeight
                ? InsertIndexForPoint(target, strip) : null;

        /// <summary>Moves the tabs from <paramref name="slot"/> on along by <paramref name="room"/>, sliding.</summary>
        private void PartStrip(FilePane target, int slot, double room)
        {
            if (ReferenceEquals(_partedPane, target) && _partedAt == slot) return;
            if (!ReferenceEquals(_partedPane, target)) CloseStrip();
            _partedPane = target;
            _partedAt = slot;
            for (int i = 0; i < target.Tabs.Count; i++)
            {
                if (!target.Tabs[i].IsStripVisible || target.TabStrip.ItemContainerGenerator.ContainerFromItem(target.Tabs[i]) is not FrameworkElement c) continue;
                if (c.RenderTransform is not TranslateTransform move) c.RenderTransform = move = new TranslateTransform();
                move.BeginAnimation(TranslateTransform.XProperty, new DoubleAnimation(i >= slot ? room : 0, new Duration(TimeSpan.FromMilliseconds(120)))
                    { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        /// <summary>Puts a parted strip's tabs back.</summary>
        private void CloseStrip()
        {
            if (_partedPane is not { } target) return;
            _partedPane = null;
            _partedAt = -1;
            foreach (var tab in target.Tabs)
                if (target.TabStrip.ItemContainerGenerator.ContainerFromItem(tab) is FrameworkElement { RenderTransform: TranslateTransform move })
                {
                    move.BeginAnimation(TranslateTransform.XProperty, null);
                    move.X = 0;
                }
        }

        internal void ShowDropPreview(Rect place)
        {
            // A pane at the window's edge is drawn short of its place by that inset, so the shade stops there too.
            var (left, right) = PaneEdgeInsets();   // Tiling.cs
            if (place.Left > 0.5) left = 0;
            if (place.Right < PaneHost.ActualWidth - 0.5) right = 0;
            place = new Rect(place.X + left, place.Y, Math.Max(0, place.Width - left - right), place.Height);

            var at =PaneHost.TransformToVisual(DragLayer).TransformBounds(place);
            if (at == _previewAt) return;
            bool slide = !_previewAt.IsEmpty;
            _previewAt = at;
            TabDropPreview.Visibility = Visibility.Visible;
            foreach (var (property, value) in new[]
            {
                (Canvas.LeftProperty, at.X), (Canvas.TopProperty, at.Y),
                (WidthProperty, at.Width), (HeightProperty, at.Height),
            })
            {
                // Glides from one place to the next, so the eye can follow which one is meant.
                if (!slide) { TabDropPreview.BeginAnimation(property, null); TabDropPreview.SetValue(property, value); continue; }
                TabDropPreview.BeginAnimation(property, new DoubleAnimation(value, new Duration(TimeSpan.FromMilliseconds(90)))
                    { EasingFunction = new QuadraticEase { EasingMode = EasingMode.EaseOut } });
            }
        }

        private void ShowDropCaret(FilePane target, MouseEventArgs e)
        {
            var strip = e.GetPosition(target.TabStrip);
            bool onStrip = target.TabBar.Visibility == Visibility.Visible
                           && strip.Y >= 0 && strip.Y <= target.TabBar.ActualHeight;

            if (!onStrip)
            {
                TabDropCaret.Visibility = Visibility.Collapsed;
                return;
            }

            PositionDropCaret(target, strip);
        }

        /// <summary>
        /// Same insertion math as <see cref="InsertIndexFor"/>, but from a point already
        /// expressed in the target's own TabStrip-local coordinates rather than a live
        /// MouseEventArgs - what a CROSS-WINDOW hover has (TabHandoff.cs), since the pointer
        /// dragging the tab is not in this process's input stream at all.
        /// </summary>
        internal static int InsertIndexForPoint(FilePane target, Point p)
        {
            if (target.TabBar.Visibility != Visibility.Visible) return target.Tabs.Count;
            if (p.Y < 0 || p.Y > target.TabBar.ActualHeight) return target.Tabs.Count;

            // The tabs the strip shows, not all of them: with some in the overflow list, dividing
            // the strip by every tab put the slot several tabs off (OverflowDrag.cs).
            return StripSlotIndex(target, p.X, null);
        }

        /// <summary>
        /// Positions and shows TabDropCaret at the insertion point implied by
        /// <paramref name="stripLocal"/> in <paramref name="target"/>'s own strip - the shared
        /// core of the in-process ghost-drag caret (ShowDropCaret above) and the cross-window
        /// incoming-hover caret (TabHandoff.cs ShowIncomingDropCaret). Caller is responsible for
        /// DragLayer's own visibility and for the on/off-strip check.
        /// </summary>
        private void PositionDropCaret(FilePane target, Point stripLocal)
        {
            int idx = InsertIndexForPoint(target, stripLocal);

            var at = target.TabStrip.TransformToVisual(DragLayer)
                                    .Transform(new Point(StripSlotX(target, idx), 0));   // OverflowDrag.cs

            Canvas.SetLeft(TabDropCaret, at.X - 1);
            Canvas.SetTop(TabDropCaret, at.Y);
            TabDropCaret.Height = Math.Max(4, target.TabBar.ActualHeight);
            TabDropCaret.Visibility = Visibility.Visible;
        }

        private void HideDragFeedback()
        {
            if (!_ghostShown) return;
            _ghostShown = false;
            _liveSource = null;
            CloseStrip();
            TabDragGhost.Source = null;
            TabDragGhost.Visibility = Visibility.Visible;
            TabDragGhost.Opacity = 0.82;
            TabDropLive.Background = null;
            TabDropTint.Opacity = 0.2;
            DragLayer.Visibility = Visibility.Collapsed;
            TabDropCaret.Visibility = Visibility.Collapsed;
            HideDropPreview();
        }

        private void HideDropPreview()
        {
            TabDropPreview.Visibility = Visibility.Collapsed;
            _previewAt = Rect.Empty;
        }

        // ═══════════════════════════════════════════════════════════
        //  THE DROP
        // ═══════════════════════════════════════════════════════════
        /// <summary>Carries out a drop. The focused pane is the one the tab came from.</summary>
        internal void DropTab(SearchTab t, PaneDrop<FilePane> drop, MouseEventArgs e)
        {
            if (drop.Side is not { } side) { MoveTabToPaneAt(t, drop.Pane!, InsertIndexFor(drop.Pane!, e)); return; }

            var source = Pane;
            // A pane's only tab takes its pane along: there is nothing to leave behind.
            if (source.Tabs.Count == 1)
            {
                ChangeTiles(tree => { tree.Remove(source); Add(tree, source); });
                CleanupTabTransforms();
                return;
            }

            var pane = SparePane();          // Tiling.cs
            CopyPaneSettings(source, pane);
            ChangeTiles(tree => Add(tree, pane));
            MoveTabToPaneAt(t, pane, 0);
            PaintNewPane();

            void Add(PaneTree<FilePane> tree, FilePane added)
            {
                if (drop.Pane == null) tree.SplitEdge(side, added);
                else tree.Split(drop.Pane, side, added);
            }
        }

        /// <summary>
        /// Moves a tab into another pane at a known position: the drag above, and the tab card's Next pane
        /// button, which appends. The focused pane is the source. A pane left with nothing in it closes.
        /// </summary>
        private void MoveTabToPaneAt(SearchTab t, FilePane target, int insert)
        {
            var source = Pane;
            if (ReferenceEquals(source, target)) return;

            bool wasActive = ReferenceEquals(source.Active, t);
            int wasAt = source.Tabs.IndexOf(t);
            // The search boxes belong to the window, so what is typed in them goes with the tab it was typed for.
            if (wasActive) CaptureTab(t);

            // The control has to leave the old pane's slot BEFORE the tab does. A
            // TerminalControl can only have one visual parent, and leaving it parented to the
            // pane it is departing would throw the moment the new pane tried to show it.
            if (t.Term != null && ReferenceEquals(source.TerminalSlot.Content, t.Term))
                source.TerminalSlot.Content = null;

            source.Tabs.Remove(t);
            target.Tabs.Insert(Math.Min(insert, target.Tabs.Count), t);

            if (source.Tabs.Count == 0)
            {
                ClosePane(source, focusNext: false);   // Tiling.cs
                // Quiet: the boxes still show the moved tab's search, which the pane passed on the way must not take.
                FocusPaneQuiet(target);
            }
            else if (wasActive)
            {
                FocusPaneQuiet(source);
                // The neighbor that slid into the gap, the same choice closing a tab makes.
                ActivateTab(source.Tabs[Math.Min(wasAt, source.Tabs.Count - 1)]);
            }

            LandOn(target, t);
        }

        /// <summary>Make the moved tab the active, focused one in its new home.</summary>
        private void LandOn(FilePane target, SearchTab t)
        {
            FocusPane(target);                // Panes.cs - the tab you just moved is the one
            ActivateTab(t);                   // you are looking at
            UpdateTabBar();                   // Tabs.cs - corner rounding and edge ownership
            CleanupTabTransforms();           // drop the drag offset the grabbed tab still has
        }

        /// <summary>
        /// Where in the target strip the drop belongs. Dropping on the tab bar inserts at the
        /// position under the pointer; dropping anywhere else in the pane appends, because
        /// there is no position being pointed at.
        /// </summary>
        // Rounded, so the boundary is the midpoint of a tab rather than its left edge - dropping
        // on the right half of a tab means "after this one" (InsertIndexForPoint, above).
        private static int InsertIndexFor(FilePane target, MouseEventArgs e)
            => InsertIndexForPoint(target, e.GetPosition(target.TabStrip));
    }
}
