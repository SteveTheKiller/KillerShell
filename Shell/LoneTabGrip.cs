using KillerShell.Controls;
using KillerShell.Models;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// The grip of a pane with a single tab. Partial of MainWindow.
//
// A lone tab has no strip (Tabs.cs ShowsTabBar), and among tiled panes that tab is still what the pane is moved by.
// So a small lip comes out of the edge its strip would be on while the pointer rests there, and it answers the mouse
// as the tab would: it drags to another pane, to an edge, to another window or out of this one, a right click opens
// the tab's card and a middle click closes it. It lies over the pane, so nothing moves when it comes and goes.
//
// With one pane there is nowhere for the tab to go, and no lip.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // How close to the edge brings the lip out, and how far from it the pointer may wander before it goes back.
        private const double GripReach = 16;
        private const double GripLeash = 32;
        private const double GripRadius = 5;

        // A pointer on its way across the edge to the bar behind it does not bring the lip out.
        private static readonly TimeSpan GripRest = TimeSpan.FromMilliseconds(60);

        private DispatcherTimer? _gripRest;
        private FilePane? _gripWaiting;

        private FilePane? _gripPane;
        private SearchTab? _gripTab;
        private Point _gripStart;
        private bool _gripDragging;

        /// <summary>True for a pane whose one tab can be moved but has no strip to be held by.</summary>
        internal bool HasLoneTabGrip(FilePane p)
            => Tiled && p.Tabs.Count == 1 && p.TabBar.Visibility != Visibility.Visible && PaneHost.Tree.Panes.Contains(p);

        private void WireLoneTabGrip(FilePane p)
        {
            var grip = p.LoneTabGrip;
            // Watched from the pane and never handled, so the bar along that edge keeps every click and hover it had.
            p.PreviewMouseMove += (_, e) => FollowGripPointer(p, e.GetPosition(p.ResultsPane));
            p.MouseLeave += (_, _) => PutGripAway(p);
            grip.ContextMenu.Closed += (_, _) => FollowGripPointer(p, Mouse.GetPosition(p.ResultsPane));

            grip.MouseLeftButtonDown += (_, e) => Grip_Down(p, e);
            grip.MouseMove += (_, e) => Grip_Move(e);
            grip.MouseLeftButtonUp += (_, e) => Grip_Up(e);
            grip.LostMouseCapture += (_, _) => EndGripDrag();
            grip.MouseDown += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle || grip.DataContext is not SearchTab t) return;
                e.Handled = true;
                PutGripAway(p);
                CloseTab(t);   // Tabs.cs
            };
        }

        /// <summary>Brings the lip out or puts it back for a pointer at <paramref name="at"/> on the pane's page.</summary>
        internal void FollowGripPointer(FilePane p, Point at)
        {
            if (_gripPane != null || p.LoneTabGrip.ContextMenu.IsOpen) return;
            bool shown = p.LoneTabGrip.Visibility == Visibility.Visible;
            double fromEdge = TabsAtBottom ? p.ResultsPane.ActualHeight - at.Y : at.Y;
            // The pointer in the gap above the pane counts as being on its edge (FilePane.RoomAbove).
            if (fromEdge < 0 && fromEdge >= -1 - p.RoomAbove && !TabsAtBottom) fromEdge = 0;
            // A pane along the window's top edge in compact mode shares it with the window's resize border, where the
            // pointer belongs to Windows and the pane hears nothing. The lip's reach starts below that border.
            double lost = 0;
            if (!TabsAtBottom && WindowState != WindowState.Maximized
                && System.Windows.Shell.WindowChrome.GetWindowChrome(this) is { } chrome)
                lost = Math.Max(0, chrome.ResizeBorderThickness.Top - p.ResultsPane.TranslatePoint(new Point(0, 0), this).Y);
            bool near = at.X >= 0 && at.X <= p.ResultsPane.ActualWidth
                && fromEdge >= -1 && fromEdge <= lost + (shown ? GripLeash : GripReach);
            // A drag that began somewhere else has the mouse, and is not looking for a tab.
            if (!near || !HasLoneTabGrip(p) || Mouse.Captured != null) { PutGripAway(p); return; }
            if (shown || ReferenceEquals(_gripWaiting, p)) return;

            _gripWaiting = p;
            if (_gripRest == null)
            {
                _gripRest = new DispatcherTimer(DispatcherPriority.Input) { Interval = GripRest };
                _gripRest.Tick += (_, _) =>
                {
                    _gripRest.Stop();
                    var waiting = _gripWaiting;
                    _gripWaiting = null;
                    if (waiting != null) ShowLoneTabGrip(waiting);
                };
            }
            _gripRest.Stop();
            _gripRest.Start();
        }

        private void ShowLoneTabGrip(FilePane p)
        {
            if (!HasLoneTabGrip(p)) return;
            var grip = p.LoneTabGrip;
            grip.DataContext = p.Tabs[0];
            double soft = FlatChrome ? 0 : GripRadius;
            grip.VerticalAlignment = TabsAtBottom ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            grip.CornerRadius = TabsAtBottom ? new CornerRadius(soft, soft, 0, 0) : new CornerRadius(0, 0, soft, soft);
            grip.BorderThickness = TabsAtBottom ? new Thickness(1, 1, 1, 0) : new Thickness(1, 0, 1, 1);
            grip.Margin = p.ResultsPane.Margin;
            grip.Visibility = Visibility.Visible;
            Anim.FadeIn(grip);   // Anim.cs
        }

        private void PutGripAway(FilePane p)
        {
            if (ReferenceEquals(_gripWaiting, p)) { _gripWaiting = null; _gripRest?.Stop(); }
            if (ReferenceEquals(_gripPane, p) || p.LoneTabGrip.ContextMenu.IsOpen) return;
            p.LoneTabGrip.Visibility = Visibility.Collapsed;
        }

        // ---- The drag ----

        private void Grip_Down(FilePane p, MouseButtonEventArgs e)
        {
            if (p.LoneTabGrip.DataContext is not SearchTab t || !p.Tabs.Contains(t)) return;
            e.Handled = true;
            _gripPane = p;
            _gripTab = t;
            _gripStart = e.GetPosition(DragLayer);
            _gripDragging = false;
            if (!p.LoneTabGrip.CaptureMouse()) EndGripDrag();
        }

        private void Grip_Move(MouseEventArgs e)
        {
            if (_gripPane is not { } p || _gripTab is not { } t) return;
            e.Handled = true;
            var at = e.GetPosition(DragLayer);
            if (!_gripDragging)
            {
                if (Math.Abs(at.X - _gripStart.X) < SystemParameters.MinimumHorizontalDragDistance
                    && Math.Abs(at.Y - _gripStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                _gripDragging = true;
                var picture = LoneTabPicture(t);
                _tabGrabDX = picture.Width / 2;
                LiftGhost(picture);   // PaneDrag.cs
            }
            Canvas.SetLeft(TabDragGhost, at.X - _tabGrabDX);
            Canvas.SetTop(TabDragGhost, at.Y - 10);
            if (DropAt(p, e) is { } drop) ShowDrop(p, t, drop, e);   // PaneDrag.cs
            else { HideDropPreview(); CloseStrip(); TabDragGhost.Visibility = Visibility.Visible; TabDropCaret.Visibility = Visibility.Collapsed; }
            UpdateCrossWindowHover(e);   // TabHandoff.cs
        }

        private void Grip_Up(MouseButtonEventArgs e)
        {
            if (_gripPane is not { } p || _gripTab is not { } t) return;
            e.Handled = true;
            bool dragged = _gripDragging;
            EndGripDrag();
            FocusPane(p);   // Panes.cs: a click picks the pane, and a move starts from the focused one
            if (!dragged || !p.Tabs.Contains(t)) return;
            if (DropAt(p, e) is { } drop) DropTab(t, drop, e);   // PaneDrag.cs
            else if (OutsideWindow(e)) DropOutsideWindow(t, e);   // TabTearOut.cs
        }

        // Also how a drag ends that Alt+Tab or another window took the mouse from: the tab stays where it is.
        private void EndGripDrag()
        {
            if (_gripPane is not { } p) return;
            _gripPane = null;
            _gripTab = null;
            _gripDragging = false;
            p.LoneTabGrip.ReleaseMouseCapture();
            HideDragFeedback();        // PaneDrag.cs
            ClearCrossWindowHover();   // TabHandoff.cs
            PutGripAway(p);
        }

        // There is no tab on screen to lift, so the ghost is its icon and title on the active tab's surface.
        private Border LoneTabPicture(SearchTab t)
        {
            var row = new DockPanel { Margin = new Thickness(8, 0, 8, 0), FlowDirection = FlowDirection };
            var icon = OverflowRowIcon(t);   // Tabs.cs
            icon.Margin = new Thickness(0, 0, 6, 0);
            icon.VerticalAlignment = VerticalAlignment.Center;
            row.Children.Add(icon);
            row.Children.Add(new TextBlock
            {
                Text = t.Title,
                FontFamily = FontFamily,
                FontSize = 12,
                Foreground = TryFindResource("TextBrush") as Brush,
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
            });
            var card = new Border
            {
                Width = 160,
                Height = 26,
                BorderThickness = new Thickness(1),
                Background = TryFindResource("MenuBackgroundBrush") as Brush,
                BorderBrush = TryFindResource("MenuBorderBrush") as Brush,
                Child = row,
            };
            card.Measure(new Size(card.Width, card.Height));
            card.Arrange(new Rect(0, 0, card.Width, card.Height));
            return card;
        }
    }
}
