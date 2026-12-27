using KillerShell.Controls;
using System;
using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Models;

using KillerShell.Shell;

namespace KillerShell
{
    // Code-behind for one results pane (FilePane.xaml).
    //
    // The pane owns MARKUP AND NOTHING ELSE. Every handler below is a one-line forward to the
    // window, because the logic is the same whichever pane raised it and duplicating any of it
    // here is exactly what the extraction was for.
    //
    // The forwarders exist because WPF resolves a handler name against the class that declares
    // the XAML. Moving the markup out of MainWindow.xaml therefore moved every Click and
    // MouseDown with it, and the only way back to the window's handlers is through this file.
    // MainWindow's handlers are `internal` rather than `private` for the same reason.
    public partial class FilePane : UserControl
    {
        public FilePane()
        {
            InitializeComponent();
            TabGlide.Follow(TabStrip);   // tabs slide to their new places (TabGlide.cs)

            // Clicking anywhere in a pane makes it the one every command acts on. Preview, so
            // it lands before the click is handled by whatever was actually hit - a button in
            // this pane must not run against the other pane's tab.
            // The mouse Back/Forward buttons are handled once, on release, by the window hook
            // (Chrome.cs WndProc); this only points that hook at the pane under the pointer.
            PreviewMouseDown += (_, _) => Owner.FocusPane(this);

            // Under a fractional app scale the pane's side edges land between device pixels and
            // its rounded corners smear on one side and not the other; see SnapPaneSidesToPixels.
            // LayoutUpdated covers moves that change no size. The size, visibility and scale
            // hooks queue a snap of their own as well, so a pane never keeps a stale position
            // when that notification arrives late or not at all: a hidden pane skips the snap,
            // and showing it again need not run another layout pass.
            PaneStack.LayoutUpdated += (_, _) => SnapPaneSidesToPixels();
            PaneStack.SizeChanged += (_, _) => QueueSnap();
            ResultsPane.SizeChanged += (_, _) => QueueSnap();
            PaneStack.IsVisibleChanged += (_, _) => QueueSnap();

            // Every tile/row/card DataTemplate reaches ViewState through ResultsList.Tag rather
            // than a RelativeSource walk up to this UserControl, or the icons fail to load.
            // RelativeSource AncestorType=local:FilePane is what the first cut
            // of the per-pane view-state change used, and it left every icon blank: the bindings
            // reaching DIRECT, non-templated descendants (DetailsHeader) resolved fine, but the
            // ones inside the ListBox's item templates - realized and recycled by the custom
            // VirtualizingWrapPanel/VirtualizingStackPanel - never did, so TileArt.Size stayed at
            // its 0 default and TileArt.OnChanged's own `size <= 0` guard blanked every image.
            // ResultsList itself is the shallow, non-recycled ancestor every item container sits
            // under regardless of virtualization, and Tag is a plain DependencyProperty a
            // RelativeSource binding can reach the same reliable way {Binding X, Source=...} used
            // to reach the old static ResultsViewState.Current.
            ResultsList.Tag = ViewState;
            ResultsList.SizeChanged += (_, _) => Owner.UpdateColumnFit();

            // ScrollChanged is routed, so one handler sees the large viewport inside whichever
            // tab is currently visible: the file list, editor, a DataGrid, Performance, etc.
            // Small nested controls are ignored below. This drives the shared edge fades and the
            // true-end-only bottom rule without every tab implementing its own copy.
            PaneContent.AddHandler(ScrollViewer.ScrollChangedEvent,
                new ScrollChangedEventHandler(PaneScroller_ScrollChanged), handledEventsToo: true);
        }

        // ---- The gap above the pane in compact mode (Shell/TitleTabs.cs) ----

        private double _roomAbove;

        /// <summary>The gap between this pane and the top of the window, 0 for a pane that isn't along it. The edge of
        /// the screen stops the pointer there, so the gap answers the mouse as the pane's own top row does: a tab, the
        /// empty part of the strip, or the edge a lone tab's lip comes out of.</summary>
        internal double RoomAbove
        {
            get => _roomAbove;
            set
            {
                if (_roomAbove == value) return;
                _roomAbove = value;
                InvalidateVisual();
            }
        }

        /// <summary>Whether a height measured from the top of the tab strip is on the strip, the gap above included.</summary>
        internal bool OnStripRow(double y) => y >= -_roomAbove && y <= TabBar.ActualHeight;

        protected override void OnRender(DrawingContext drawingContext)
        {
            base.OnRender(drawingContext);
            // Unseen, but the mouse finds only what is drawn.
            if (_roomAbove > 0) drawingContext.DrawRectangle(Brushes.Transparent, null, new Rect(0, -_roomAbove, ActualWidth, _roomAbove));
        }

        protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters)
        {
            Point at = hitTestParameters.HitPoint;
            return at.Y < 0 && InputHitTest(new Point(at.X, 1)) is Visual under
                ? new PointHitTestResult(under, at) : base.HitTestCore(hitTestParameters);
        }

        /// <summary>
        /// Lands the pane's left and right edges on whole device pixels under the app scale
        /// (AppScale.cs ScaleHost.LayoutTransform). Layout rounding works in the element's own
        /// units and knows nothing about a LayoutTransform above it, so at 1.1 a pane 900 wide
        /// starting at x=46 spans 50.6 to 1040.6 device pixels: its left stroke and corner arcs
        /// come out as two half-tone columns while the right side happens to fall crisp, or the
        /// other way round, depending on the window width. That is the "lopsided corners" at any
        /// scale but 1:1. A render transform nudges the pane sideways by the sub-pixel remainder
        /// and stretches it by the fraction of a pixel that makes its width whole, which is under
        /// a tenth of a percent and invisible, without touching layout, so nothing re-measures and
        /// nothing can loop. Only the horizontal axis is snapped: the top and bottom edges are
        /// shared with the tab band, and moving them would open a hairline at the tab join. The
        /// band and the close-fade ghost get the same nudge so the strip stays flush with the
        /// pane's sides.
        /// </summary>
        private bool _snapQueued;

