using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

// Tiled panes: splitting, closing and turning them, what a new pane starts with, and which one has focus. Partial of
// MainWindow. The layout itself is a PaneTree (Services/PaneTree.cs) that PaneHost draws (Controls/PaneTiles.cs), and
// dropping a tab on a pane's edge is PaneDrag.cs.
//
// A tab belongs to a pane, and every command reaches its pane through Panes.cs, whose `Pane` is whichever one has
// focus, so nothing else in the window has to know how many there are.
//
// The folder tree and the search panel stay window-wide and follow focus rather than being repeated per pane, which is
// why the focused pane has to be marked: you would lose track of where the tree is about to send you.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // ═══════════════════════════════════════════════════════════
        //  THE PANES
        // ═══════════════════════════════════════════════════════════
        private List<FilePane>? _allPanes;

        /// <summary>Every pane made so far, on screen or put away for the next split.</summary>
        private List<FilePane> AllPanes
        {
            get
            {
                if (_allPanes != null) return _allPanes;
                RightPane.Slot = 1;
                RightPane.TabStrip.ItemsSource = RightPane.Tabs;
                ThemeMotif.SetSecondPane(RightPane, true);
                return _allPanes = [LeftPane, RightPane];
            }
        }

        /// <summary>True with two or more panes on screen.</summary>
        internal bool Tiled => PaneHost.Tree.Count > 1;

        private FilePane? PaneOf(SearchTab t) => AllPanes.FirstOrDefault(p => p.Tabs.Contains(t));

        // Set once startup has read the settings into the panes that exist (MenuBar.cs, the last to do so). A pane
        // made after that reads its own.
        private bool _panesReady;

        private FilePane PaneInSlot(int slot)
        {
            if (AllPanes.FirstOrDefault(p => p.Slot == slot) is { } made) return made;
            var pane = new FilePane { Slot = slot, Visibility = Visibility.Collapsed };
            AllPanes.Add(pane);
            // Trash Polka gives every other pane its other piece, so neighbors do not repeat each other.
            ThemeMotif.SetSecondPane(pane, slot % 2 == 1);
            PaneHost.Children.Add(pane);
            pane.TabStrip.ItemsSource = pane.Tabs;
            if (!_panesReady) return pane;
            InitPaneResultsView(pane);
            InitTabPlacement(pane);
            InitDetailsPane(pane);
            InitMenuBar(pane);
            return pane;
        }

        private FilePane SparePane()
        {
            int slot = 0;
            while (PaneHost.Tree.Panes.Any(p => p.Slot == slot)) slot++;
            return PaneInSlot(slot);
        }

        private void PanesReady()
        {
            _panesReady = true;
            KeepFirstSlot();
        }

        // The last pane standing is the one the window opens with next time, whichever it was, so it takes over the
        // first pane's settings.
        private void KeepFirstSlot()
        {
            if (!_panesReady || Tiled || PaneHost.Tree.Panes[0] is not { Slot: not 0 } last) return;
            string from = PaneKey(last);
            PaneInSlot(0).Slot = last.Slot;
            last.Slot = 0;
            foreach (var pane in AllPanes) ThemeMotif.SetSecondPane(pane, pane.Slot % 2 == 1);
            SavePaneSettings(last, from);
        }

        /// <summary>A new pane shows its folder the way the pane it came from does.</summary>
        private void CopyPaneSettings(FilePane from, FilePane to)
        {
            to.ViewMode = from.ViewMode;
            to.ViewState.TileSize = from.ViewState.TileSize;
            to.ViewState.RowIconSize = from.ViewState.RowIconSize;
            to.ViewState.Density = from.ViewState.Density;
            for (int column = 1; column <= ResultsViewState.LastColumn; column++)
                to.ViewState.SetColumnWidth(column, from.ViewState.GetColumnWidth(column));
            foreach (var pair in DetailsColumnEntries(from).Zip(DetailsColumnEntries(to), (a, b) => (a, b)))
                pair.b.SetVisible(pair.a.GetVisible());
            to.DetailsPaneOpen = from.DetailsPaneOpen;
            to.DetailsPaneOnRight = from.DetailsPaneOnRight;
            to.DetailsPaneUserSized = from.DetailsPaneUserSized;
            to.DetailsPaneWidth = from.DetailsPaneWidth;
            to.DetailsPaneHeight = from.DetailsPaneHeight;
            // The saved choice and not what is showing: a window opened for one shell hides its bar for that job only.
            bool hidden = ThemeManager.GetSetting(MenuBarKey(from)) == "1";
            if (to.MenuBarHidden != hidden) { to.MenuBarHidden = hidden; ApplyMenuBar(to, animate: false); }
            SavePaneSettings(to, PaneKey(from));
        }

        private void SavePaneSettings(FilePane pane, string from)
        {
            string key = PaneKey(pane);
            static string Number(double value) => value.ToString("0.#", CultureInfo.InvariantCulture);
            SetWindowViewSetting("ResultsView" + key, Number(pane.ViewMode));
            SetWindowViewSetting("ResultsTileSize" + key, Number(pane.ViewState.TileSize));
            SetWindowViewSetting("ResultsRowIconSize" + key, Number(pane.ViewState.RowIconSize));
            SetWindowViewSetting(SetDensity + key, Number(pane.ViewState.Density));
            if (GetWindowViewSetting("ResultsSort" + from) is { } sort) SetWindowViewSetting("ResultsSort" + key, sort);
            for (int column = 1; column <= ResultsViewState.LastColumn; column++) SaveColumn(pane, column);   // ResultsView.cs
            foreach (var entry in DetailsColumnEntries(pane))
                ThemeManager.SetSetting("ColVis_" + WindowViewSettingKey("ResultsDetails" + key) + "_" + entry.Key, entry.GetVisible() ? "1" : "0");
            ThemeManager.SetSetting("DetailsPaneOpen" + key, pane.DetailsPaneOpen ? "1" : "0");
            ThemeManager.SetSetting("DetailsPanePosition" + key, pane.DetailsPaneOnRight ? "right" : "bottom");
            ThemeManager.SetSetting("DetailsPaneUserSized" + key, pane.DetailsPaneUserSized ? "1" : "0");
            ThemeManager.SetSetting("DetailsPaneWidth" + key, Number(pane.DetailsPaneWidth));
            ThemeManager.SetSetting("DetailsPaneHeight" + key, Number(pane.DetailsPaneHeight));
            ThemeManager.SetSetting("MenuBarHidden" + key, ThemeManager.GetSetting("MenuBarHidden" + from) ?? "0");
        }

        // ═══════════════════════════════════════════════════════════
        //  SPLIT, TURN, CLOSE
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Ctrl+Shift+P: the focused pane shares its place with a new file list on the folder its tab is in, whatever kind
        /// of tab it is. Beside it where there is room, widening a floating window if that is what it takes, and under it
        /// otherwise.
        /// </summary>
        internal void SplitPane()
        {
            if (!TrySplitPane(PaneSide.Right) && !TrySplitPane(PaneSide.Bottom)) System.Media.SystemSounds.Beep.Play();
        }

        private bool TrySplitPane(PaneSide side)
        {
            // It opens on the same folder: the point of a second pane is usually to work between two places, and the
            // first of them is where you already are. A Linux shell's folder is opened where Windows sees it.
            string? folder = Pane.Active is { } from ? from.LaunchProfile?.BrowsePath(from.CurrentFolder) ?? from.CurrentFolder : null;
            if (AddPane(side) is not { } pane) return false;
            SeedPane(pane, folder);
            return true;
        }

        /// <summary>An empty pane on that side of the focused one, which keeps focus. Null when there is no room.
        /// The caller gives it its first tab.</summary>
        private FilePane? AddPane(PaneSide side)
        {
            var source = Pane;
            if (!MakeRoom(tree => tree.Split(source, side, new object()))) return null;

            var pane = SparePane();
            CopyPaneSettings(source, pane);
            ChangeTiles(tree => tree.Split(source, side, pane));
            CaptureTab(_active);
            return pane;
        }

        // ═══════════════════════════════════════════════════════════
        //  FROM THE KEYBOARD
        // ═══════════════════════════════════════════════════════════
        /// <summary>Alt+F8: a new pane holding nothing but a shell on the folder this tab is in.</summary>
        private void SplitForShell()
        {
            var profile = Terminal.TerminalProfileStore.Default();
            string? folder = profile.StartFolder.Length > 0 ? profile.StartFolder : Pane.Active?.CurrentFolder;
            // An elevated shell opens in a window of its own, so there is no pane to make for it.
            if (NeedsElevatedRelaunch(profile.Elevated, IsElevated)) { OpenShell(profile, folder); return; }

            var pane = AddPane(PaneSide.Right) ?? AddPane(PaneSide.Bottom);
            if (pane == null) { System.Media.SystemSounds.Beep.Play(); return; }
            FocusPaneQuiet(pane);        // Panes.cs
            OpenShell(profile, folder);  // TerminalTabs.cs
            if (pane.Tabs.Count == 0) { ClosePane(pane); return; }
            PaintNewPane();
            FocusTabContent(pane, pane.Active);   // Panes.cs
        }

        // The layout is kept in reading order, so a mirrored window has its left and right the other way round.
        private PaneSide InReadingOrder(PaneSide side)
            => PaneHost.FlowDirection != FlowDirection.RightToLeft ? side
                : side == PaneSide.Left ? PaneSide.Right : side == PaneSide.Right ? PaneSide.Left : side;

        private FilePane? PaneToward(PaneSide side)
            => PaneHost.Tree.Neighbor(Pane, side, new Rect(0, 0, PaneHost.ActualWidth, PaneHost.ActualHeight),
                _ => PaneTiles.LeastPane, PaneTiles.Gap);

        /// <summary>Ctrl+Alt+arrows: focus goes to the pane on that side, and stays put where there is none.</summary>
        private void GoToPane(PaneSide side)
        {
            if (PaneToward(InReadingOrder(side)) is not { Active: { } tab } target) return;
            if (Pane.AddressBox.IsVisible) EndEditAddress();
            FocusPane(target);              // Panes.cs
            FocusTabContent(target, tab);
        }

        /// <summary>
        /// Ctrl+Alt+Shift+arrows: the tab goes to the pane on that side, and where there is none it gets a new one
        /// there. A pane's only tab with no pane that way stays put.
        /// </summary>
        private void MoveTabToward(PaneSide side)
        {
            var source = Pane;
            if (source.Active is not { } tab) return;
            side = InReadingOrder(side);
            var target = PaneToward(side);
            if (target != null) MoveTabToPaneAt(tab, target, target.Tabs.Count);   // PaneDrag.cs
            else if (source.Tabs.Count > 1 && AddPane(side) is { } added)
            {
                target = added;
                MoveTabToPaneAt(tab, target, 0);
                PaintNewPane();
            }
            else { System.Media.SystemSounds.Beep.Play(); return; }
            FocusTabContent(target, tab);
        }

        /// <summary>
        /// Puts the focused pane and its neighbors side by side or one above the other, from the pane bar's menu and Search
        /// Tools. A pane with no neighbors splits that way instead.
        /// </summary>
        internal void SetPaneOrientation(bool sideBySide)
        {
            var pane = Pane;
            if (!PaneHost.Tree.HasNeighbors(pane))
            {
                if (!TrySplitPane(sideBySide ? PaneSide.Right : PaneSide.Bottom)) System.Media.SystemSounds.Beep.Play();
                return;
            }
            if (MakeRoom(tree => tree.Orient(pane, sideBySide))) ChangeTiles(tree => tree.Orient(pane, sideBySide));
            else System.Media.SystemSounds.Beep.Play();
        }

        /// <summary>
        /// Closes a pane whose last tab has gone; its neighbors take the room. <paramref name="focusNext"/> is false
        /// when the caller is about to say where focus goes.
        /// </summary>
        private void ClosePane(FilePane pane, bool focusNext = true)
        {
            bool focused = ReferenceEquals(Pane, pane);
            FilePane next = pane;
            DetachContent(pane);
            pane.Active = null!;
            SyncFolderSizes(pane);   // FolderSizing.cs: nothing to show them in any more
            PaneHost.Change(tree => next = tree.Remove(pane), leaving: pane);
            KeepFirstSlot();
            // Before anything else runs through the focused pane, which must not be one that is gone.
            if (focused)
            {
                if (focusNext) FocusPane(next);
                else FocusPaneQuiet(next);
            }
            TilesChanged();
        }

        // A control has one parent, so a pane lets go of the one it shows before another pane can take it.
        private static void DetachContent(FilePane pane)
        {
            pane.TerminalSlot.Content       = null;
            pane.EditorSlot.Content         = null;
            pane.PerformanceSlot.Content    = null;
            pane.ProcessListSlot.Content    = null;
            pane.EventViewerSlot.Content    = null;
            pane.RegistryEditorSlot.Content = null;
            pane.StorageSlot.Content        = null;
            pane.ConnectionsSlot.Content    = null;
        }

        private void ChangeTiles(Action<PaneTree<FilePane>> change)
        {
            PaneHost.Change(change);
            TilesChanged();
        }

        // Whether a lone tab has its grip, which side of a pane meets the window's edge and which pane is marked all
        // turn on the layout.
        private void TilesChanged()
        {
            WatchTileRoom();
            UpdatePaneWindowMinimum();
            UpdateTabBar();   // Tabs.cs: the strips, then ApplyPaneMargins and the focus ring below
        }

        // ═══════════════════════════════════════════════════════════
        //  ROOM
        // ═══════════════════════════════════════════════════════════
        // The window's own minimum, from the XAML. The panes' minimum is laid over it.
        private Size? _windowMinimum;

        /// <summary>Everything across the window beside the panes, in the content's own units.</summary>
        private double PaneChromeWidth()
        {
            double width = PaneHost.Margin.Left + PaneHost.Margin.Right;
            for (int i = 0; i < ScaleHost.ColumnDefinitions.Count; i++)
                if (i != Grid.GetColumn(PaneHost)) width += ScaleHost.ColumnDefinitions[i].ActualWidth;
            return width;
        }

        /// <summary>
        /// Whether every pane still gets its minimum after a change, tried on a copy of the layout. A floating window
        /// that is too narrow for it may grow as far as its screen has room, and is moved left here if it has to be;
        /// the growing itself is the new window minimum's doing (UpdatePaneWindowMinimum).
        /// </summary>
        private bool MakeRoom(Action<PaneTree<object>> change)
        {
            var copy = PaneHost.Tree.Map<object>(pane => pane);
            change(copy);
            var needed = copy.Minimum(_ => PaneTiles.LeastPane, PaneTiles.Gap);
            if (needed.Height > PaneHost.ActualHeight + 0.5) return false;
            double more = (needed.Width - PaneHost.ActualWidth) * _appScale;
            if (more <= 0.5) return true;
            if (WindowState != WindowState.Normal || IsWindowSnapped()) return false;
            double right = MonitorRoomToGrowRightDip();
            if (right + MonitorRoomToGrowLeftDip() < more) return false;
            if (right < more) ShiftWindowDip(right - more);
            return true;
        }

        private void UpdatePaneWindowMinimum()
        {
            var own = _windowMinimum ??= new Size(MinWidth, MinHeight);
            double width = own.Width, height = own.Height;
            // One pane as well: beside a wide sidebar the window's own minimum leaves it too little.
            var panes = PaneHost.Tree.Minimum(PaneTiles.Least, PaneTiles.Gap);
            double frame = RootGrid.Margin.Left + RootGrid.Margin.Right
                         + WindowFrame.BorderThickness.Left + WindowFrame.BorderThickness.Right;
            width = Math.Max(width, (PaneChromeWidth() + panes.Width) * _appScale + frame);
            if (PaneHost.ActualHeight > 0)
                height = Math.Max(height, ActualHeight - PaneHost.ActualHeight * _appScale + panes.Height * _appScale);
            // Never past the screen. A layout that cannot fit, at a large text size say, shares what there is.
            var work = MonitorWorkAreaDip();
            width = Math.Max(own.Width, Math.Min(width, work.Width));
            height = Math.Max(own.Height, Math.Min(height, work.Height));
            if (Math.Abs(MinWidth - width) > 0.5) MinWidth = width;
            if (Math.Abs(MinHeight - height) > 0.5) MinHeight = height;
        }

        private bool _watchingTileRoom;
        private double _tileChromeWidth, _tileChromeHeight;

        // The sidebar, the search panel and the text size all change what the window needs around the panes.
        private void WatchTileRoom()
        {
            if (_watchingTileRoom) return;
            _watchingTileRoom = true;
            PaneHost.Renested += UpdatePaneWindowMinimum;
            ScaleHost.LayoutUpdated += (_, _) =>
            {
                double width = PaneChromeWidth() * _appScale, height = ActualHeight - PaneHost.ActualHeight * _appScale;
                if (Math.Abs(width - _tileChromeWidth) <= 1 && Math.Abs(height - _tileChromeHeight) <= 1) return;
                _tileChromeWidth = width;
                _tileChromeHeight = height;
                // Queued: the window's size must not change inside the layout pass that reported this.
                Dispatcher.BeginInvoke(new Action(UpdatePaneWindowMinimum), System.Windows.Threading.DispatcherPriority.Background);
            };
        }

        // ═══════════════════════════════════════════════════════════
        //  MARGINS
        // ═══════════════════════════════════════════════════════════
        /// <summary>Each pane's margins, from one place: an inset only where a pane meets the window's edge.</summary>
        internal void ApplyPaneMargins()
        {
            var (outerLeft, outerRight) = PaneEdgeInsets();
            // Only who touches which side matters here, so any large area answers it, laid out or not.
            const double across = 10000;
            foreach (var pair in PaneHost.Tree.Arrange(new Rect(0, 0, across, across), _ => default, PaneTiles.Gap).Panes)
            {
                SetPaneMargin(pair.Key, pair.Value.Left < 0.5 ? outerLeft : 0, pair.Value.Right > across - 0.5 ? outerRight : 0);
                pair.Key.RoomAbove = pair.Value.Top < 0.5 ? _gapAbovePanes : 0;   // TitleTabs.cs
            }
        }

        // The window-edge inset comes from PaneOuterMargin's right: 4 by default, the family gutter, and 0 on 98SE,
        // where a client area fills its frame. Between two panes the gap is PaneTiles' own, the same on every theme.
        // With the tree on the right (TreeDock.cs) the window edge is on the panes' left and the rail gap on their
        // right, so the two outer slots trade places. While an autohide rail is away (TreeAutohide.cs), both sides are
        // window edges.
        private (double Left, double Right) PaneEdgeInsets()
        {
            var om = Application.Current?.TryFindResource("PaneOuterMargin") as Thickness?
                     ?? new Thickness(0, -1, 4, 0);
            if (RailAway) return (om.Right, om.Right);
            return _treeRight ? (om.Right, om.Left) : (om.Left, om.Right);
        }

        // The -1 top tucks the pane's top border under the tab strip, so the active tab and the pane read as one surface
        // rather than being divided by a hairline, and only while there is a strip: with none, the pane's border would
        // land one pixel outside the control and be clipped away.
        //
        // Off whole device rows the pane tucks one stroke further under its tab strip. Its stroke and the active
        // tab's foot otherwise end on the same part-covered device row, and the tab cannot hide a stroke that
        // shares its edge, so the stroke showed there as a line at the join. Tabs below sat on a whole row in a
        // pane that starts at the top, but the lower pane of a stacked split starts wherever the upper one ends,
        // and there the focused ring showed as a faint accent line over a bottom tab at 110%. Windows scaling
        // lands the foot on a part-covered row the same way (a 4K monitor at 150%), so the test is the strip's
        // real device scale (KillerUI TabTuck), checked again on Loaded and DpiChanged.
        private void SetPaneMargin(FilePane p, double left, double right)
        {
            // Top and bottom come from PaneOuterMargin and TabBarMargin, not from literals: how far the pane has to ride
            // up for the tab's fill to cover its top edge is a per-theme number, -1 on most and -2 on 98SE.
            var om = Application.Current?.TryFindResource("PaneOuterMargin") as Thickness?
                     ?? new Thickness(0, -1, 4, 0);
            var tm = Application.Current?.TryFindResource("TabBarMargin") as Thickness?
                     ?? new Thickness(0, 0, 4, 0);

            bool bottom = Grid.GetRow(p.TabBar) == 2;
            bool strip = p.TabBar.Visibility == Visibility.Visible;
            double overlap = strip ? om.Top : 0;
            if (overlap != 0) overlap -= KillerFamily.Windowing.TabTuck.Extra(KillerFamily.Windowing.TabTuck.OffWholeRows(p.TabBar),
                bottom ? p.ResultsPane.BorderThickness.Bottom : p.ResultsPane.BorderThickness.Top);
            // Beside panes whose tabs are in the title bar, one without a strip stays below it (TitleTabs.cs).
            if (!strip && _titleTabs.ContainsKey(p)) overlap = _titleTabsRise * (1 - TitleAway) + om.Top;
            p.ResultsPane.Margin  = new Thickness(left, bottom ? 0 : overlap, right,
                om.Bottom + (bottom ? overlap : 0));
            p.TabFadeGhost.Margin = p.ResultsPane.Margin;
            // In the title bar the strip also clears the wordmark and the caption buttons (TitleTabs.cs).
            var held = _titleTabs.TryGetValue(p, out var insets) ? insets : default;
            p.TabBar.Margin       = new Thickness(Math.Max(tm.Left + left - om.Left, held.Left),
                bottom ? tm.Bottom : tm.Top, Math.Max(right, held.Right), bottom ? tm.Top : tm.Bottom);
        }

        // ═══════════════════════════════════════════════════════════
        //  FOCUS RING
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Marks the focused pane. With one pane the ring would be decoration on the only thing you could possibly be
        /// acting on, so it is cleared. The border brush moves rather than the thickness, so nothing reflows with focus.
        /// </summary>
        internal void UpdatePaneFocusRing()
        {
            bool retro = ThemeManager.Current == Theme.SE98, tiled = Tiled;
            foreach (var p in AllPanes)
            {
                bool lit = tiled && ReferenceEquals(p, Pane);
                bool paneActive = ReferenceEquals(p, Pane) && (tiled || retro);

                // The bars share the active tab's menu tier above the lighter content. 98SE keeps
                // its window-face bars, dimmed on the unfocused panes.
                string barBrush = !retro ? "MenuBackgroundBrush"
                                : tiled && !lit ? "TabInactiveBrush" : "PaneBrush";
                p.LocationRow.SetResourceReference(Panel.BackgroundProperty, barBrush);
                p.TerminalBarRow.SetResourceReference(Border.BackgroundProperty, barBrush);
                p.EditorBarRow.SetResourceReference(Border.BackgroundProperty, barBrush);

                // Toolbar faces share the pane's 98SE focus color through local resources.
                // Clear the override on modern themes so their existing brushes remain live.
                if (retro)
                    p.Resources["SortButtonBrush"] = p.FindResource(barBrush);
                else
                    p.Resources.Remove("SortButtonBrush");

                p.ResultsPane.SetResourceReference(Controls.PaneEdge.LineProperty,
                    lit && !retro ? "TabActiveRingBrush" : "PaneBorderBrush");

                // The pane border draws its whole frame in the brush set above, so the focused
                // pane's accent already runs along the bottom too. The separate bottom overlay is
                // retired: its arc could not meet the border's exactly (Tabs.cs PaneFrameThickness).
                p.PaneFocusBottomEdge.Visibility = Visibility.Collapsed;

                // And the active tab's own sides, via the model so the template can trigger on
                // it. PaneDimmed is the other half: the active tab of a pane that does NOT
                // have focus drops its lip to the dimmed accent. Deliberately not !PaneFocused -
                // with one pane open both are false and that pane's lip stays bright.
                foreach (var t in p.Tabs)
                {
                    t.PaneFocused = paneActive && t.IsActive;
                    t.PaneDimmed  = tiled && !lit && t.IsActive;
                }

                // A pane without focus recedes a little, toward the window behind it, so the
                // one taking keys stands out. Not under a Windows contrast theme, where text
                // keeps its full system colors. Not over 98SE's colored title bar either, which
                // would show through the tabs in it; its unfocused panes have a darker face anyway.
                SetPaneDim(p, tiled && !lit && !SystemParameters.HighContrast && !(retro && TabsInTitleBar));
            }
        }

        private const double InactivePaneOpacity = 0.9;

        private static void SetPaneDim(FilePane pane, bool dim)
        {
            double target = dim ? InactivePaneOpacity : 1;
            if (pane.DimTarget == target) return;
            pane.DimTarget = target;
            pane.BeginAnimation(UIElement.OpacityProperty,
                new System.Windows.Media.Animation.DoubleAnimation(target, Anim.Length())
                {
                    EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                        { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut }
                });
        }

        // ═══════════════════════════════════════════════════════════
        //  FILLING A NEW PANE
        // ═══════════════════════════════════════════════════════════
        // A --demo folder only exists in the fabricated table (DemoFileSystem.cs), so ask it too.
        private static bool FolderIsThere(string? folder)
            => !string.IsNullOrEmpty(folder)
               && (System.IO.Directory.Exists(folder) || (DemoMode && DemoFs.Has(folder!)));

        /// <summary>Gives a new pane focus and its first tab.</summary>
        private void SeedPane(FilePane pane, string? folder)
        {
            // Quiet: FocusPane activates the pane's active tab, and it has none until the next line.
            FocusPaneQuiet(pane);      // Panes.cs
            ActivateTab(CreateTab());  // Tabs.cs
            PaintNewPane();

            // From a tab with no folder (a terminal, a tool, an editor) the pane opens at Home,
            // where a new tab opens, so its tab never carries a folder name it is not showing.
            string target = FolderIsThere(folder) ? folder! : NewTabFolder;   // AddressBar.cs
            if (FolderIsThere(target)) _ = NavigateTo(target);                // Browse.cs
        }

        // A pane that was never on screen still wears its XAML defaults: its view, its buttons and its details strip
        // have to be pushed into it once. The first two walk every live pane themselves (Panes.cs ForEachPane).
        private void PaintNewPane()
        {
            ApplyResultsView();          // ResultsView.cs - view mode, buttons, details header
            UpdateViewOptionButtons();   // ViewOptions.cs - show hidden, folders on top
            foreach (var p in LivePanes()) ApplyDetailsPane(p, animate: false);
            UpdatePaneFocusRing();
        }
    }
}
