using System;
using System.Globalization;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace KillerShell.Shell
{
    // The folder tree panel's open/closed state and width. Partial of MainWindow.
    //
    // Open by default, unlike the search panel: KillerShell is a shell now, and a file manager
    // that starts with no way to get anywhere is just a list. Both the open/shut choice and the
    // dragged width are remembered.
    public partial class MainWindow
    {
        private bool _treeOpen = true;

        // Where the panel opens to. Seeded from the last drag, so a resize survives collapsing
        // the sidebar and restarting the app.
        private double _treeWidth = TreeWidthDefault;

        private const double TreeWidthDefault = 240;
        private const double TreeWidthMin     = 160;
        private const double TreeWidthMax     = 420;

        private void InitTreePanel()
        {
            InitRailToggle();   // TreeAutohide.cs

            // Defaults to CLOSED, so only an explicit "1" opens it. A first run should be the
            // listing and nothing else: the tiles are what the app is for, and a sidebar the
            // user did not ask for costs a column of them before they have seen the thing work.
            // The rail chevron is right there the moment they want it.
            _treeOpen = Services.ThemeManager.GetSetting("TreePanelOpen") == "1";

            // Invariant culture on the round trip: a saved "240.5" must not become unparseable
            // for anyone whose decimal separator is a comma.
            string saved = Services.ThemeManager.GetSetting("TreePanelWidth") ?? string.Empty;
            if (double.TryParse(saved, NumberStyles.Float, CultureInfo.InvariantCulture, out double w))
                _treeWidth = Clamp(w);

            // The tree's style fades it out at every edge with more behind it (ScrollFade.cs).
            ApplyTreePanel(animate: false);   // startup should not slide
        }

        private static double Clamp(double w)
            => Math.Max(TreeWidthMin, Math.Min(TreeWidthMax, w));

        private void TreePanel_Click(object sender, RoutedEventArgs e) => ToggleTreePanel();

        internal void ToggleTreePanel()
        {
            _treeOpen = !_treeOpen;
            if (_treeOpen) LoadDriveRoots();
            ApplyTreePanel(animate: true);
            Services.ThemeManager.SetSetting("TreePanelOpen", _treeOpen ? "1" : "0");

            // Reopening should land on wherever the active tab already is rather than on
            // whatever was selected when it was closed.
            if (_treeOpen && _active.IsBrowsing && !string.IsNullOrEmpty(_active.CurrentFolder))
                _ = RevealInTree(_active.CurrentFolder!);
        }

        // ── Resize ───────────────────────────────────────────────
        // Driven off ActualWidth rather than an accumulated total, so the panel cannot drift
        // away from the pointer when a drag runs into the clamp and the mouse keeps going.
        private void TreeResizeGrip_DragDelta(object sender, DragDeltaEventArgs e)
        {
            if (!_treeOpen) return;

            // On a right-hand tree the grip is on its left edge, so dragging left widens it.
            double change = _treeRight ? -e.HorizontalChange : e.HorizontalChange;
            double next = Clamp(TreeCol.ActualWidth + change);
            if (Math.Abs(next - _treeWidth) < 0.5) return;

            _treeWidth = next;

            // Straight to the column, no animation: a tween would lag the pointer. MinWidth has
            // to move with it, or a Grid column pinned at a MinWidth ignores the new Width.
            TreeCol.BeginAnimation(System.Windows.Controls.ColumnDefinition.WidthProperty, null);
            TreeCol.MinWidth = TreeWidthMin;
            TreeCol.MaxWidth = TreeWidthMax;
            TreeCol.Width    = new GridLength(_treeWidth);
        }

        private void TreeResizeGrip_DragCompleted(object sender, DragCompletedEventArgs e)
            => Services.ThemeManager.SetSetting(
                   "TreePanelWidth", _treeWidth.ToString("0.##", CultureInfo.InvariantCulture));

        // The slide itself is shared with the search panel (PanelSlide.cs) so the two edges of
        // the window move identically.
        private void ApplyTreePanel(bool animate)
        {
            SyncTreeWatchers();   // TreeWatcher.cs - a closed tree watches nothing

            UpdateTreeChevron();

            if (_treeOpen) ShowRail();   // TreeAutohide.cs: an open tree has its rail beside it

            // Nothing to grab while the panel is a zero-width column, and a live grip there
            // would sit on top of the rail.
            TreeResizeGrip.Visibility = _treeOpen ? Visibility.Visible : Visibility.Collapsed;

            // No gap between the rail and the panes, open or shut: the rail's glyphs keep the same
            // space to the grab handle as to the pane, and never move when the tree opens.
            TreeGapCol.Width = new GridLength(0);

            // RIGHT, not Left - and that is not a typo for a left-hand panel.
            //
            // The frozen edge is the one the contents stay glued to while the column narrows,
            // so it decides which way the panel appears to travel. Pinned LEFT, the tree stood
            // still at the window's left edge and overflowed to the right; the results pane is
            // declared after it and so paints over it, which made the collapse read as the
            // window sliding IN over the top of the sidebar. Pinned RIGHT, the tree is glued to
            // the column's inner edge, so it travels LEFT with that edge and slides OUT under
            // the window's own frame - the direction the panel is actually going, and the
            // direction the chevron points. The overflow now runs off the left of the window,
            // where it is clipped for free instead of landing on the rail and the pane.
            //
            // A right-hand tree (TreeDock.cs) has its inner edge on the LEFT, so it freezes there.
            SlideColumn(TreeCol, TreePanel, _treeOpen,
                        _treeWidth, minOpen: TreeWidthMin, maxOpen: TreeWidthMax,
                        freezeAlign: _treeRight ? HorizontalAlignment.Left : HorizontalAlignment.Right,
                        animate: animate,
                        landed: () => { if (!RailAway) HideRail(shown: IsLoaded); });   // at startup the rail is simply away
        }

        /// <summary>The chevron points where the tree is going: toward the window edge to tuck
        /// it away, back toward the results to bring it out, on whichever side it docks. A
        /// right-to-left window shows the tree on its other side but draws the icon font's arrows
        /// as they are, so the arrow swaps there.
        /// Codepoints keep the source ASCII, as everywhere else in this project.</summary>
        private void UpdateTreeChevron()
        {
            bool pointRight = (_treeOpen == _treeRight) != (FlowDirection == FlowDirection.RightToLeft);
            SidebarToggleBtn.Content = ((char)(pointRight ? 0xE76C : 0xE76B)).ToString();
        }

        /// <summary>A language switch turned the window, so the chevron turns with it. WindowBounds.cs keeps the last state.</summary>
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property == FlowDirectionProperty) UpdateTreeChevron();
            if (e.Property == WindowStateProperty) NoteWindowState();
        }
    }
}