        /// <summary>Runs the device-pixel snap once the current layout settles, forced even if
        /// the position looks unchanged. Called by MainWindow when the app scale or the tree's
        /// side changes, either of which can move the pane without resizing it.</summary>
        internal void QueueSnap()
        {
            _snapLastOffset = double.NaN;
            if (_snapQueued) return;
            _snapQueued = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded, (Action)(() =>
            {
                _snapQueued = false;
                SnapPaneSidesToPixels();
            }));
        }

        private PresentationSource? _snapSource;
        private Matrix _snapLastMatrix;
        private double _snapLastOffset = double.NaN, _snapLastWidth = double.NaN;

        private void SnapPaneSidesToPixels()
        {
            // LayoutUpdated fires after every layout pass anywhere in the window, for both panes,
            // so the common case has to be cheap: a hidden pane does nothing, the presentation
            // source is looked up once per attach, and an unchanged position stops after one
            // transform.
            if (!PaneStack.IsVisible) return;
            if (_snapSource?.RootVisual == null || _snapSource.IsDisposed)
                _snapSource = PresentationSource.FromVisual(PaneStack);
            if (_snapSource?.RootVisual is not Visual root || _snapSource.CompositionTarget == null) return;
            if (PaneStack.TransformToAncestor(root) is not Transform toRoot) return;
            Matrix toDevice = toRoot.Value;
            toDevice.Append(_snapSource.CompositionTarget.TransformToDevice);
            double offsetX = VisualTreeHelper.GetOffset(ResultsPane).X, paneWidth = ResultsPane.ActualWidth;
            if (toDevice == _snapLastMatrix && offsetX == _snapLastOffset && paneWidth == _snapLastWidth) return;
            _snapLastMatrix = toDevice;
            _snapLastOffset = offsetX;
            _snapLastWidth = paneWidth;
            double sx = toDevice.M11;
            // A rotated or sheared host has no straight edges to snap; 1:1 needs none.
            if (toDevice.M12 != 0 || toDevice.M21 != 0 || sx <= 0 || Math.Abs(sx - Math.Round(sx)) < 0.0005)
            {
                ClearSnap(ResultsPane); ClearSnap(PaneShadow); ClearSnap(TabBar); ClearSnap(TabFadeGhost);
                return;
            }
            Vector offset = VisualTreeHelper.GetOffset(ResultsPane);
            double width = ResultsPane.ActualWidth;
            if (width <= 0) return;
            double left = toDevice.Transform(new Point(offset.X, 0)).X;
            double right = toDevice.Transform(new Point(offset.X + width, 0)).X;
            double snappedLeft = Math.Round(left), snappedRight = Math.Round(right);
            if (snappedRight - snappedLeft < 1) return;
            double shift = (snappedLeft - left) / sx;
            double stretch = (snappedRight - snappedLeft) / (right - left);
            ApplySnap(ResultsPane, shift, stretch);
            ApplySnap(PaneShadow, shift, stretch);
            ApplySnap(TabFadeGhost, shift, stretch);
            // The band shares the pane's side margins, so the same correction lands its edges.
            ApplySnap(TabBar, shift, stretch);
        }

        private static void ApplySnap(FrameworkElement element, double shift, double stretch)
        {
            if (element.RenderTransform is TransformGroup group && group.Children.Count == 2
                && group.Children[0] is ScaleTransform scale && group.Children[1] is TranslateTransform move)
            {
                if (Math.Abs(scale.ScaleX - stretch) > 1e-6) scale.ScaleX = stretch;
                if (Math.Abs(move.X - shift) > 1e-6) move.X = shift;
                return;
            }
            element.RenderTransformOrigin = new Point(0, 0);
            element.RenderTransform = new TransformGroup
            {
                Children = { new ScaleTransform(stretch, 1), new TranslateTransform(shift, 0) }
            };
        }

        private static void ClearSnap(FrameworkElement element)
        {
            if (element.RenderTransform is TransformGroup) element.RenderTransform = Transform.Identity;
        }

        // Same rule as UnclippedGrid: a zoom-rounded arrange must not cut off the pane shadow.
        protected override Geometry? GetLayoutClip(Size layoutSlotSize)
            => ClipToBounds ? base.GetLayoutClip(layoutSlotSize) : null;

        private ScrollViewer? _paneScroller;
        private Brush? _paneScrollerOriginalMask;
        private LinearGradientBrush? _paneFadeMask;
        private LinearGradientBrush? _paneSideFadeMask;
        private UIElement? _paneFadeViewport;
        private UIElement? _paneSideFadeHost;
        private bool _paneUsesShadow;

        /// <summary>True while the tabs sit below a list that has more below: the active tab then shows the cut-off
        /// row carrying on into its face (tabListPeek).</summary>
        public static readonly DependencyProperty HasBottomTabPeekProperty = DependencyProperty.Register(
            nameof(HasBottomTabPeek), typeof(bool), typeof(FilePane),
            new PropertyMetadata(false, (d, _) => ((FilePane)d).ApplyBottomTabPeek()));
        public bool HasBottomTabPeek => (bool)GetValue(HasBottomTabPeekProperty);

        // The list's own bottom cue steps aside while TabScrollShadow draws the shadow on through the active tab,
        // so the two never stack and the shade never stops dead at the join. Set on the scroller, not the pane,
        // so the details panel keeps its cue.
        private ScrollViewer? _cueHiddenOn;

        private void ApplyBottomTabPeek()
        {
            bool on = HasBottomTabPeek;
            if (_cueHiddenOn != null && (!on || !ReferenceEquals(_cueHiddenOn, _paneScroller)))
            {
                _cueHiddenOn.Resources.Remove("ScrollBottomCueBrush");
                _cueHiddenOn = null;
            }
            if (on && _paneScroller != null && _cueHiddenOn == null)
            {
                _paneScroller.Resources["ScrollBottomCueBrush"] = Brushes.Transparent;
                _cueHiddenOn = _paneScroller;
            }
            TabScrollShadow.Visibility = on ? Visibility.Visible : Visibility.Collapsed;
            if (!on) return;
            UpdateBottomTabPeek();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                (Action)UpdateBottomTabPeek);
        }

        /// <summary>
        /// Points the active bottom tab's tabListPeek at the rows just below the list's viewport. Until the tab's
        /// container exists there is nothing to paint, and the Loaded pass that follows finds it.
        /// </summary>
        internal void UpdateBottomTabPeek()
        {
            if (!HasBottomTabPeek) return;
            UpdateTabScrollShadow();
            if (Active == null) return;
            if (TabStrip.ItemContainerGenerator.ContainerFromItem(Active) is FrameworkElement container
                && FindNamedBorder(container, "tabListPeek") is Border peek)
                UpdateTabListPeek(peek);
        }

        /// <summary>The list's bottom cue height, which the overlay's fade starts above the band.</summary>
        private const double ScrollShadowReach = 28;

        /// <summary>
        /// Lays out TabScrollShadow (FilePane.xaml): one gradient from 28px above the pane's
        /// foot to the active tab's foot, clipped to the list's foot and the tab's face. Both
        /// pieces are measured in the pane stack's own coordinates, so they line up with the
        /// pane border and the tab wherever the frame, the zoom or the margins put them. The
        /// active tab is upside down at the bottom (TabPlacement.cs), so its TopLeft and
        /// TopRight radii are the ones that show at its foot. Until the tab's container exists
        /// the list's foot alone is shaded, and the Loaded pass that follows adds the tab.
        /// </summary>
        private void UpdateTabScrollShadow()
        {
            if (!HasBottomTabPeek || ResultsPane.ActualHeight <= 0 || !ResultsPane.IsDescendantOf(PaneStack)) return;

            Rect pane = ResultsPane.TransformToAncestor(PaneStack).TransformBounds(new Rect(ResultsPane.RenderSize));
            double top = pane.Bottom - ScrollShadowReach;
            Thickness stroke = ResultsPane.BorderThickness;
            CornerRadius paneRadius = ResultsPane.CornerRadius;
            Geometry clip = PickerBorder.RoundedGeometry(
                new Rect(pane.X + stroke.Left, 0, Math.Max(0, pane.Width - stroke.Left - stroke.Right), ScrollShadowReach),
                new Size(0, 0), new Size(0, 0),
                new Size(Math.Max(0, paneRadius.BottomRight - stroke.Right / 2), paneRadius.BottomRight),
                new Size(Math.Max(0, paneRadius.BottomLeft - stroke.Left / 2), paneRadius.BottomLeft));
            double bottom = pane.Bottom;

            if (Active != null
                && TabStrip.ItemContainerGenerator.ContainerFromItem(Active) is FrameworkElement container
                && FindNamedBorder(container, "tabBd") is Border face && face.ActualHeight > 0 && face.IsDescendantOf(PaneStack))
            {
                Rect tab = face.TransformToAncestor(PaneStack).TransformBounds(new Rect(face.RenderSize));
                tab.Offset(0, -top);
                CornerRadius tabRadius = face.CornerRadius;
                Geometry tabFace = PickerBorder.RoundedGeometry(tab, new Size(0, 0), new Size(0, 0),
                    new Size(tabRadius.TopRight, tabRadius.TopRight), new Size(tabRadius.TopLeft, tabRadius.TopLeft));
                clip = new CombinedGeometry(GeometryCombineMode.Union, clip, tabFace);
                bottom = Math.Max(bottom, tab.Bottom + top);
            }

            clip.Freeze();
            var margin = new Thickness(0, top, 0, 0);
            if (TabScrollShadow.Margin != margin) TabScrollShadow.Margin = margin;
            double height = Math.Max(0, bottom - top);
            if (TabScrollShadow.Height != height) TabScrollShadow.Height = height;
            TabScrollShadow.Clip = clip;
        }

        /// <summary>
        /// Paints the active bottom tab's tabListPeek (FilePane.xaml) with the strip of the list
        /// panel that lies just below the viewport, one to one and at the same x as the rows
        /// above, so the row the list's foot cuts through carries on into the tab. The panel,
        /// not the ScrollContentPresenter, is the brush's visual: the presenter clips to its
        /// viewport and a VisualBrush honours that clip, which would leave the tab blank.
        /// </summary>
        private void UpdateTabListPeek(Border peek)
        {
            if (_paneScroller == null || peek.ActualHeight <= 0 || peek.ActualWidth <= 0
                || FindViewportPresenter(_paneScroller) is not ScrollContentPresenter presenter
                || presenter.Content is not UIElement content || !content.IsDescendantOf(PaneStack)
                || !peek.IsDescendantOf(PaneStack))
            {
                peek.Background = null;
                return;
            }
            Visual panel = VisualTreeHelper.GetChildrenCount(content) > 0 && VisualTreeHelper.GetChild(content, 0) is UIElement inner
                ? inner : content;
            if (panel is not FrameworkElement panelElement || panelElement.ActualWidth <= 0) { peek.Background = null; return; }

            // The peek's own top-left, in the panel's coordinates: its grain margin lets it reach
            // a few pixels up over the list's foot, and the strip it shows must be the rows under
            // it exactly, or the icons in that overlap are drawn twice a few pixels apart and the
            // join reads as a line. Measured from the peek itself, whatever its margins and flips.
            Point origin = peek.TranslatePoint(new Point(0, 0), panelElement);
            var viewbox = new Rect(origin.X, origin.Y, peek.ActualWidth, peek.ActualHeight);
            var viewport = new Rect(0, 0, peek.ActualWidth, peek.ActualHeight);
            // This runs on every scroll tick, so the brush and the mask are made once per peek
            // and only moved afterwards: replacing them each tick allocated a new brush pair per
            // frame and made WPF re-render the whole list panel into a fresh brush.
            if (peek.Background is VisualBrush brush && ReferenceEquals(brush.Visual, panelElement) && !brush.IsFrozen)
            {
                if (brush.Viewbox != viewbox) brush.Viewbox = viewbox;
                if (brush.Viewport != viewport) brush.Viewport = viewport;
            }
            else
            {
                peek.Background = new VisualBrush(panelElement)
                {
                    Stretch = Stretch.None,
                    AlignmentX = AlignmentX.Left, AlignmentY = AlignmentY.Top,
                    TileMode = TileMode.None,
                    ViewboxUnits = BrushMappingMode.Absolute,
                    Viewbox = viewbox,
                    ViewportUnits = BrushMappingMode.Absolute,
                    Viewport = viewport
                };
            }

            // Fully there down to the seam, so the icons cross it unchanged, then gone about
            // halfway down the tab's face.
            double seam = presenter.TranslatePoint(new Point(0, presenter.ActualHeight), peek).Y;
            double faceHeight = peek.ActualHeight - seam;
            double solidEnd = Math.Max(0, seam / peek.ActualHeight);
            double fadeEnd = Math.Min(1, (seam + faceHeight * 0.55) / peek.ActualHeight);
            if (peek.OpacityMask is LinearGradientBrush mask && !mask.IsFrozen && mask.GradientStops.Count == 3)
            {
                if (mask.GradientStops[1].Offset != solidEnd) mask.GradientStops[1].Offset = solidEnd;
                if (mask.GradientStops[2].Offset != fadeEnd) mask.GradientStops[2].Offset = fadeEnd;
            }
            else
            {
                mask = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), 0));
                mask.GradientStops.Add(new GradientStop(Color.FromArgb(0xFF, 0, 0, 0), solidEnd));
                mask.GradientStops.Add(new GradientStop(Color.FromArgb(0x00, 0, 0, 0), fadeEnd));
                peek.OpacityMask = mask;
            }
        }

        private static Border? FindNamedBorder(DependencyObject root, string name)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is Border b && b.Name == name) return b;
                if (FindNamedBorder(child, name) is Border found) return found;
            }
            return null;
        }

        internal void RefreshBottomTabPeek()
        {
            bool listing = _paneScroller != null && IsVisualDescendantOf(_paneScroller, ResultsList);
            // The folder's bar moves down with the tabs and stands between them and the files.
            bool covered = listing && (LocationRow.ActualHeight > 0.5 || PaneStatusBar.Visibility == Visibility.Visible ||
                (DetailsPane.Visibility == Visibility.Visible && !DetailsPaneOnRight));
            // A tool's bar between its page and the tabs ends the page there, so the page keeps its own shadow.
            covered |= Tools.ToolTabChrome.HasBarBelow(_paneScroller);
            SetValue(HasBottomTabPeekProperty, Grid.GetRow(TabBar) == 2 && !covered &&
                _paneUsesShadow && _paneScroller?.IsVisible == true &&
                _paneScroller.ScrollableHeight - _paneScroller.VerticalOffset > 0.5);
        }

        private void PaneScroller_ScrollChanged(object sender, ScrollChangedEventArgs e)
        {
            var scroller = e.OriginalSource as ScrollViewer ?? e.Source as ScrollViewer;
            if (scroller == null || !IsPrimaryScrollerSize(scroller)) return;

            // A DataGrid and several other tabs contain a large, non-scrolling wrapper around
            // the real scrolling viewport. Do not let an event from that wrapper replace a
            // viewport which has actual vertical content; doing so would falsely reveal the
            // bottom rule while the grid still has rows below it.
            if (_paneScroller != null && _paneScroller != scroller &&
                ScrollerScore(scroller) < ScrollerScore(_paneScroller))
                return;

            SetPaneScroller(scroller);
            SyncScrollChrome(scroller);
        }

        private bool IsPrimaryScrollerSize(ScrollViewer scroller)
        {
            if (!scroller.IsVisible || PaneContent.ActualWidth <= 0 || PaneContent.ActualHeight <= 0)
                return false;
            return scroller.ActualWidth >= PaneContent.ActualWidth * 0.45 &&
                   scroller.ActualHeight >= Math.Max(48, PaneContent.ActualHeight * 0.30);
        }

        /// <summary>Reset immediately during a tab switch, then re-discover the incoming tab's
        /// largest visible ScrollViewer after it has been arranged.</summary>
        internal void ResetScrollChrome()
        {
            SetPaneScroller(null);
        }

        internal void RefreshScrollChrome()
        {
            ScrollViewer? best = null;
            double bestScore = 0;
            FindScrollers(PaneContent, ref best, ref bestScore);
            if (best == null)
            {
                ResetScrollChrome();
                return;
            }
            SetPaneScroller(best);
            SyncScrollChrome(best);
        }

        private void SetPaneScroller(ScrollViewer? scroller)
        {
            if (ReferenceEquals(_paneScroller, scroller)) return;

            // Restore any mask the control arrived with when its tab is left. The shared fade
            // belongs to the active pane viewport, not permanently to a recycled DataGrid or
            // ListBox template part.
            if (_paneScroller != null && ReferenceEquals(_paneScroller.OpacityMask, _paneFadeMask))
                _paneScroller.OpacityMask = _paneScrollerOriginalMask;
            if (_paneFadeViewport != null && ReferenceEquals(_paneFadeViewport.OpacityMask, _paneFadeMask))
                _paneFadeViewport.OpacityMask = null;
            if (_paneSideFadeHost != null && ReferenceEquals(_paneSideFadeHost.OpacityMask, _paneSideFadeMask))
                _paneSideFadeHost.OpacityMask = null;

            _paneScroller = scroller;
            _paneFadeMask = null;
            _paneSideFadeMask = null;
            _paneFadeViewport = null;
            _paneSideFadeHost = null;
            _paneUsesShadow = scroller != null && UsesShadowCue(scroller);
            _paneScrollerOriginalMask = scroller?.OpacityMask;
            RefreshBottomTabPeek();

            if (scroller == null) return;
            _paneFadeMask = new LinearGradientBrush
            {
                StartPoint = new Point(0, 0),
                EndPoint = new Point(0, 1),
                MappingMode = BrushMappingMode.RelativeToBoundingBox
            };
            if (!_paneUsesShadow)
            {
                scroller.OpacityMask = _paneFadeMask;
                return;
            }

            // A kit viewer draws its edge shadows above the content, so the fade goes on the
            // content alone: up and down on the presenter, sideways on the host around it. A mask
            // on the whole viewer would dissolve the shadows right where they are darkest.
            if (scroller.Template?.FindName("PART_ScrollContentPresenter", scroller) is ScrollContentPresenter presenter
                && scroller.Template.FindName("ViewportFadeHost", scroller) is Border host)
            {
                _paneFadeViewport = presenter;
                _paneSideFadeHost = host;
                _paneSideFadeMask = new LinearGradientBrush
                {
                    StartPoint = new Point(0, 0),
                    EndPoint = new Point(1, 0),
                    MappingMode = BrushMappingMode.RelativeToBoundingBox
                };
                presenter.OpacityMask = _paneFadeMask;
                host.OpacityMask = _paneSideFadeMask;
            }
            else
            {
                _paneFadeMask = null;
            }
        }

        private void FindScrollers(DependencyObject root, ref ScrollViewer? best, ref double bestScore)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollViewer sv && IsPrimaryScrollerSize(sv))
                {
                    double score = ScrollerScore(sv);
                    if (score > bestScore) { best = sv; bestScore = score; }
                }
                FindScrollers(child, ref best, ref bestScore);
            }
        }

        private double ScrollerScore(ScrollViewer scroller)
        {
            double score = scroller.ActualWidth * scroller.ActualHeight;
            // Any viewport with real vertical overflow outranks even a full-pane wrapper with
            // none. The area still breaks ties between multiple genuinely scrolling regions.
            if (scroller.ScrollableHeight > 0.5)
                score += PaneContent.ActualWidth * PaneContent.ActualHeight * 4;
            return score;
        }

        private void SyncScrollChrome(ScrollViewer scroller)
        {
            if (!scroller.IsVisible) return;
            bool hasAbove = scroller.VerticalOffset > 0.5;
            bool hasBelow = scroller.VerticalOffset < scroller.ScrollableHeight - 0.5;

            if (!ReferenceEquals(_paneScroller, scroller)) SetPaneScroller(scroller);
            RefreshBottomTabPeek();
            // The tab's peek into the list tracks the viewport as it scrolls.
            if (HasBottomTabPeek) UpdateBottomTabPeek();
            if (scroller.ActualHeight <= 1) return;

            if (_paneFadeMask == null) return;

            // Inside a window every kit viewer says "more this way" twice: its template draws the
            // edge shadow, and the content dissolves into it here, on all four sides.
            // The bottom stays solid while the list runs on into a bottom tab, whose
            // face carries the cut-off row and the shadow on through the join.
            if (_paneUsesShadow)
            {
                if (_paneFadeViewport is not FrameworkElement viewport || _paneSideFadeMask == null
                    || _paneSideFadeHost is not FrameworkElement host) return;
                double strength = Application.Current.TryFindResource("EdgeFadeOpacity") is double s ? s : 1.0;
                double viewHeight = viewport.ActualHeight;
                if (viewHeight > 1)
                {
                    double top = Math.Min(1, scroller.VerticalOffset / 30.0) * strength;
                    double bottom = HasBottomTabPeek ? 0 : Math.Min(1,
                        Math.Max(0, scroller.ScrollableHeight - scroller.VerticalOffset) / 34.0) * strength;
                    BuildVerticalFade(_paneFadeMask, viewHeight, 0, viewHeight,
                        hasAbove ? top : 0, hasBelow ? bottom : 0);
                }
                double width = host.ActualWidth;
                if (width > 1)
                {
                    // The editor's line numbers are a fixed gutter on its left edge (EditorControl),
                    // so nothing scrolls out past that side to fade.
                    double left = scroller.TemplatedParent is Editing.EditorControl ? 0
                        : Math.Min(1, Math.Max(0, scroller.HorizontalOffset) / 30.0) * strength;
                    double right = Math.Min(1,
                        Math.Max(0, scroller.ScrollableWidth - scroller.HorizontalOffset) / 34.0) * strength;
                    BuildSideFade(_paneSideFadeMask, width, left, right);
                }
                return;
            }

            // The mask is on the FULL ScrollViewer, so it naturally reaches through the vertical
            // scrollbar gutter instead of ending a few pixels early. Ordinary viewers fade from
            // their outer edge. A DataGrid keeps its fixed column header fully opaque and starts
            // the fade at the scrolling presenter immediately below it.
            ScrollContentPresenter? presenter = FindViewportPresenter(scroller);
            FrameworkElement verticalViewport = presenter != null && IsInsideDataGrid(scroller)
                ? (FrameworkElement)presenter : scroller;
            Point verticalOrigin;
            try
            {
                verticalOrigin = verticalViewport.TransformToVisual(scroller)
                    .Transform(new Point(0, 0));
            }
            catch { return; }

            double height = scroller.ActualHeight;
            // Pull the top transition two physical layout pixels upward. The previous overlay
            // began just below the actual clip edge on file-browser grids and exposed a thin row.
            double topY = Math.Max(0, verticalOrigin.Y - 2);
            double bottomY = Math.Min(height,
                verticalOrigin.Y + verticalViewport.ActualHeight);
            double fade = Application.Current.TryFindResource("EdgeFadeOpacity") is double e ? e : 1.0;
            double topStrength = Math.Min(1, scroller.VerticalOffset / 30.0) * fade;
            double bottomStrength = Math.Min(1,
                Math.Max(0, scroller.ScrollableHeight - scroller.VerticalOffset) / 34.0) * fade;

            BuildVerticalFade(_paneFadeMask, height, topY, bottomY,
                hasAbove ? topStrength : 0, hasBelow ? bottomStrength : 0);
        }

        /// <summary>True for a viewer on one of the kit's shadow templates (ShadowScrollViewer,
        /// ShadowDataGridTemplate), which draw their own edge shadows above the content.</summary>
        private bool UsesShadowCue(ScrollViewer scroller)
        {
            if (TryFindResource("ShadowScrollViewer") is Style style && ReferenceEquals(scroller.Style, style))
                return true;
            return scroller.TemplatedParent is DataGrid grid
                && TryFindResource("ShadowDataGridTemplate") is ControlTemplate template
                && ReferenceEquals(grid.Template, template);
        }

        /// <summary>The sideways twin of BuildVerticalFade: solid across the middle, dissolving
        /// over the outer 30 px on a side while more columns lie past it.</summary>
        private static void BuildSideFade(LinearGradientBrush brush, double width, double left, double right)
        {
            double O(double px) => Math.Min(1, Math.Max(0, px / width));
            Color A(double strength) => Color.FromArgb(
                (byte)Math.Round(255 * (1 - Math.Min(1, Math.Max(0, strength)))), 0, 0, 0);

            brush.GradientStops.Clear();
            brush.GradientStops.Add(new GradientStop(A(left), 0));
            brush.GradientStops.Add(new GradientStop(A(left * 0.35), O(11)));
            brush.GradientStops.Add(new GradientStop(Colors.Black, O(30)));
            brush.GradientStops.Add(new GradientStop(Colors.Black, O(width - 34)));
            brush.GradientStops.Add(new GradientStop(A(right * 0.35), O(width - 12)));
            brush.GradientStops.Add(new GradientStop(A(right), 1));
        }

        private static bool IsVisualDescendantOf(DependencyObject child, DependencyObject ancestor)
        {
            DependencyObject? current = child;
            while (current != null)
            {
                if (ReferenceEquals(current, ancestor)) return true;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private static void BuildVerticalFade(LinearGradientBrush brush, double height,
            double topY, double bottomY, double topStrength, double bottomStrength)
        {
            double O(double px) => Math.Min(1, Math.Max(0, px / height));
            Color A(double strength) => Color.FromArgb(
                (byte)Math.Round(255 * (1 - Math.Min(1, Math.Max(0, strength)))), 0, 0, 0);

            double topOuter = O(topY);
            double topMid = O(topY + 11);
            double topInner = O(Math.Min(bottomY, topY + 30));
            double bottomInner = O(Math.Max(topY, bottomY - 34));
            double bottomMid = O(Math.Max(topY, bottomY - 12));
            double bottomOuter = O(bottomY);
            double restore = Math.Min(1, bottomOuter + 0.001);

            brush.GradientStops.Clear();
            brush.GradientStops.Add(new GradientStop(Colors.Black, 0));
            if (topOuter > 0.001)
                brush.GradientStops.Add(new GradientStop(Colors.Black, Math.Max(0, topOuter - 0.001)));
            brush.GradientStops.Add(new GradientStop(A(topStrength), topOuter));
            brush.GradientStops.Add(new GradientStop(A(topStrength * 0.35), topMid));
            brush.GradientStops.Add(new GradientStop(Colors.Black, topInner));
            brush.GradientStops.Add(new GradientStop(Colors.Black, bottomInner));
            brush.GradientStops.Add(new GradientStop(A(bottomStrength * 0.35), bottomMid));
            brush.GradientStops.Add(new GradientStop(A(bottomStrength), bottomOuter));
            // A DataGrid may have a horizontal scrollbar beneath its content presenter. Restore
            // opacity immediately after the viewport so the bar itself never dissolves.
            if (bottomOuter < 0.999)
                brush.GradientStops.Add(new GradientStop(Colors.Black, restore));
            brush.GradientStops.Add(new GradientStop(Colors.Black, 1));
        }

        private static bool IsInsideDataGrid(DependencyObject element)
        {
            DependencyObject? current = element;
            while (current != null)
            {
                if (current is DataGrid) return true;
                current = VisualTreeHelper.GetParent(current);
            }
            return false;
        }

        private static ScrollContentPresenter? FindViewportPresenter(ScrollViewer owner)
        {
            // Prefer the named template part where a template supplies it, then cover the shared
            // BareScrollViewer template (whose presenter deliberately has no x:Name) by walking
            // only for a presenter templated by this exact ScrollViewer.
            if (owner.Template?.FindName("PART_ScrollContentPresenter", owner)
                    is ScrollContentPresenter named && named.IsVisible)
                return named;
            return FindViewportPresenter(owner, owner);
        }

        private static ScrollContentPresenter? FindViewportPresenter(
            DependencyObject root, ScrollViewer owner)
        {
            int count = VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < count; i++)
            {
                DependencyObject child = VisualTreeHelper.GetChild(root, i);
                if (child is ScrollContentPresenter presenter && presenter.IsVisible &&
                    ReferenceEquals(presenter.TemplatedParent, owner))
                    return presenter;
                var nested = FindViewportPresenter(child, owner);
                if (nested != null) return nested;
            }
            return null;
        }

        // Resolved on first use, not in the constructor: the pane is built during the window's
        // InitializeComponent, before there is a window to find. Every handler runs long after
        // load, so by the time any of them fires the tree is up.
        private MainWindow? _owner;
        internal MainWindow Owner => _owner ??= (MainWindow)Window.GetWindow(this)!;

        // ── Per-pane tab state ───────────────────────────────────
        // A tab belongs to a PANE, not to the window: two panes each show their own strip and
        // their own active search. These used to be MainWindow fields; the window now reaches
        // them through Panes.cs, which resolves to whichever pane has focus. Moving the state
        // here is what makes the second pane a layout change rather than a rewrite.
        internal ObservableCollection<SearchTab> Tabs { get; } = [];

        internal SearchTab Active { get; set; } = null!;   // set before anything reads it

        /// <summary>Which set of saved settings this pane reads and writes (Shell/Panes.cs PaneKey), and its number in
        /// a saved layout. The first pane is 0.</summary>
        internal int Slot { get; set; }

        /// <summary>The folder listing this pane is waiting for (Shell/Browse.cs).</summary>
        internal System.Threading.CancellationTokenSource? ListCts { get; set; }

        internal Services.NavigationRequests NavigationRequests { get; } = new();

        // ── Per-pane results view state ──────────────────────────
        // Tile/row icon size, density, and the details-view column widths used to be ONE
        // instance shared by both panes (ResultsViewState.Current) - zooming one pane zoomed
        // both, since there was only ever one object for every tile/row/column binding in
        // FilePane.xaml to read. Each pane now owns its own, the same way it
        // owns Tabs/Active above.
        public ResultsViewState ViewState { get; } = new();

        /// <summary>0 list, 1 icons, 2 details - which of the three result layouts this pane is
        /// showing. Used to be one MainWindow field mirrored into both panes on every change,
        /// so switching one pane's layout switched both; the panes need to be independent, so
        /// now each pane keeps its own, the same as
        /// ViewState above. Defaults to 1 (icons) - a fresh install has no saved
        /// "ResultsView{L,R}" setting to restore, so this field's own default IS what a first
        /// run shows, and icon view is the intended default.</summary>
        internal int ViewMode { get; set; } = 1;

        /// <summary>The date headings declared on the list, kept while a view without them is showing (ResultsView.cs).</summary>
        internal System.Windows.Controls.GroupStyle? DateHeadings;

        /// <summary>
        /// Index of the leftmost tab currently in the strip. 0 whenever they all fit.
        /// </summary>
        /// <remarks>
        /// Per pane, like the tabs themselves: the two strips are different widths and hold
        /// different numbers of tabs, so one window index would have each pane scrolling the
        /// other. Owned here rather than in Tabs.cs for the same reason every other bit of
        /// per-pane state is (see ApplyTabWindow).
        /// </remarks>
        internal int TabWindow { get; set; }

        /// <summary>
        /// This pane's location row is collapsed (Alt+M, MenuBar.cs). Per pane and not per tab:
        /// the row is pane chrome, and hiding it per tab would make it jump on every switch.
        /// </summary>
        internal bool MenuBarHidden { get; set; }

        public static readonly DependencyProperty MenuBarBlendProperty = DependencyProperty.Register(
            nameof(MenuBarBlend), typeof(double), typeof(FilePane), new PropertyMetadata(0.0));

        public double MenuBarBlend
        {
            get => (double)GetValue(MenuBarBlendProperty);
            set => SetValue(MenuBarBlendProperty, value);
        }

        public static readonly DependencyProperty MenuBarShownBrushProperty = DependencyProperty.Register(
            nameof(MenuBarShownBrush), typeof(Brush), typeof(FilePane), new PropertyMetadata(null));

        public Brush? MenuBarShownBrush
        {
            get => (Brush?)GetValue(MenuBarShownBrushProperty);
            set => SetValue(MenuBarShownBrushProperty, value);
        }

        /// <summary>
        /// Trash Polka: the surface the active tab's ink is laid on, the same one the bar or page it joins is inked on
        /// (MainWindow.RefreshActiveTabSurface), so the tab and its neighbour read as one picture.
        /// </summary>
        public static readonly DependencyProperty ActiveTabInkBrushProperty = DependencyProperty.Register(
            nameof(ActiveTabInkBrush), typeof(string), typeof(FilePane), new PropertyMetadata("MenuBackgroundBrush"));

        public string ActiveTabInkBrush
        {
            get => (string)GetValue(ActiveTabInkBrushProperty);
            set => SetValue(ActiveTabInkBrushProperty, value);
        }

        /// <summary>Whether that neighbour is a screen (terminal, editor, admin tool) and takes the fainter ink.</summary>
        public static readonly DependencyProperty ActiveTabInkScreenProperty = DependencyProperty.Register(
            nameof(ActiveTabInkScreen), typeof(bool), typeof(FilePane), new PropertyMetadata(false));

        public bool ActiveTabInkScreen
        {
            get => (bool)GetValue(ActiveTabInkScreenProperty);
            set => SetValue(ActiveTabInkScreenProperty, value);
        }

        /// <summary>The pane whose edge line the active tab's foot curves land on (TabSurfaceBorder.FootEdge).</summary>
        public Border TabFootEdge => ResultsPane;

        /// <summary>The strip's shadow over that line, which the foot curves take on (TabSurfaceBorder.FootShade).</summary>
        public Border TabFootShade => TabBandShadow;

        public static readonly DependencyProperty MenuBarContentBrushProperty = DependencyProperty.Register(
            nameof(MenuBarContentBrush), typeof(Brush), typeof(FilePane), new PropertyMetadata(null));

        public Brush? MenuBarContentBrush
        {
            get => (Brush?)GetValue(MenuBarContentBrushProperty);
            set => SetValue(MenuBarContentBrushProperty, value);
        }

        public static readonly DependencyProperty MenuBarContentForegroundProperty = DependencyProperty.Register(
            nameof(MenuBarContentForeground), typeof(Brush), typeof(FilePane), new PropertyMetadata(null));

        public Brush? MenuBarContentForeground
        {
            get => (Brush?)GetValue(MenuBarContentForegroundProperty);
            set => SetValue(MenuBarContentForegroundProperty, value);
        }

        /// <summary>
        /// Bumped on every selection change (Shell/DetailsPane.cs). An async stat/decode captures
        /// the value before it starts and checks it again before touching the UI, so a selection
        /// made while an earlier one is still resolving never lands its result over the new one.
        /// </summary>
        internal int DetailsGen;

        /// <summary>The picture the details strip shows, read again when its monitor's scale changes (Shell/DetailsPane.cs).</summary>
        internal Services.ScaledPicture? DetailsPicture;

        /// <summary>The picture of a video or document the details strip is waiting for (Shell/DetailsPane.cs).</summary>
        internal Services.HelperTicket<System.Windows.Media.Imaging.BitmapSource>? DetailsThumbnail;

        /// <summary>The document it is waiting for, which takes the picture's place.</summary>
        internal Services.HelperTicket<Services.PreviewDocument>? DetailsReading;

        /// <summary>Whether THIS pane's details strip is currently showing its thin collapsed
        /// line - per pane, not per window, since each pane tracks its own selection (Shell/
        /// DetailsPane.cs SyncDetailsPaneCollapse).</summary>
        internal bool DetailsPaneCollapsed;

        // ── Per-pane details/preview strip open state ────────────
        // Used to be one MainWindow-wide bool/height mirrored into both panes on every open,
        // close and drag, so toggling one pane's strip toggled both when they should be
        // independent. The strip's CONTENT already read this
        // pane's own selection; only whether it was open, how tall, and whether the user had
        // ever dragged it were still shared. Same fix shape as ViewMode/ViewState above: each
        // pane now opens, closes and remembers its own height on its own.
        internal bool DetailsPaneOpen { get; set; }
        internal bool DetailsPaneOnRight { get; set; }
        internal double DetailsPaneWidth { get; set; } = 320;

        /// <summary>The opacity this pane is fading to: below 1 while another pane has focus
        /// (Tiling.cs SetPaneDim), so a repeated focus pass does not restart the fade.</summary>
        internal double DimTarget { get; set; } = 1;

        /// <summary>Whether THIS pane's user has ever dragged its details grip - once true, its
        /// height is remembered rather than auto-fit to content (Shell/DetailsPane.cs).</summary>
        internal bool DetailsPaneUserSized { get; set; }

        /// <summary>THIS pane's details strip height, once dragged. Mirrors DetailsPane.cs's old
        /// DetailsPaneHeightDefault constant (160) as the starting point before anything real has
        /// been measured.</summary>
        internal double DetailsPaneHeight { get; set; } = 160;

        // ── Tab strip ────────────────────────────────────────────
        // These two take the PANE rather than (sender, args): both act on this pane's own strip,
        // and the window's usual "act on whichever pane has focus" is a guess here - the band can
        // be resized by a splitter drag that never touched it.
        private void TabBar_SizeChanged(object s, SizeChangedEventArgs e)
        {
            Owner.TabBarResized(this);
            UpdateBottomTabPeek();
        }
        private void TabOverflow_Click(object s, RoutedEventArgs e)        => Owner.TabOverflowMenu(this);
        private void TabPlacementMenu_Opened(object s, RoutedEventArgs e) => Owner.TabPlacementMenu_Opened(s, e);
        private void NewTab_Click(object s, RoutedEventArgs e)
        {
            Owner.FocusPane(this);
            Owner.NewTab_Click(s, e);
        }

        // ── Navigation + address bar ─────────────────────────────
        private void NavBack_Click(object s, RoutedEventArgs e)            => Owner.NavBack_Click(s, e);
        private void NavForward_Click(object s, RoutedEventArgs e)         => Owner.NavForward_Click(s, e);
        private void NavUp_Click(object s, RoutedEventArgs e)              => Owner.NavUp_Click(s, e);
        private void ScopeBar_Click(object s, MouseButtonEventArgs e)      => Owner.ScopeBar_Click(s, e);
        private void AddressBox_KeyDown(object s, KeyEventArgs e)          => Owner.AddressBox_KeyDown(s, e);
        private void AddressBox_LostFocus(object s, RoutedEventArgs e)     => Owner.AddressBox_LostFocus(s, e);

        // ── View mode, sort, view options ────────────────────────
        private void ViewList_Click(object s, RoutedEventArgs e)           => Owner.ViewList_Click(s, e);
        private void Density_Click(object s, RoutedEventArgs e)           => Owner.Density_Click(this, s, e);
        private void Density_MouseWheel(object s, MouseWheelEventArgs e)   => Owner.Density_MouseWheel(this, s, e);
        private void ViewIcons_Click(object s, RoutedEventArgs e)          => Owner.ViewIcons_Click(s, e);
        private void ViewDetails_Click(object s, RoutedEventArgs e)        => Owner.ViewDetails_Click(s, e);
        private void SortChoice_SelectionChanged(object s, SelectionChangedEventArgs e) => Owner.SortChoice_SelectionChanged(this, s, e);
        private void SortChoice_DropDownClosed(object s, EventArgs e)      => Owner.ToolStrip_SizeChanged(this);
        private void SortDir_Click(object s, RoutedEventArgs e)            => Owner.SortDir_Click(s, e);
        private void ShowHidden_Click(object s, RoutedEventArgs e)         => Owner.ShowHidden_Click(s, e);
        private void FoldersTop_Click(object s, RoutedEventArgs e)         => Owner.FoldersTop_Click(s, e);
        // Passes THIS pane, like ToolStrip_SizeChanged above: the strip that opens/closes belongs
        // to whichever pane's button was clicked, not necessarily the focused one.
        private void DetailsPane_Click(object s, RoutedEventArgs e)        => Owner.DetailsPaneToggle_Click(this);
        private void DetailsPaneContent_SizeChanged(object s, SizeChangedEventArgs e) => MainWindow.CorrectDetailsPaneHeight(this);
        private void DetailsPaneGrip_DragDelta(object s, DragDeltaEventArgs e)         => MainWindow.DetailsPaneGrip_DragDelta(this, e);
        private void DetailsPaneGrip_DragCompleted(object s, DragCompletedEventArgs e) => Owner.DetailsPaneGrip_DragCompleted(this, e);
        private void ExpandAll_Click(object s, RoutedEventArgs e)          => Owner.ExpandAll_Click(s, e);
        private void FavoriteStar_Click(object s, RoutedEventArgs e)      => Owner.FavoriteStar_Click(s, e);

        // ── Details-view column headers ──────────────────────────
        private void ColName_Click(object s, RoutedEventArgs e)            => Owner.ColName_Click(s, e);
        private void ColFolder_Click(object s, RoutedEventArgs e)          => Owner.ColFolder_Click(s, e);
        private void ColSize_Click(object s, RoutedEventArgs e)            => Owner.ColSize_Click(s, e);
        private void ColModified_Click(object s, RoutedEventArgs e)        => Owner.ColModified_Click(s, e);
        private void ColType_Click(object s, RoutedEventArgs e)            => Owner.ColType_Click(s, e);
        private void ColCreated_Click(object s, RoutedEventArgs e)         => Owner.ColCreated_Click(s, e);
        private void ColDimensions_Click(object s, RoutedEventArgs e)      => Owner.ColDimensions_Click(s, e);
        private void ColDuration_Click(object s, RoutedEventArgs e)        => Owner.ColDuration_Click(s, e);
        private void ColArtist_Click(object s, RoutedEventArgs e)          => Owner.ColArtist_Click(s, e);
        private void ColDateTaken_Click(object s, RoutedEventArgs e)       => Owner.ColDateTaken_Click(s, e);
        private void ColGrip_MouseDown(object s, MouseButtonEventArgs e)   => Owner.ColGrip_MouseDown(s, e);
        private void ColGrip_MouseMove(object s, MouseEventArgs e)         => Owner.ColGrip_MouseMove(s, e);
        private void ColGrip_MouseUp(object s, MouseButtonEventArgs e)     => Owner.ColGrip_MouseUp(s, e);
        private void DetailsHeader_MouseRightButtonUp(object s, MouseButtonEventArgs e) => Owner.DetailsHeader_MouseRightButtonUp(s, e);
        private void DetailsHeader_PreviewKeyDown(object s, KeyEventArgs e)
        {
            if (e.Key == Key.Apps && Keyboard.Modifiers == ModifierKeys.None) e.Handled = true;
        }

        private void DetailsHeader_PreviewKeyUp(object s, KeyEventArgs e)
        {
            if (e.Key != Key.Apps || Keyboard.Modifiers != ModifierKeys.None) return;
            Owner.FocusPane(this);
            Owner.ShowDetailsColumns(this, (FrameworkElement)s, keyboard: true);
            e.Handled = true;
        }

        // ── Pipe + export ────────────────────────────────────────
        private void PipeButton_Click(object s, RoutedEventArgs e)         => Owner.PipeButton_Click(s, e);
        // These two pass THIS pane rather than (sender, args): the reflow acts on the pane that
        // resized, which is not necessarily the focused one.
        // Raised by the location ROW, not the strip: the strip's own width is a consequence of
        // what has been shed, so driving off it made the reflow feed back on itself.
        private void ToolStrip_SizeChanged(object s, SizeChangedEventArgs e) => Owner.ToolStrip_SizeChanged(this);

        /// <summary>
        /// Refresh the border's inner clip after theme or active-tab corner changes.
        /// PickerBorder includes the padding ring used by the 98SE bevel overlays.
        /// </summary>
        internal void RefreshPaneClip()
        {
            ResultsPane.InvalidateArrange();
            ResultsPane.UpdateLayout();
        }

        private void PaneContent_SizeChanged(object s, SizeChangedEventArgs e)
        {
            if (_paneScroller != null) SyncScrollChrome(_paneScroller);
            UpdateBottomTabPeek();

            // The details columns are pixel widths shared by both panes, so they have to be
            // re-fitted whenever either pane changes size (ResultsView.UpdateColumnFit).
            Owner.UpdateColumnFit();
        }
        private void Overflow_Click(object s, RoutedEventArgs e)            => MainWindow.Overflow_Click(this);
        private void TerminalBar_SizeChanged(object s, SizeChangedEventArgs e) => Owner.TerminalBar_SizeChanged(this);
        // Passes THIS pane, like the two above: the menu drops from this pane's chevron.
        private void Recents_Click(object s, RoutedEventArgs e)             => Owner.Recents_Click(this);
        // Dual pane's two handlers are gone from here: the button moved to the window's icon
        // rail, where it is wired straight to MainWindow and needs no forward.
        private void ExportButton_Click(object s, RoutedEventArgs e)       => Owner.ExportButton_Click(s, e);

        // ── Tabs ─────────────────────────────────────────────────
        private void Tab_MouseDown(object s, MouseButtonEventArgs e)       => Owner.Tab_MouseDown(s, e);

        // The Win98 edge cuts the tab's top corners, but the tab's own fill is a full rectangle, so the
        // pane surface showed through the notches as a dot (black on a Terminal tab). Clip the two notches
        // out of the tab, measured from the edge overlay's real box; collapsed edge, no clip.
        private void TabWin98Edge_SizeChanged(object s, SizeChangedEventArgs e) => ClipWin98Corners((FrameworkElement)s);
        private void TabWin98Edge_IsVisibleChanged(object s, DependencyPropertyChangedEventArgs e) => ClipWin98Corners((FrameworkElement)s);

        private static void ClipWin98Corners(FrameworkElement edge)
        {
            DependencyObject? node = edge;
            while (node is not null && !(node is FrameworkElement { Name: "tabBd" })) node = VisualTreeHelper.GetParent(node);
            if (node is not FrameworkElement tab) return;
            if (!edge.IsVisible || edge.ActualWidth < 6 || edge.ActualHeight < 3)
            {
                tab.ClearValue(UIElement.ClipProperty);
                return;
            }
            Point origin = edge.TranslatePoint(new Point(0, 0), tab);
            double l = origin.X, t = origin.Y, r = l + edge.ActualWidth;
            // Only the notches are cut: below the second row the clip runs wide, so nothing else changes.
            double wide = 64, bottom = tab.ActualHeight + edge.ActualHeight + wide;
            var figure = new PathFigure { StartPoint = new Point(l - wide, t + 2), IsClosed = true };
            foreach (var p in new[]
            {
                new Point(l, t + 2), new Point(l + 1, t + 2), new Point(l + 1, t + 1), new Point(l + 2, t + 1), new Point(l + 2, t),
                new Point(r - 2, t), new Point(r - 2, t + 1), new Point(r - 1, t + 1), new Point(r - 1, t + 2), new Point(r, t + 2),
                new Point(r + wide, t + 2), new Point(r + wide, bottom), new Point(l - wide, bottom),
            })
                figure.Segments.Add(new LineSegment(p, false));
            var clip = new PathGeometry(new[] { figure });
            clip.Freeze();
            tab.Clip = clip;
        }
        private void Tab_DragDown(object s, MouseButtonEventArgs e)        => Owner.Tab_DragDown(s, e);
        private void Tab_DragMove(object s, MouseEventArgs e)              => Owner.Tab_DragMove(s, e);
        private void Tab_DragUp(object s, MouseButtonEventArgs e)          => Owner.Tab_DragUp(s, e);
        private void Tab_LostCapture(object s, MouseEventArgs e)           => Owner.Tab_LostCapture(s, e);
        private void CloseTab_Click(object s, RoutedEventArgs e)           => Owner.CloseTab_Click(s, e);

        // ── Results list: rows, gestures, quick filter ───────────
        private void ResultHeader_Click(object s, MouseButtonEventArgs e)     => Owner.ResultHeader_Click(s, e);
        private void ResultHeader_MouseDown(object s, MouseButtonEventArgs e) => Owner.ResultHeader_MouseDown(s, e);
        private void OpenFile_Click(object s, RoutedEventArgs e)            => Owner.OpenFile_Click(s, e);
        private void ShowInExplorer_Click(object s, RoutedEventArgs e)      => Owner.ShowInExplorer_Click(s, e);
        private void ResultFilterBox_TextChanged(object s, TextChangedEventArgs e) => Owner.ResultFilterBox_TextChanged(s, e);
        private void ResultFilterClose_Click(object s, RoutedEventArgs e)   => Owner.ResultFilterClose_Click(s, e);
        private void FilterGrip_MouseDown(object s, MouseButtonEventArgs e) => Owner.FilterGrip_MouseDown(s, e);
        private void FilterGrip_MouseMove(object s, MouseEventArgs e)       => Owner.FilterGrip_MouseMove(s, e);
        private void FilterGrip_MouseUp(object s, MouseButtonEventArgs e)   => Owner.FilterGrip_MouseUp(s, e);

        private void ResultsList_PreviewMouseLeftButtonDown(object s, MouseButtonEventArgs e)  => Owner.ResultsList_PreviewMouseLeftButtonDown(s, e);
        private void ResultsList_PreviewMouseMove(object s, MouseEventArgs e)                  => Owner.ResultsList_PreviewMouseMove(s, e);
        private void ResultsList_PreviewMouseLeftButtonUp(object s, MouseButtonEventArgs e)    => Owner.ResultsList_PreviewMouseLeftButtonUp(s, e);
        private void ResultsList_PreviewMouseRightButtonDown(object s, MouseButtonEventArgs e) => Owner.ResultsList_PreviewMouseRightButtonDown(s, e);
        private void ResultsList_PreviewMouseWheel(object s, MouseWheelEventArgs e)            => Owner.ResultsList_PreviewMouseWheel(s, e);
        private void ResultsList_ContextMenuOpening(object s, ContextMenuEventArgs e)          => Owner.ResultsList_ContextMenuOpening(s, e);
        private void ResultsList_SelectionChanged(object s, SelectionChangedEventArgs e)
        {
            Owner.ResultsList_SelectionChanged(s, e);
            Owner.UpdateDetailsPaneForSelection(this);   // Shell/DetailsPane.cs - no-ops when closed
        }

        // ── Document bar + gear (EditorBar.cs) ───────────────────
        private void EditorSave_Click(object s, RoutedEventArgs e)         => Owner.EditorSave_Click(s, e);
        private void EditorUndo_Click(object s, RoutedEventArgs e)         => Owner.EditorUndo_Click(s, e);
        private void EditorRedo_Click(object s, RoutedEventArgs e)         => Owner.EditorRedo_Click(s, e);
        private void EditorFind_Click(object s, RoutedEventArgs e)         => Owner.EditorFind_Click(s, e);
        private void EditorGoto_Click(object s, RoutedEventArgs e)         => Owner.EditorGoto_Click(s, e);
        private void EditorGotoBox_KeyDown(object s, KeyEventArgs e)       => Owner.EditorGotoBox_KeyDown(s, e);
        private void EditorWrap_Click(object s, RoutedEventArgs e)         => Owner.EditorWrap_Click(s, e);
        private void EditorGear_Click(object s, RoutedEventArgs e)         => Owner.EditorGear_Click(s, e);
        private void EdPath_Click(object s, MouseButtonEventArgs e)        => Owner.EdPath_Click(s, e);
        private void EditorPathBox_KeyDown(object s, KeyEventArgs e)       => Owner.EditorPathBox_KeyDown(s, e);
        private void EditorPathBox_LostFocus(object s, RoutedEventArgs e)  => Owner.EditorPathBox_LostFocus(s, e);
        private void EditorEncoding_Click(object s, RoutedEventArgs e)     => Owner.EditorEncoding_Click(s, e);

        // ── Menu bars (MenuBar.cs) ───────────────────────────────
        // THIS pane, not the focused one: the right-click can land on the unfocused pane's bar,
        // and hiding the other pane's bar in response would be exactly the cross-pane bug class
        // the zoom box already had.
        // The bars' card: the bar itself, with F10 (the only way
        // back) under it; the window's layout and settings; and Run, the same prompt as the title bar card's.
        private void BarMenu_Opened(object s, RoutedEventArgs e)
        {
            var menu = CardMenus.Prepare((ContextMenu)s);
            CardMenus.WatchKeyboardStart(menu);
            menu.Items.Add(CardMenus.Tiles(menu, new[]
            {
                CardMenus.Tile("hidemenubar", 0xE7B3, "Str_Menu_HideMenuBar", null, "F10", () => Owner.HideMenuBarFor(this)),
                CardMenus.Tile("dualpane", 0xE89F, "Str_Menu_SplitPane", null, "Ctrl+Shift+P", Owner.SplitPane),
                CardMenus.Tile("newwindow", 0xE78B, "Str_Sys_NewWindow", null, "Ctrl+N", Owner.OpenNewWindow),
            }, new[]
            {
                CardMenus.Tile("run", 0xE7AC, "Str_Run_Tile", null, null, Owner.ShowRunDialog),
                CardMenus.Tile("settings", 0xE713, "Str_Sys_Settings", null, "Ctrl+,", Owner.ShowAppSettings),
            }));
        }

        // ── Shell bar (TerminalBar.cs) ───────────────────────────
        private void TermCwd_Click(object s, MouseButtonEventArgs e)       => Owner.TermCwd_Click(s, e);
        private void TermCwdBox_KeyDown(object s, KeyEventArgs e)          => Owner.TermCwdBox_KeyDown(s, e);
        private void TermCwdBox_LostFocus(object s, RoutedEventArgs e)     => Owner.TermCwdBox_LostFocus(s, e);
        private void TermNew_Click(object s, RoutedEventArgs e)            => Owner.TermNew_Click(s, e);
        private void TermProfiles_Click(object s, RoutedEventArgs e)       => Owner.TermProfiles_Click(s, e);
        private void TermAdmin_Click(object s, RoutedEventArgs e)          => Owner.TermAdmin_Click(s, e);
        private void TermFolder_Click(object s, RoutedEventArgs e)         => Owner.TermFolder_Click(s, e);
        private void TermClear_Click(object s, RoutedEventArgs e)          => Owner.TermClear_Click(s, e);
        private void TermFonts_Click(object s, RoutedEventArgs e)          => Owner.TermFonts_Click(s, e);
    }
}
