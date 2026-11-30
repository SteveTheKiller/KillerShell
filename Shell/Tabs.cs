using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;

// Tab lifecycle + the KillerPDF-style tab strip physics. Partial of MainWindow.
// Each SearchTab is a complete search; the left panel and results pane always show
// the ACTIVE tab (ActivateTab points every ItemsSource/field at it).
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // ═══════════════════════════════════════════════════════════
        //  TAB LIFECYCLE
        // ═══════════════════════════════════════════════════════════
        private SearchTab CreateTab()
        {
            var tab = new SearchTab(FolderTitle(NewTabFolder));   // named for the folder it opens on (AddressBar.cs)
            RestoreWindowSort(tab, Pane);
            var group = new TermGroup();
            group.Terms.Add(new SearchTerm());
            tab.Groups.Add(group);
            tab.StatusMessage = Loc("Str_Status_Ready");
            tab.StatusKey     = "Str_Status_Ready";

            // Each tab owns its engine; callbacks carry the tab so a background
            // tab's search never paints over the active tab's UI.
            tab.Engine.ResultsBatch    += batch => OnResultsBatch(tab, batch);
            tab.Engine.StatusChanged   += msg   => OnStatusChanged(tab, msg);
            tab.Engine.ProgressChanged += n     => OnProgressChanged(tab, n);

            _tabs.Add(tab);
            UpdateTabBar();
            return tab;
        }

        // The tab bar only exists once there are 2+ tabs (like KillerPDF). While it is
        // visible, each top corner squares off ONLY when the tab sitting on it is the active
        // one - first tab owns the top-left, last tab owns the top-right (the tabs fill the
        // strip edge to edge, so those two always reach the pane's corners). The active tab
        // is painted in PaneBrush, so it and the pane have to read as one surface: the strip
        // covers just the 1px the pane is pulled up by (its -1 top margin), and a 6px radius
        // under it leaves ~5px of curve - plus the border stroke along it - showing as a
        // rounded step and a tab-shaped outline. An inactive tab is window-colored, so it is
        // a different surface anyway and the pane keeps its rounding under it. One tab
        // collapses the strip and the pane takes its fully rounded top back. Re-run on tab
        // switch and after a drag-reorder, since either can change which tab owns a corner.
        // Runs for EVERY live pane, not just the focused one: the band takes real height, so a
        // pane that shows it sits lower than a pane that does not, and the two pane tops stopped
        // lining up the moment their tab counts differed.
        private void UpdateTabBar()
        {
            ForEachPane(UpdateTabBarInPane);   // Panes.cs

            // The pane's top margin depends on whether the strip is showing, which is exactly
            // what just changed (DualPane.cs).
            ApplyPaneMargins();

            // Which tab owns the strip's left and right edge can change on any add, close or
            // drag-reorder, and the ring's verticals follow it too.
            UpdatePaneFocusRing();
        }

        /// <summary>A pane shows its tab strip only while it holds more than one tab.</summary>
        internal static bool ShowsTabBar(int tabsInPane) => tabsInPane > 1;

        private void UpdateTabBarInPane()
        {
            // Each pane decides for itself, in dual pane too: the band shows once that pane has a
            // second tab and goes again when it is back to one. A tab dragged in from the other
            // pane is that second tab, so the band appears as it lands (2026-11-11, Steve's call:
            // a single tab sitting in a strip of its own was clutter, and the tops of the two
            // panes differing by the band's height is the accepted cost).
            bool show = ShowsTabBar(Pane.Tabs.Count);
            Pane.TabBar.Visibility = show ? Visibility.Visible : Visibility.Collapsed;

            bool retroTheme = Services.ThemeManager.Current == Services.Theme.SE98;
            bool retroTabs = show && retroTheme;
            if (retroTabs)
            {
                // The pane under a Win98 tab strip is the tab control's PAGE: a raised box whose
                // left column is white (continuing the first tab's white left edge straight
                // down) and whose right and bottom are black outside, #808080 inside. The page
                // edge is 1px on the left and 2px on the right and bottom, reserved as PADDING so
                // the content wells sit inside it and keep their own sunken rings; the lines
                // themselves are the ZIndex-110 overlays inside PaneContent, pulled out into that
                // padding by negative margins so no child can paint over them and the tabs' edge
                // columns line up with the page's.
                Pane.ResultsPane.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
                Pane.ResultsPane.BorderThickness = new Thickness(0);
                // The pane rides 2px up under the band (PaneOuterMargin), so the edge overlays
                // start 2px down: the page's side lines begin on the page line's row, not two
                // rows above it beside the overflow chevron.
                // KillerScan's page (Theme.cs RaisePageBevel): two pixels a side, white then #dfdfdf down the left,
                // #808080 then black down the right and along the foot. The page's two top rows are the strip's
                // join lines (UpdateRetroTabInnerJoin), so the content starts under them, two rows below the pane top.
                Pane.ResultsPane.Padding = new Thickness(2, 2, 2, 2);
                Pane.PaneBevelOuterDark.Margin = new Thickness(-2, 0, -2, -2);
                Pane.PaneBevelOuterDark.BorderThickness = new Thickness(1, 0, 0, 0);
                Pane.PaneBevelOuterLight.Margin = new Thickness(-2, 0, -2, -2);
                Pane.PaneBevelOuterLight.BorderThickness = new Thickness(0, 0, 1, 1);
                Pane.PaneBevelInnerDark.Margin = new Thickness(-1, 1, -1, -1);
                Pane.PaneBevelInnerDark.BorderThickness = new Thickness(1, 0, 0, 0);
                Pane.PaneBevelInnerLight.Margin = new Thickness(-1, 1, -1, -1);
                Pane.PaneBevelInnerLight.BorderThickness = new Thickness(0, 0, 1, 1);
            }
            else if (retroTheme)
            {
                Pane.ResultsPane.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
                Pane.ResultsPane.BorderThickness = new Thickness(1);
                Pane.ResultsPane.Padding = new Thickness(0);
                Pane.PaneBevelOuterLight.Margin = new Thickness(0);
                Pane.PaneBevelInnerLight.Margin = new Thickness(1);
                Pane.PaneBevelOuterDark.Margin = new Thickness(1);
                Pane.PaneBevelOuterDark.BorderThickness = new Thickness(1, 1, 0, 0);
                Pane.PaneBevelOuterLight.BorderThickness = new Thickness(0);
                Pane.PaneBevelInnerDark.BorderThickness = new Thickness(0);
                Pane.PaneBevelInnerLight.BorderThickness = new Thickness(0);
            }
            else
            {
                Pane.ResultsPane.SetResourceReference(Border.BorderBrushProperty, "PaneEdgeBrush");
                Pane.ResultsPane.BorderThickness = PaneFrameThickness();
                Pane.ResultsPane.Padding = new Thickness(0);
                Pane.PaneBevelOuterDark.Margin = new Thickness(0);
                Pane.PaneBevelOuterLight.Margin = new Thickness(0);
                Pane.PaneBevelInnerLight.Margin = new Thickness(1);
                Pane.PaneBevelOuterDark.BorderThickness = new Thickness(0);
                Pane.PaneBevelOuterLight.BorderThickness = new Thickness(0);
                Pane.PaneBevelInnerDark.BorderThickness = new Thickness(0);
                Pane.PaneBevelInnerLight.BorderThickness = new Thickness(0);
            }

            // A tabbed 98SE page holds its content straight inside its own raised edge, as KillerScan's does, so
            // the listing's, terminal's and editor's sunken wells stand down while the strip shows. Without a
            // strip the pane is no tab page and the wells come back.
            foreach (string key in new[] { "PaneBevelLightThickness", "PaneBevelDarkThickness", "PaneBevel2LightThickness", "PaneBevel2DarkThickness" })
            {
                if (retroTabs) Pane.Resources[key] = new Thickness(0);
                else Pane.Resources.Remove(key);
            }

            // Which tabs fit at this width, before anything below asks which is on an edge.
            ApplyTabWindow(Pane);

            // First and last VISIBLE, not first and last in the list. Both are about the strip's
            // own edges: IsLast drops the divider that would otherwise land on the right edge as
            // a stray rule, and IsFirst/IsLast keep the tab from drawing the outer ring side that
            // the band already draws (SearchTab, FilePane.xaml). With tabs windowed out, the tab
            // sitting on an edge is not the one at the end of the collection.
            //
            // And NOT the last visible tab when the chevron is showing: the chevron is what sits
            // on the band's right edge then, so the tab is a middle tab in every way that
            // matters. Told otherwise it dropped the divider that separates it from the chevron
            // AND handed its right side to the band, which drew that side at the band's edge -
            // past the chevron, as a green stripe up the far right with nothing under it.
            bool chevron = Pane.TabOverflowBtn.Visibility == Visibility.Visible;
            bool hostFillsBand = Pane.TabStripHost.Width >=
                Math.Max(0, Pane.TabBar.ActualWidth - (chevron ? TabChevronWidth : 0)) - 0.5;

            var strip = _tabs.Where(t => t.IsStripVisible).ToList();
            foreach (var t in _tabs)
            {
                t.IsFirst = false;
                t.IsLast = false;
                t.BeforeActive = false;
                t.UseRetroTabChrome = retroTabs;
            }
            if (strip.Count > 0)
            {
                strip[0].IsFirst              = true;
                strip[^1].IsLast = !chevron && hostFillsBand;
                // The active tab is the divider on its own sides, so its left neighbour drops its divider.
                int activeIndex = strip.FindIndex(t => t.IsActive);
                if (!retroTabs && activeIndex > 0) strip[activeIndex - 1].BeforeActive = true;
            }

            if (show)
            {
                // The tab band meets the pane's top edge; the lower corners retain the theme radius.
                Pane.ResultsPane.CornerRadius = TabSideCorners(Pane, bottom: false);
                Pane.ScopeBar.CornerRadius    = new CornerRadius(0);
                // The details header carries NO radius of its own. It is the top of the pane only
                // while the location row is hidden, and then PaneContent's clip rounds it to the
                // pane's curve, corner by corner (RefreshPaneClip below). With the row showing it
                // sits under a straight edge, where a curve of its own cut a notch out of the
                // band's top corner wherever the active tab was not above it.
            }
            else
            {
                double r = PaneRadius, b = BarRadius;
                Pane.ResultsPane.CornerRadius   = new CornerRadius(r);
                Pane.ScopeBar.CornerRadius      = new CornerRadius(b, 0, 0, 0);
            }

            // The content clip mirrors ResultsPane.CornerRadius per corner now
            // (FilePane.xaml.cs PaneContent_SizeChanged), so it has to re-run whenever the
            // corners just changed - otherwise a last-active tab squared the pane's border while
            // the clip kept rounding the bar under it.
            ApplyTabPlacementChrome(Pane);
            Pane.RefreshPaneClip();
            // Break the page line under the new active tab NOW, in the same pass that moved the
            // tab's own edges, and again once layout settles. Deferred alone, the break arrived
            // a beat after the tab lit and the strip visibly caught up with itself on every
            // switch.
            UpdateRetroTabInnerJoin(Pane);
            UpdateDetailsTabJoin(Pane);
            var pane = Pane;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                (Action)(() => { UpdateRetroTabInnerJoin(pane); UpdateDetailsTabJoin(pane); pane.UpdateBottomTabPeek(); }));
        }

        // A bottom strip sits right under the details panel, and the active tab opens into it the
        // way it opens into the list or the search summary: the panel's bottom rule breaks across
        // the tab and stays over the inactive tabs and the empty strip. With the search summary
        // showing, the rule divides the panel from the summary instead and runs unbroken.
        private static void UpdateDetailsTabJoin(FilePane pane)
        {
            var edge = pane.DetailsPaneBottomEdge;
            // With nothing under the panel (tabs on top, no search summary) the pane's own 1px
            // border is the bottom edge, and drawing this rule too doubled it to 2px. Hidden, not
            // Collapsed, so ActualWidth survives for the clip math below.
            // A bottom strip's location row sits between the panel and the tabs with its own top rule
            // (TabPlacement.cs ApplyBarPlacement), so the panel meets the tabs only while that row is put away.
            bool stripBelow = Grid.GetRow(pane.TabBar) == 2 && pane.TabBar.Visibility == Visibility.Visible
                && pane.MenuBarHidden;
            edge.Visibility = stripBelow || pane.PaneStatusBar.Visibility == Visibility.Visible
                ? Visibility.Visible : Visibility.Hidden;
            if (!stripBelow || pane.Active == null
                || pane.PaneStatusBar.Visibility == Visibility.Visible || edge.ActualWidth <= 0
                || pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active) is not FrameworkElement activeTab
                || activeTab.ActualWidth <= 0)
            {
                edge.Clip = null;
                return;
            }

            Point origin = activeTab.TranslatePoint(new Point(0, 0), edge);
            double width = edge.ActualWidth, height = Math.Max(1, edge.ActualHeight);
            double left = Math.Max(0, Math.Min(width, Math.Round(origin.X)));
            double right = Math.Max(left, Math.Min(width, Math.Round(origin.X + activeTab.ActualWidth)));
            if (right <= left)
            {
                edge.Clip = null;
                return;
            }
            var visible = new System.Windows.Media.GeometryGroup();
            visible.Children.Add(new System.Windows.Media.RectangleGeometry(new Rect(0, 0, left, height)));
            visible.Children.Add(new System.Windows.Media.RectangleGeometry(new Rect(right, 0, width - right, height)));
            visible.Freeze();
            edge.Clip = visible;
        }

        private static void UpdateRetroTabInnerJoin(FilePane pane)
        {
            pane.RetroTabInnerJoinLeft.Width = 0;
            pane.RetroTabInnerJoinRight.Width = 0;
            pane.RetroTabInnerJoinLeftInner.Width = 0;
            pane.RetroTabPageInner.Visibility = Visibility.Collapsed;

            if (Services.ThemeManager.Current != Services.Theme.SE98 ||
                pane.TabBar.Visibility != Visibility.Visible || pane.Active == null)
                return;

            pane.TabStrip.UpdateLayout();
            if (pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active) is not FrameworkElement activeTab ||
                activeTab.ActualWidth <= 0 || pane.RetroTabInnerJoin.ActualWidth <= 0)
                return;

            // Measure the tab's own Border (the template root), not its container: on 98SE the
            // active tab overhangs its cell by TabActiveMargin's negative sides, the way a
            // selected Win98 tab is wider than its neighbors, and the page line has to break
            // at the tab's real edges rather than at the cell's.
            if (System.Windows.Media.VisualTreeHelper.GetChildrenCount(activeTab) > 0 &&
                System.Windows.Media.VisualTreeHelper.GetChild(activeTab, 0) is FrameworkElement tabRoot && tabRoot.ActualWidth > 0)
                activeTab = tabRoot;

            Point activeOrigin = activeTab.TranslatePoint(new Point(0, 0), pane.RetroTabInnerJoin);
            double joinWidth = pane.RetroTabInnerJoin.ActualWidth;
            double activeLeft = Math.Max(0, Math.Min(joinWidth, Math.Round(activeOrigin.X)));
            double activeRight = Math.Max(activeLeft,
                Math.Min(joinWidth, Math.Round(activeOrigin.X + activeTab.ActualWidth)));
            pane.RetroTabInnerJoinCorner.Width = 0;
            pane.RetroTabFootShadeCorner.Width = 0;
            pane.RetroTabInnerJoinLeftEdge.Width = 0;
            pane.RetroTabFootShadeLeftEdge.Width = 0;
            pane.RetroTabFootShadeLeftInner.Width = 0;
            pane.RetroTabInnerJoinFill.Width = 0;
            pane.RetroTabFootShadeFill.Width = 0;
            if (Grid.GetRow(pane.TabBar) != 2)
            {
                // Top strip: the selected tab's side lines run down through the page's white top
                // line, as a selected Win98 tab does. Its white left edge is at activeLeft, so the
                // line simply carries on through that column; its #808080 right edge is at
                // activeRight - 1 and its black outline one column outside the tab, at activeRight.
                // The break between them shows the page face.
                // The tab's own left column, unclamped: a first tab starts one column left of
                // this canvas, and clamping it to 0 left a 1px stub of white line past the page's
                // left edge.
                // KillerScan's join (RetroTabs.DrawTopEdges): the tab's white and #dfdfdf left columns run on
                // through both page rows; on the right the #808080 stops on the white row and the black a row
                // above it, so the white row runs on under the black's column and the #dfdfdf row under both.
                // The rows end on the page's own right edge, measured from the pane rather than the strip: the white
                // row stops one short of the pane's black column and the #dfdfdf row one short of its #808080 one.
                double paneRight = Math.Round(pane.ResultsPane.TranslatePoint(new Point(pane.ResultsPane.ActualWidth, 0), pane.RetroTabInnerJoin).X);
                if (paneRight > 1) joinWidth = paneRight - 1;
                double outer = Math.Min(joinWidth, activeRight);
                double tabLeft = Math.Round(activeOrigin.X);
                pane.RetroTabInnerJoinLeft.Width = Math.Max(0, Math.Min(joinWidth, tabLeft + 1));
                Canvas.SetLeft(pane.RetroTabInnerJoinLeft, 0);
                pane.RetroTabInnerJoinLeftInner.Width = tabLeft + 1 >= 0 && tabLeft + 1 < joinWidth ? 1 : 0;
                Canvas.SetLeft(pane.RetroTabInnerJoinLeftInner, tabLeft + 1);
                pane.RetroTabInnerJoinCorner.Width = activeRight - 1 > activeLeft ? 1 : 0;
                Canvas.SetLeft(pane.RetroTabInnerJoinCorner, activeRight - 1);
                pane.RetroTabInnerJoinRight.Width = Math.Max(0, joinWidth - outer);
                Canvas.SetLeft(pane.RetroTabInnerJoinRight, outer);

                double innerWidth = Math.Max(0, joinWidth - 1);
                pane.RetroTabPageInner.Visibility = Visibility.Visible;
                pane.RetroTabPageInnerLeft.Width = Math.Max(0, Math.Min(innerWidth, tabLeft));
                Canvas.SetLeft(pane.RetroTabPageInnerLeft, 0);
                pane.RetroTabPageInnerTabLight.Width = tabLeft >= 0 && tabLeft < innerWidth ? 1 : 0;
                Canvas.SetLeft(pane.RetroTabPageInnerTabLight, tabLeft);
                pane.RetroTabPageInnerTabInner.Width = tabLeft + 1 >= 0 && tabLeft + 1 < innerWidth ? 1 : 0;
                Canvas.SetLeft(pane.RetroTabPageInnerTabInner, tabLeft + 1);
                double innerRight = Math.Min(innerWidth, activeRight - 1);
                pane.RetroTabPageInnerRight.Width = Math.Max(0, innerWidth - innerRight);
                Canvas.SetLeft(pane.RetroTabPageInnerRight, innerRight);
                return;
            }

            // Bottom strip: the page foot is two lines, black (this canvas) over #808080 (the
            // shade canvas a row above). The selected tab wears the same edge as a top tab, flipped
            // (tabWin98Edge): white at activeLeft, #dfdfdf next to it, #808080 at activeRight - 1 and
            // black at activeRight. The join is KillerScan's top join (RetroTabs.DrawTopEdges) turned
            // over: the white and #dfdfdf columns run through both foot rows, the #808080 column runs
            // up through the black row into the #808080 one, and the black column meets the black row.
            // The shade starts one pixel in, leaving the page's white left edge to meet the black foot.
            pane.RetroTabInnerJoinLeft.Width = activeLeft;
            Canvas.SetLeft(pane.RetroTabInnerJoinLeft, 0);
            pane.RetroTabInnerJoinLeftEdge.Width = 1;
            Canvas.SetLeft(pane.RetroTabInnerJoinLeftEdge, activeLeft);
            pane.RetroTabInnerJoinCorner.Width = activeRight - 1 > activeLeft + 1 ? 1 : 0;
            Canvas.SetLeft(pane.RetroTabInnerJoinCorner, activeRight - 1);
            pane.RetroTabInnerJoinRight.Width = Math.Max(0, joinWidth - activeRight);
            Canvas.SetLeft(pane.RetroTabInnerJoinRight, activeRight);

            double shadeOffset = Math.Round(pane.RetroTabFootShade.TranslatePoint(new Point(0, 0), pane.RetroTabInnerJoin).X);
            double shadeWidth = pane.RetroTabFootShade.ActualWidth;
            pane.RetroTabFootShadeLeft.Width = Math.Max(0, activeLeft - 1 - shadeOffset);
            Canvas.SetLeft(pane.RetroTabFootShadeLeft, 1);
            pane.RetroTabFootShadeLeftEdge.Width = 1;
            Canvas.SetLeft(pane.RetroTabFootShadeLeftEdge, activeLeft - shadeOffset);
            // The tab's #dfdfdf left column runs through both foot rows too, as it runs through the
            // page's top rows on a top strip, so the face never shows a notch beside the white edge.
            pane.RetroTabInnerJoinLeftInner.Width = activeLeft + 1 < joinWidth ? 1 : 0;
            Canvas.SetLeft(pane.RetroTabInnerJoinLeftInner, activeLeft + 1);
            pane.RetroTabFootShadeLeftInner.Width = activeLeft + 1 - shadeOffset < shadeWidth ? 1 : 0;
            Canvas.SetLeft(pane.RetroTabFootShadeLeftInner, activeLeft + 1 - shadeOffset);
            // The break opens the tab into the page: both foot rows between its edges wear the tab's
            // own face, as the page's top rows do under a selected top tab.
            double fillWidth = Math.Max(0, activeRight - activeLeft - 3);
            foreach (var (fill, offset) in new[] { (pane.RetroTabInnerJoinFill, 0.0), (pane.RetroTabFootShadeFill, shadeOffset) })
            {
                fill.Width = fillWidth;
                Canvas.SetLeft(fill, activeLeft + 2 - offset);
                fill.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background") { Source = activeTab });
            }
            pane.RetroTabFootShadeRight.Width = Math.Max(0, shadeWidth - (activeRight - 1 - shadeOffset));
            Canvas.SetLeft(pane.RetroTabFootShadeRight, activeRight - 1 - shadeOffset);
        }

        /// <summary>
        /// The pane's outer corner radius, from the theme: 6 on the twelve rounded themes, 0 on a
        /// flat one. Every radius in this file used to be the literal 6 or 5, which is why the
        /// terminal and the listing kept three rounded corners on 98SE however many CornerRadius
        /// attributes in the markup were zeroed - these are assigned from code and overwrite
        /// whatever the XAML said, on every tab change.
        /// </summary>
        private static double PaneRadius => RadiusOf("PaneCornerRadiusValue", 6.0);

        /// <summary>The active tab's own corner (TabActiveCornerRadius, FilePane.xaml's IsActive trigger): KillerPDF's
        /// 8 on the rounded themes, 0 on 98SE. It was a literal 3 from before the tabs took the 8, which left the bar's
        /// top corners nearly square beside the tabs' curves (Steve, 2026-11-28).</summary>
        private static double TabRadius => Application.Current?.TryFindResource("TabActiveCornerRadius") is CornerRadius c ? c.TopLeft : 8.0;

        /// <summary>
        /// The pane's corners with tabs showing. The two on the tab side take the active tab's own
        /// curve rather than a hard right angle at each end of the band; one with the active
        /// tab right over it stays square, where that tab runs straight down into the pane's side.
        /// The other two keep the pane radius. Square throughout on a flat theme.
        /// </summary>
        private static CornerRadius TabSideCorners(FilePane pane, bool bottom)
        {
            double r = PaneRadius, t = r > 0 ? TabRadius : 0;
            bool left = false, right = false;
            if (pane.TabStrip.ItemsSource is System.Collections.IEnumerable items)
                foreach (var tab in items.OfType<SearchTab>())
                {
                    if (!tab.IsActive) continue;
                    left |= tab.IsFirst;
                    right |= tab.IsLast;
                }
            double l = left ? 0 : t, rt = right ? 0 : t;
            return bottom ? new CornerRadius(r, r, rt, l) : new CornerRadius(l, rt, r, r);
        }

        /// <summary>
        /// The pane's whole frame, drawn by the pane border itself: the side and top stroke
        /// (PaneEdgeSideThickness) plus the edge opposite the tabs (PaneEdgeBottomThickness).
        /// That last edge used to be a separate overlay, ResultsPaneBottomEdge, and two shapes
        /// meeting at one rounded corner never line up exactly: on a 150% display the overlay's
        /// arc sat two device pixels inside the border's on the left and one on the right, which
        /// is the lopsided corner opposite the tabs. One border draws one arc per corner. The
        /// pane already clips its contents inside the stroke (PickerBorder), so nothing can
        /// paint over the edge, which was the overlay's reason to exist. TabPlacement reverses
        /// this for a bottom strip like any other thickness.
        /// </summary>
        internal static Thickness PaneFrameThickness()
        {
            var side = Application.Current?.TryFindResource("PaneEdgeSideThickness") as Thickness? ?? new Thickness(1, 1, 1, 0);
            var foot = Application.Current?.TryFindResource("PaneEdgeBottomThickness") as Thickness? ?? new Thickness(0, 0, 0, 1);
            return new Thickness(side.Left + foot.Left, side.Top + foot.Top, side.Right + foot.Right, side.Bottom + foot.Bottom);
        }

        /// <summary>The nested-bar radius: the scope bar and the details header, 5 / 0.</summary>
        private static double BarRadius => RadiusOf("BarCornerRadiusValue", 5.0);

        // A Double, not a CornerRadius resource: these are built per corner from first/last-tab
        // state, so what is needed is the scalar, not a ready-made set of four.
        private static double RadiusOf(string key, double fallback)
            => Application.Current?.TryFindResource(key) is double d && d >= 0 ? d : fallback;

        // ═══════════════════════════════════════════════════════════
        //  OVERFLOW
        // ═══════════════════════════════════════════════════════════
        // The strip is a UniformGrid, so every tab takes an equal share of the band whatever the
        // count - right up to a point, and then off a cliff. Eight tabs in a half-width pane came
        // out around forty pixels each: "~\D_ x", which is not a label, it is a shape. A tab you
        // cannot read is a tab you have to click to identify, and at that point the strip has
        // stopped being navigation.
        //
        // So the COUNT is capped rather than the width. As many tabs as fit at TabFloorWidth are
        // shown and the rest are collapsed - UniformGrid ignores a collapsed child when it
        // divides the band, so the survivors still fill it edge to edge with no arithmetic here.
        // The chevron at the right end lists the collapsed tabs, so nothing is unreachable.
        //
        // Scrolling was the other option and is what a browser does. It lost because the band is
        // a bordered surface the pane's focus ring runs along, and a scrolled band cannot be edge
        // to edge - the ring would have to stop somewhere that is not a corner. The chevron keeps
        // the strip one complete object and puts the overflow in a list, which is how the
        // family's toolbars already shed their groups (KillerPDF SettingsPanel.cs).

        /// <summary>Narrowest a tab may get before the strip stops taking more.</summary>
        /// <remarks>
        /// At 160px, the icon, close button, and padding still leave enough room to identify
        /// tool and folder titles before the overflow menu takes over.
        /// </remarks>
        private const double TabFloorWidth = 160;

        /// <summary>Widest a tab may grow when only a few tabs are open.</summary>
        /// <remarks>KillerPDF's 165px (#528), matching the tab face's MaxWidth in FilePane.xaml. A long
        /// title fades and scrolls on hover (TabTitleScroll) instead of widening the tab.</remarks>
        private const double TabCeilingWidth = 165;

        /// <summary>What the chevron takes out of the band while it is showing.</summary>
        private const double TabChevronWidth = 26;

        /// <summary>
        /// Decide which of <paramref name="p"/>'s tabs are in the strip at its current width, and
        /// show or hide the chevron. Called from UpdateTabBarInPane, before anything reads which
        /// tab is on an edge.
        /// </summary>
        /// <remarks>
        /// The window is a contiguous RUN, not a set: tabs keep their order and their neighbors,
        /// so a strip that has moved still reads like the tab bar it was. It shifts the least it
        /// can to keep the active tab on screen, which is the one invariant that matters - a tab
        /// you just switched to and cannot see is worse than no strip at all.
        /// </remarks>
        private static void ApplyTabWindow(FilePane p)
        {
            var tabs = p.Tabs;
            int n = tabs.Count;
            if (n == 0)
            {
                p.TabOverflowBtn.Visibility = Visibility.Collapsed;
                p.TabStripHost.Width = 0;
                return;
            }

            // ActualWidth is 0 until the band has been measured once - on the first pass, and on
            // any pass that runs while the pane is collapsed. Falling back to the pane's own
            // width keeps the answer sane instead of capping the strip at one tab and having to
            // be undone by the SizeChanged that follows.
            double avail = p.TabBar.ActualWidth > 0 ? p.TabBar.ActualWidth : p.ActualWidth;
            // TabEdgeOverhang: 98SE's right edges hang outside the last tab, so the strip leaves room for them.
            double overhang = p.TryFindResource("TabEdgeOverhang") is double o ? o : 0;
            avail = Math.Max(0, avail - p.NewTabBtn.Width -
                p.NewTabBtn.Margin.Left - p.NewTabBtn.Margin.Right - overhang);

            // Two passes, because the chevron's width changes the answer that decides whether
            // there is a chevron. Asked without it first: if everything fits there is none, and
            // the whole band belongs to the strip.
            int cap = (int)(avail / TabFloorWidth);
            bool overflow = cap < n;
            if (overflow)
            {
                cap = Math.Max(1, (int)((avail - TabChevronWidth) / TabFloorWidth));
                if (cap >= n) overflow = false;
            }

            p.TabOverflowBtn.Visibility = overflow ? Visibility.Visible : Visibility.Collapsed;

            double stripAvail = Math.Max(0, avail - (overflow ? TabChevronWidth : 0));
            int visibleCount = overflow ? cap : n;
            p.TabStripHost.Width = Math.Max(TabFloorWidth,
                Math.Min(stripAvail, visibleCount * TabCeilingWidth));

            int start = 0;
            if (overflow)
            {
                // Clamped before the active tab is considered, so a window left pointing past the
                // end by a close does not survive as a scroll nobody asked for.
                start = Math.Max(0, Math.Min(p.TabWindow, n - cap));

                int active = p.Active == null ? -1 : tabs.IndexOf(p.Active);
                if      (active >= 0 && active < start)           start = active;
                else if (active >= 0 && active > start + cap - 1) start = active - cap + 1;

                p.TabWindow = start;
            }
            else
            {
                p.TabWindow = 0;
                cap = n;
            }

            for (int i = 0; i < n; i++)
                tabs[i].IsStripVisible = i >= start && i < start + cap;
        }

        /// <summary>The band was resized, so the strip may hold a different number of tabs.</summary>
        /// <remarks>
        /// Goes through UpdateTabBar rather than calling ApplyTabWindow alone: a different set of
        /// visible tabs is a different first and last tab, and those are the pane's corner
        /// rounding and the focus ring's outer verticals as much as they are the strip.
        /// </remarks>
        internal void TabBarResized(FilePane p)
        {
            if (p.Tabs.Count == 0 || _inTabResize) return;

            // Reentrancy guard, not an optimization. UpdateTabBar reaches ApplyPaneMargins and
            // flips the band's own Visibility, either of which can raise SizeChanged again from
            // inside this call - and a layout loop in WPF is not a slow app, it is a hung one.
            // The pass that follows would compute the same answer anyway.
            _inTabResize = true;
            try     { UpdateTabBar(); }
            finally { _inTabResize = false; }
        }

        private bool _inTabResize;

        /// <summary>The chevron lists only tabs collapsed out of this pane's strip.</summary>
        /// <remarks>
        /// Built on each open rather than kept because titles change on every save, navigation,
        /// and rename.
        /// </remarks>
        internal void TabOverflowMenu(FilePane p)
        {
            FocusPane(p);   // Panes.cs - the click already did this, but the menu acts on p

            var menu = BuildTabOverflowMenu(p);
            // The chevron keeps the accent while its list is open, as the rail's toggles do.
            p.TabOverflowBtn.Tag = "on";
            menu.Closed += (_, _) => p.TabOverflowBtn.Tag = null;
            menu.IsOpen = true;
        }

        /// <summary>
        /// The overflow list for this pane, not yet open. Rows are built with their neutral icon
        /// at once; whether a real shell icon applies is settled off the UI thread afterwards
        /// (ResolveOverflowIcons), so a dead network path never holds the dropdown back.
        /// </summary>
        internal ContextMenu BuildTabOverflowMenu(FilePane p)
        {
            var menu = new ContextMenu
            {
                Placement       = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                PlacementTarget = p.TabOverflowBtn,
            };
            var pending = new List<(MenuItem Item, SearchTab Tab, int Size)>();
            var hidden = p.Tabs.Where(t => !t.IsStripVisible).ToList();
            // Two rows with the same title (two "Documents" folders on different drives) are told
            // apart by the folder each one sits in, as a muted second part of the row. A title that
            // already spells out its path ("~\Documents") needs no help.
            var sharedNames = new HashSet<string>(hidden.GroupBy(t => t.Title.Trim(), StringComparer.OrdinalIgnoreCase)
                .Where(g => g.Count() > 1).Select(g => g.Key), StringComparer.OrdinalIgnoreCase);

            foreach (var t in hidden)
            {
                var tab = t;   // captured per row, not per loop

                // A close X at the END of the row, like KillerPDF's recent-documents dropdown, so
                // a tab can be shut from the list without switching to it first. The header
                // becomes a DockPanel rather than a string: the title takes the remaining width
                // and the X docks right, so every row's X lines up.
                // The tab's own close: the same "x" at the tab's 17 in its 24px box. The negative
                // top and bottom margins keep the row as tall as any other menu row, since a 24px
                // box laid out at full height made every row 38px with the words floating in it.
                // The lowercase x sits on the text's baseline, 2px under the row's middle, so the
                // box rides 2px high; and it reaches 8px past the row so the glyph, not its empty
                // box, ends the same 16px from the card's edge as the icon starts from the other.
                var closeBtn = new Button
                {
                    Content = "x",
                    Style = (Style)FindResource("DangerButton"),
                    Width = 24,
                    Height = 24,
                    FontSize = 17,
                    Padding = new Thickness(0),
                    Margin = new Thickness(12, -6, -8, -2),
                    FocusVisualStyle = null,
                    VerticalAlignment = VerticalAlignment.Center,
                    ToolTip = TryFindResource("Str_TT_CloseTab"),
                };

                var label = new TextBlock
                {
                    Text = tab.Title,
                    VerticalAlignment = VerticalAlignment.Center,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    // Bold rather than a check mark: IsChecked draws into the Icon slot, which
                    // the tab's own icon is already using, and the two cannot both show.
                    FontWeight = tab.IsActive ? FontWeights.Bold : FontWeights.Normal,
                };
                if (sharedNames.Contains(tab.Title.Trim()) && OverflowParent(tab) is { } parent)
                {
                    var where = new System.Windows.Documents.Run("  " + parent) { FontWeight = FontWeights.Normal };
                    where.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "MutedTextBrush");
                    label.Inlines.Add(where);
                }

                // 8px from the icon to the words; the header column sizes to the widest row, so
                // the X sits 12px past the longest title and every X lines up under it.
                var row = new DockPanel { LastChildFill = true, Margin = new Thickness(8, 0, 0, 0) };
                DockPanel.SetDock(closeBtn, Dock.Right);
                row.Children.Add(closeBtn);
                row.Children.Add(label);

                var item = new MenuItem
                {
                    Header = row,
                    Icon = OverflowArt(tab, out bool folder),   // below
                    // 8px each side, the same as the menu's 8px around its rows.
                    Padding = new Thickness(8, 6, 8, 6),
                };
                if (folder) pending.Add((item, tab, 16));

                var capturedTab = tab;
                closeBtn.Click += (s, e) =>
                {
                    // Handled, or the click bubbles to the MenuItem underneath and switches to
                    // the very tab that is being closed before the close runs.
                    e.Handled = true;
                    menu.IsOpen = false;
                    FocusPane(p);
                    CloseTab(capturedTab);          // Tabs.cs
                };

                item.Click += (_, _) => { FocusPane(p); SwitchToTab(capturedTab); };
                WireOverflowRowDrag(p, capturedTab, item, menu);   // OverflowDrag.cs - drag the row onto the strip
                menu.Items.Add(item);
            }

            ResolveOverflowIcons(pending);
            return menu;
        }

        /// <summary>
        /// Swaps each row's neutral icon for the real shell icon once its path is known to be
        /// reachable. The probes run on a background thread under one budget; the rows are
        /// updated back on the UI thread.
        /// </summary>
        private void ResolveOverflowIcons(List<(MenuItem Item, SearchTab Tab, int Size)> rows)
        {
            var work = new List<(MenuItem Item, int Size, List<(string Path, bool IsDirectory)> Candidates)>();
            foreach (var (item, tab, size) in rows)
            {
                var candidates = IconCandidates(tab);
                if (candidates.Count > 0) work.Add((item, size, candidates));
            }
            if (work.Count == 0) return;

            var probe = TabIconPathExists;
            var dispatcher = Dispatcher;
            _ = Task.Run(() =>
            {
                var dirs = Services.Reachability.Reachable(
                    work.SelectMany(w => w.Candidates).Where(c => c.IsDirectory).Select(c => c.Path).Distinct(StringComparer.OrdinalIgnoreCase),
                    path => probe(path, true), TimeSpan.FromSeconds(2), true);
                var files = Services.Reachability.Reachable(
                    work.SelectMany(w => w.Candidates).Where(c => !c.IsDirectory).Select(c => c.Path).Distinct(StringComparer.OrdinalIgnoreCase),
                    path => probe(path, false), TimeSpan.FromSeconds(2), false);
                var liveDirs = new HashSet<string>(dirs, StringComparer.OrdinalIgnoreCase);
                var liveFiles = new HashSet<string>(files, StringComparer.OrdinalIgnoreCase);

                var swaps = new List<(MenuItem Item, string Path, bool IsDirectory, int Size)>();
                foreach (var w in work)
                    foreach (var c in w.Candidates)
                        if (c.IsDirectory ? liveDirs.Contains(c.Path) : liveFiles.Contains(c.Path))
                        {
                            swaps.Add((w.Item, c.Path, c.IsDirectory, w.Size));
                            break;
                        }
                if (swaps.Count == 0) return;

                try
                {
                    dispatcher.BeginInvoke(new Action(() =>
                    {
                        foreach (var (item, path, isDirectory, size) in swaps)
                            item.Icon = new Image
                            {
                                Width = size, Height = size,
                                Source = Services.IconCache.For(path, size, isDirectory: isDirectory),
                            };
                    }));
                }
                catch (Exception ex) when (ex is InvalidOperationException or TaskCanceledException) { }
            });
        }

        private static readonly TabFolderIconConverter StripIcon = new();

        /// <summary>
        /// An overflow row's icon: the very picture the tab strip gives the tab, at 16. A folder
        /// tab starts on the generic folder art and is marked so ResolveOverflowIcons swaps in its
        /// real folder icon off the UI thread, because the strip's converter checks the folder on
        /// disk and a dead network path would hold the dropdown back.
        /// </summary>
        private FrameworkElement OverflowArt(SearchTab tab, out bool folder)
        {
            bool tool = tab.IsTerminal || tab.IsEditor || tab.IsProcessList || tab.IsEventViewer
                || tab.IsPerformanceMonitor || tab.IsRegistryEditor || tab.IsStorageAnalyzer;
            folder = !tool && tab.IsBrowsing && !tab.IsSearching && !string.IsNullOrEmpty(tab.CurrentFolder)
                && !IsThisPc(tab.CurrentFolder);
            var source = folder
                ? Services.IconCache.Art("folder_icon")
                : StripIcon.Convert(tab, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture) as ImageSource;
            if (source == null) return NeutralTabIcon(tab, 16);
            var image = new Image { Width = 16, Height = 16, Source = source, Stretch = Stretch.Uniform };
            RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
            return image;
        }

        /// <summary>The folder a browsing tab's folder sits in, home written as ~, or null.</summary>
        private static string? OverflowParent(SearchTab tab)
        {
            if (string.IsNullOrEmpty(tab.CurrentFolder)) return null;
            string? parent = System.IO.Path.GetDirectoryName(tab.CurrentFolder.TrimEnd('\\'));
            if (string.IsNullOrEmpty(parent)) return null;
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            if (home.Length > 0 && parent!.StartsWith(home, StringComparison.OrdinalIgnoreCase))
                parent = "~" + parent.Substring(home.Length);
            return parent;
        }

        internal Func<string, bool, bool> TabIconPathExists { get; set; } = (path, isDirectory) =>
            isDirectory ? System.IO.Directory.Exists(path) : System.IO.File.Exists(path);

        /// <summary>
        /// A tab's icon for the overflow dropdown. Real shell icons where a real path exists
        /// (a folder or an open document), a plain color swatch otherwise.
        /// </summary>
        /// <remarks>
        /// NOT an MDL2 glyph TextBlock (2026-08-02, third attempt at this row's icon):
        /// two different glyph techniques - a plain Style assignment, then a
        /// SetResourceReference wrapped in a Viewbox - both rendered every row as the exact same
        /// shape regardless of which codepoint was actually requested, which is not something a
        /// resource-lookup or a clipping bug explains. Recents.cs's folder icons in this same
        /// MenuItem.Icon slot, built from IconCache rather than a font glyph, were never reported
        /// broken - so this sidesteps font rendering in this spot entirely rather than trying a
        /// fourth variation of a technique that has now failed twice.
        /// </remarks>
        private FrameworkElement OverflowRowIcon(SearchTab tab, int size = 16)
        {
            foreach (var (path, isDirectory) in IconCandidates(tab))
            {
                bool reachable = Services.Reachability.Reachable(
                    new[] { path }, candidate => TabIconPathExists(candidate, isDirectory),
                    TimeSpan.FromMilliseconds(40), isDirectory).Count > 0;
                if (reachable)
                    return new Image
                    {
                        Width = size, Height = size,
                        Source = Services.IconCache.For(path, size, isDirectory: isDirectory),
                    };
            }
            return NeutralTabIcon(tab, size);
        }

        /// <summary>
        /// The paths whose own shell icon could stand for this tab, best first: the folder a
        /// browsing tab shows, an open document, a shell's exe.
        /// </summary>
        /// <remarks>
        /// A shell tab gets the SYSTEM's own PowerShell/cmd icon - the exact exe TermExePath
        /// names (TerminalProfile.ExePath, set alongside Term in TerminalTabs.cs) - rather
        /// than an app-drawn glyph. Unset in demo mode on purpose (CreateDemoTerminalTab):
        /// that path is real and local, and a demo screenshot fabricates everything else
        /// about a shell tab specifically to avoid putting anything of THIS machine on screen.
        /// </remarks>
        private static List<(string Path, bool IsDirectory)> IconCandidates(SearchTab tab)
        {
            var found = new List<(string, bool)>();
            if (tab.IsBrowsing && !string.IsNullOrEmpty(tab.CurrentFolder))
                found.Add((tab.CurrentFolder, true));
            if (tab.Editor != null && !tab.Editor.IsUntitled)
                found.Add((tab.Editor.FilePath, false));
            if (tab.IsTerminal && tab.TermExePath is string exePath && exePath.Length > 0)
                found.Add((exePath, false));
            return found;
        }

        /// <summary>The icon a row wears before, or without, a real shell icon.</summary>
        private FrameworkElement NeutralTabIcon(SearchTab tab, int size)
        {
            // Match the visible tab and the folder tree: Storage Analyzer is a disk tool, so its
            // overflow row uses the same theme-aware drive artwork rather than a status dot.
            if (tab.IsStorageAnalyzer)
            {
                return new Image
                {
                    Width = size, Height = size,
                    Source = Services.IconCache.Art("drive_icon", size),
                };
            }

            // A document with no file to ask the shell about (untitled, or one that went away)
            // wears the bundled text document art, not a dot: it is still a document, and the dot's
            // centered box pushed the card title a dot-width right of where an icon puts it.
            if (tab.Editor != null && Services.IconCache.Art("text_document_icon", size) is { } doc)
                return new Image { Width = size, Height = size, Source = doc };

            // A Processes tab, an Event Viewer tab, a Performance tab, or a document/shell with no
            // real file to ask Explorer about (untitled, demo mode, a folder that has since been
            // deleted/unplugged): nothing real to show an icon of, so a small color dot stands
            // in - a shell in the accent, a Processes tab in DangerRed, an Event Viewer tab in
            // WarningAmber, a Performance tab in InfoBlue (all fixed, non-theme keys already used
            // for status color elsewhere - Controls.xaml), anything else muted.
            var dot = new System.Windows.Shapes.Ellipse { Width = size / 2, Height = size / 2, Margin = new Thickness(size / 4) };
            string brush = tab.IsTerminal ? "PrimaryBrush"
                : tab.IsProcessList         ? "DangerRed"
                : tab.IsEventViewer         ? "WarningAmber"
                : tab.IsPerformanceMonitor  ? "InfoBlue"
                : tab.IsRegistryEditor      ? "PrimaryBrush"
                : "MutedTextBrush";
            dot.SetResourceReference(System.Windows.Shapes.Shape.FillProperty, brush);
            return dot;
        }

        // Save the focused pane's editable fields into the outgoing tab. A pane briefly has no
        // active tab while it is being seeded, emptied, moved or closed; those are valid
        // lifecycle states, not a tab whose fields can be captured.
        private void CaptureTab(SearchTab? t)
        {
            if (t == null) return;

            // Focus can move between panes from the same input event. Keep one pane for this
            // whole snapshot so the fields and selected rows cannot come from different panes.
            var pane = Pane;
            t.RootPath        = pane.RootPathBox.Text;
            t.IncludePatterns = IncludePatternsBox.Text;
            t.ExcludePatterns = ExcludePatternsBox.Text;
            t.CaseSensitive   = CaseSensitiveCheck.IsChecked == true;

            // ...and which rows were selected, as PATHS (SearchTab.SelectedPaths). Nothing else
            // remembers a tab's selection, so without this, switching to another tab and coming
            // back leaves the list - and the details strip with it - blank: the return trip
            // re-binds ResultsList.ItemsSource, and assigning ItemsSource empties the ListBox's
            // selection. Paths rather than the SearchResult rows themselves because a browsing
            // tab re-lists its folder on activation, so the objects that were selected do not
            // survive either.
            //
            // Guarded on the list actually showing THIS tab's results. CaptureTab is always
            // called for the focused pane's active tab, so it normally is; reading the selection
            // off a list bound to something else would store another tab's rows here, and
            // storing an empty list instead would throw away what this tab had.
            if (ReferenceEquals(pane.ResultsList.ItemsSource, t.Results))
                t.SelectedPaths = [.. pane.ResultsList.SelectedItems
                    .OfType<SearchResult>().Select(r => r.FilePath)];
        }

        // Point the whole UI at a tab: collections, config boxes, status, counters, button label.
        private void ActivateTab(SearchTab t, bool updateShared = true)
        {
            // Cancel a half-typed address edit before the switch. Clicking a tab does not move
            // keyboard focus off the address TextBox (a Border press takes no focus), so
            // LostFocus never fired and the box stayed visible carrying the OLD tab's path over
            // the new tab. Same cancel-not-commit rule as clicking away.
            if (Pane.AddressBox.Visibility == Visibility.Visible)
            {
                Pane.AddressBox.Visibility     = Visibility.Collapsed;
                Pane.ScopePathLabel.Visibility = Visibility.Visible;
            }

            _active = t;
            foreach (var tab in _tabs) tab.IsActive = tab == t;

            // The whole strip, not just the ring. Switching tabs can move the overflow window
            // (the incoming tab may be behind the chevron), which changes which tab sits on each
            // edge, which is the pane's corner rounding and the ring's outer verticals - and the
            // ring is the last thing UpdateTabBar does anyway.
            UpdateTabBar();

            if (updateShared)
            {
                TermsList.ItemsSource   = t.Groups;
                FiltersList.ItemsSource = t.Filters;
            }

            // Only re-bind when the collection actually CHANGES. Assigning ItemsSource resets
            // the ListBox's selection even when handed the very same collection back, so
            // re-activating a tab that this pane is already showing threw away whatever row was
            // selected - which is what happened clicking pane 2 and then clicking pane 1's tab
            // again: the file you had selected, and the details pane with it, went blank
            // (2026-08-09). Nothing else here depends on the assignment happening every time.
            bool rebound = !ReferenceEquals(Pane.ResultsList.ItemsSource, t.Results);
            if (rebound)
            {
                Pane.ResultsList.ItemsSource = t.Results;

                // Switching to a DIFFERENT tab and back genuinely re-binds, and the guard above
                // cannot help there - that assignment really does empty the selection. So put the
                // rows CaptureTab stashed on the tab back on the list.
                //
                // DISPATCHED, never inline. Two reasons, either one enough on its own:
                //   - the ListBox has only just been handed the collection, so no layout pass has
                //     run and its item containers do not exist yet; a selection applied here
                //     selects nothing.
                //   - the rest of ActivateTab still has to run, and ApplySort/ApplyFilter both
                //     re-shape the collection view underneath the list, so even a selection that
                //     did stick would not survive the same call.
                // Background priority sits below Render and Loaded, so layout has happened by the
                // time this runs.
                //
                // Restored only on a real re-bind, never on a plain re-activation of the tab this
                // pane is already showing: there the LIVE selection is still on the list, and
                // re-applying the stored paths would overwrite it with whatever was selected the
                // last time the tab was switched away from.
                //
                // The pane is captured into a local rather than read off `Pane` inside the
                // closure - focus can move again before this runs, and the restore belongs to the
                // pane that just re-bound, not to whichever one happens to be focused then.
                var reboundPane = Pane;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                    new Action(() => RestoreTabSelection(reboundPane, t)));
            }

            ApplyTerminalView(t);     // TerminalTabs.cs     - a shell tab shows a pty, not a listing
            ApplyEditorView(t);       // EditorTabs.cs       - and a document tab shows a document
            ApplyProcessListView(t);       // ProcessTabs.cs      - and a Task Manager tab shows the process grid
            ApplyEventViewerView(t);       // EventViewerTabs.cs  - and an Event Viewer tab shows the log grid
            ApplyPerformanceMonitorView(t);// PerformanceTabs.cs  - and a Performance tab shows the gauges
            ApplyRegistryEditorView(t);    // RegistryEditorTabs.cs - and a Registry Editor tab shows the tree
            ApplyStorageAnalyzerView(t);   // StorageTabs.cs      - and a Storage tab shows the treemap
            ApplyPaneBars(t);              // PaneBars.cs         - each kind wears its own bar

            // The shared pane border/fades follow the incoming tab's real large ScrollViewer.
            // Reset now so the outgoing tab cannot leave stale cues behind, then discover after
            // the new hosts have completed their layout pass.
            var scrollChromePane = Pane;
            scrollChromePane.ResetScrollChrome();
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Loaded,
                new Action(scrollChromePane.RefreshScrollChrome));

            Pane.RootPathBox.Text             = t.RootPath;
            Pane.ScopePathLabel.Text          = t.PipeFiles != null ? t.PipeLabel
                : string.IsNullOrEmpty(t.RootPath) ? Loc("Str_Scope_Empty") : t.RootPath;
            if (updateShared)
            {
                IncludePatternsBox.Text      = t.IncludePatterns;
                ExcludePatternsBox.Text      = t.ExcludePatterns;
                CaseSensitiveCheck.IsChecked = t.CaseSensitive;
                SetFooterStatus(t.StatusMessage);
                ApplyStatusTone(t.StatusKey);
                SearchButton.Content = t.IsSearching ? Loc("Str_Btn_Stop") : Loc("Str_Btn_Search");
                RefreshTitleSearchContext();
            }
            Pane.QueryText.Text    = t.QueryLabel;
            SetExpandAllLabel(t.Results.Count > 0 && t.Results.All(r => r.IsExpanded));
            ApplySort(t);
            Pane.ResultFilterBox.Text     = t.FilterText;
            Pane.ResultFilterBar.Visibility = t.FilterText.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            ApplyFilter(t);
            Pane.ScannedText.Text       = t.ScannedLabel;
            Pane.ScannedText.Visibility = t.IsSearching ? Visibility.Visible : Visibility.Collapsed;
            Pane.StatsText.Text         = t.StatsLabel;
            UpdatePaneStatusBar();      // the incoming tab may have nothing to report
            UpdateLocationColumn();   // ViewOptions.cs - a browsing tab hides the folder column
            Pane.ResultsHeader.Text = t.Results.Count > 0
                ? string.Format(Loc("Str_Lbl_ResultsCount"), t.Results.Count)
                : Loc("Str_Lbl_Results");
            UpdateNavButtons();   // Browse.cs - back/forward/up belong to the incoming tab

            // Only the active tab is watched (BrowseWatcher.cs), so the watch moves with it and
            // the incoming tab gets a silent refresh to catch anything that changed on disk while
            // it sat in the background.
            if (updateShared) StopWatching();
            // A --demo folder is fabricated (DemoFileSystem.cs), so ask the demo table too, or a demo
            // tab switch would skip the refresh and the tree would never follow it.
            // This PC has no directory behind it, so it is named here too: without it a This PC
            // tab restored from the session was never listed and sat empty.
            if (updateShared && t.IsBrowsing && (System.IO.Directory.Exists(t.CurrentFolder)
                                || IsThisPc(t.CurrentFolder)
                                || (DemoMode && Services.DemoFs.Has(t.CurrentFolder))))
                _ = RefreshBrowsingTab(Pane, t, restoreSelection: rebound);

            UpdateTabBar();       // corner rounding follows which tab is active

            // Every path that OPENS a tool tab ends here (each tool's CreateXTab finishes with
            // ActivateTab), so this is where a newly-opened Event Viewer / Processes /
            // Performance / Registry / Storage tab first lights its rail icon.
            UpdateToolRailLights();
            ApplyContentDensity(Pane);
            if (updateShared) UpdateTitleContext();
        }

        /// <summary>
        /// The silent refresh an incoming BROWSING tab gets, with the selection restore that has
        /// to wait for it.
        /// </summary>
        /// <remarks>
        /// NavigateTo clears tab.Results and refills it with brand new SearchResult instances, so
        /// on a browsing tab it wipes any selection already sitting on the list. The dispatched
        /// restore in ActivateTab is therefore racing the listing task: the task's continuation
        /// comes back at Normal priority and the restore is queued at Background, so the listing
        /// usually lands first, but "usually" is not the same as always - a network share or a
        /// drive spinning up loses the race and the selection goes with it. Awaiting the refresh
        /// and restoring again makes the order certain.
        ///
        /// Restoring twice for one activation costs nothing: RestoreTabSelection matches on path
        /// and leaves the tab's stored paths alone, so the second pass re-applies the same rows.
        ///
        /// restoreSelection is false when the pane did NOT re-bind - see ActivateTab for why a
        /// plain re-activation must keep the live selection rather than the stored one. That case
        /// is what keepSelection covers, and it is the ONLY thing that covers it: the stored paths
        /// are written by CaptureTab on a real tab SWITCH, so on a mere focus change between panes
        /// they are stale or empty and there is nothing to restore from. keepSelection has
        /// NavigateTo carry the LIVE selection across its own refill instead (Browse.cs).
        ///
        /// The refresh itself stays. It is not decoration: only the focused pane's active tab is
        /// watched (BrowseWatcher.cs), so the pane being returned to is precisely the one that has
        /// been running unwatched and may be showing a folder that has changed since. ActivateTab
        /// also drops the watcher unconditionally right before this, and NavigateTo's StartWatching
        /// is what arms it again - skip the refresh and that pane would not only be stale, it would
        /// stay stale until the next real navigation.
        /// </remarks>
        private async System.Threading.Tasks.Task RefreshBrowsingTab(FilePane pane, SearchTab t, bool restoreSelection)
        {
            await NavigateTo(t.CurrentFolder, record: false, keepSelection: true,
                             backgroundRefresh: true);   // Browse.cs
            if (restoreSelection) RestoreTabSelection(pane, t);
        }

        /// <summary>
        /// The paths of the rows selected in <paramref name="pane"/> at this instant, or null when
        /// its list is not showing <paramref name="t"/>'s results.
        /// </summary>
        /// <remarks>
        /// Paths rather than the rows themselves for the same reason RestoreTabSelection matches on
        /// them: the caller is about to destroy every SearchResult in the collection, so holding
        /// the objects would hold exactly the instances that are on their way out.
        ///
        /// The guard is the same one RestoreTabSelection uses - reading a selection off a list that
        /// is bound to some other tab's results would carry the wrong rows entirely.
        /// </remarks>
        private static System.Collections.Generic.List<string>? LiveSelectedPaths(FilePane pane, SearchTab t)
        {
            var list = pane.ResultsList;
            if (!ReferenceEquals(list.ItemsSource, t.Results)) return null;
            return [.. list.SelectedItems.OfType<SearchResult>().Select(r => r.FilePath)];
        }

        /// <summary>
        /// Put a tab's remembered selection back on <paramref name="pane"/>'s results list,
        /// matching the rebuilt rows by PATH.
        /// </summary>
        /// <remarks>
        /// Paths rather than the SearchResult objects themselves because by the time this runs
        /// the rows are different instances - the list was re-bound, and a browsing tab re-listed
        /// its folder from disk - so the object that was selected is not in the list to hand back.
        ///
        /// Idempotent and non-destructive: the tab's stored paths stay put, so this can run twice
        /// for one activation (once dispatched from ActivateTab, once after the browsing refresh)
        /// and the second pass simply re-applies the same rows.
        ///
        /// _restoringSelection holds off the two things a live selection change drives, because
        /// the rows go in ONE AT A TIME and SelectedItems.Add raises SelectionChanged on every
        /// one of them: the footer path line (ResultsView.cs), which would otherwise end up
        /// showing a file path over the tab status ActivateTab has just restored, and the details
        /// strip (DetailsPane.cs), which would otherwise repaint - bumping its generation counter
        /// and starting a stat and an image decode - once per row, on part-built selections. The
        /// strip is then repainted in ApplySelectionByPath ONCE, after the flag drops, so it
        /// describes the WHOLE restored selection instead of being left blank or showing only the
        /// first row.
        /// </remarks>
        private void RestoreTabSelection(FilePane pane, SearchTab t)
            => ApplySelectionByPath(pane, t, t.SelectedPaths);

        /// <summary>
        /// Select the rows of <paramref name="t"/> whose paths are in <paramref name="paths"/>, on
        /// <paramref name="pane"/>'s results list, and repaint that pane's details strip once.
        /// </summary>
        /// <remarks>
        /// Split out of RestoreTabSelection so the two callers cannot drift: the tab-activation
        /// restore above, which feeds it the paths CaptureTab stored on the tab, and NavigateTo's
        /// silent-refresh path (Browse.cs), which feeds it the LIVE selection it read one statement
        /// before the refill destroyed it. The stored paths are no use to the second of those - see
        /// RefreshBrowsingTab - but putting rows back by path is identical work either way.
        /// </remarks>
        private void ApplySelectionByPath(FilePane pane, SearchTab t,
                                          System.Collections.Generic.List<string> paths)
        {
            if (paths.Count == 0) return;

            var list = pane.ResultsList;

            // The pane moved on between the dispatch and now - another tab was activated in it,
            // or this tab was dragged into the other pane. Its selection is no longer this tab's
            // business, and forcing it would fight whatever is showing.
            if (!ReferenceEquals(list.ItemsSource, t.Results)) return;

            // OrdinalIgnoreCase because these are Windows paths, and a row can come back from a
            // re-listing cased differently than the string that was stored.
            var wanted = new System.Collections.Generic.HashSet<string>(
                paths, StringComparer.OrdinalIgnoreCase);

            _restoringSelection = true;
            try
            {
                list.SelectedItems.Clear();
                // Every match, not just the first: ResultsList is SelectionMode="Extended", so a
                // multi-row selection has to come back as a multi-row selection.
                foreach (var r in t.Results)
                    if (wanted.Contains(r.FilePath)) list.SelectedItems.Add(r);
            }
            finally { _restoringSelection = false; }

            // Repainted explicitly rather than left to the SelectionChanged that was just
            // suppressed, so the strip ends up describing what is now selected instead of the
            // empty list the re-bind - or the refill - left behind. Animated like any other
            // selection change - by
            // the time this runs the re-bind's own collapse has already played, and snapping the
            // strip open on top of it reads worse than letting it grow.
            UpdateDetailsPaneForSelection(pane);   // DetailsPane.cs - no-ops while the strip is closed
        }

        /// <summary>
        /// True only while a selection is being put back on a results list rather than made by the
        /// user: ApplySelectionByPath adding the rows one at a time, and the clear-and-refill in
        /// NavigateTo that a carried selection is about to survive (Browse.cs). Read by
        /// ResultsList_SelectionChanged (ResultsView.cs) and UpdateDetailsPaneForSelection
        /// (DetailsPane.cs) - see the remark on RestoreTabSelection for why both stand down.
        /// </summary>
        private bool _restoringSelection;

        /// <summary>
        /// Light the rail icon of every tool that has a tab open in a live pane, and unlight the
        /// ones that do not, through the same Tag="on" accent the search, bookmarks and dual-pane
        /// toggles use (RailButton, Controls.xaml).
        /// </summary>
        // Recomputed from the tabs themselves on every activation and every close, rather than
        // switched on in each tool's Open... and off in its Close...: per-open/per-close
        // bookkeeping has to be right at a dozen call sites AND in every path that moves a tab
        // between panes or windows (PaneDrag.cs, TabTearOut.cs, TabHandoff.cs, session restore),
        // and one missed path leaves an icon lit with nothing behind it or dark with a tab still
        // open. Asking the panes what they hold cannot drift, and the walk is a couple of
        // collections of a handful of items.
        //
        // The question is only "does a tab of this kind exist anywhere in the window" - NOT
        // whether it is the active tab, and not whether it is in the focused pane. A Task Manager
        // sitting behind another tab, or in the other pane, is still open; an icon that went dark
        // every time you clicked a different tab would read as the tool having closed.
        //
        // LivePanes() (Panes.cs) is what makes "in the window" mean on screen: while the split is
        // shut RightPane keeps its tabs but shows none of them, so it yields only LeftPane.
        // Reopening the split runs FocusPane -> ActivateTab, which lands back here.
        private void UpdateToolRailLights()
        {
            bool procs = false, events = false, perf = false, registry = false, storage = false;

            foreach (var pane in LivePanes())
                foreach (var t in pane.Tabs)
                {
                    // Each Is* is "this tab's control is not null" (Models/SearchTab.cs) - the
                    // same tell ActivateTab's ApplyXView calls and the tab-strip dot read.
                    procs    |= t.IsProcessList;
                    events   |= t.IsEventViewer;
                    perf     |= t.IsPerformanceMonitor;
                    registry |= t.IsRegistryEditor;
                    storage  |= t.IsStorageAnalyzer;
                }

            // null, not "off": the trigger fires on the literal string "on" and treats everything
            // else as the unlit default, and null is what the other rail toggles clear to.
            SystemToolsRailBtn.Tag = procs || events || perf || registry || storage ? "on" : null;
        }

        private void SwitchToTab(SearchTab t)
        {
            if (t == _active) return;
            // Deliberately instant: blending two result lists reads as flicker.
            CaptureTab(_active);
            ActivateTab(t);
        }

        // ── Pane crossfade (tab CLOSE only) ────────────────────────
        // Closing the active tab yanks its content away, so a short ghost fade
        // softens it. Plain tab switches are instant by design.

        private System.Windows.Media.Imaging.RenderTargetBitmap? SnapshotPane()
        {
            if (Pane.ResultsPane.ActualWidth < 1 || Pane.ResultsPane.ActualHeight < 1) return null;
            try
            {
                var dpi = System.Windows.Media.VisualTreeHelper.GetDpi(this);
                var rtb = new System.Windows.Media.Imaging.RenderTargetBitmap(
                    (int)Math.Ceiling(Pane.ResultsPane.ActualWidth  * dpi.DpiScaleX),
                    (int)Math.Ceiling(Pane.ResultsPane.ActualHeight * dpi.DpiScaleY),
                    dpi.PixelsPerInchX, dpi.PixelsPerInchY,
                    System.Windows.Media.PixelFormats.Pbgra32);
                rtb.Render(Pane.ResultsPane);
                rtb.Freeze();
                return rtb;
            }
            catch { return null; }   // cosmetic only - the close still happens
        }

        private void RunPaneCrossfade(System.Windows.Media.ImageSource? snap)
        {
            if (snap == null) return;
            var ghost = Pane.TabFadeGhost;
            ghost.BeginAnimation(OpacityProperty, null);
            ghost.Source     = snap;
            ghost.Opacity    = 1;
            ghost.Visibility = Visibility.Visible;
            var fade = new System.Windows.Media.Animation.DoubleAnimation(1, 0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                    { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            };
            fade.Completed += (_, _) =>
            {
                if (!ReferenceEquals(ghost.Source, snap)) return;
                ghost.BeginAnimation(OpacityProperty, null);
                ghost.Visibility = Visibility.Collapsed;
                ghost.Source     = null;
            };
            ghost.BeginAnimation(OpacityProperty, fade);
        }

        private void OpenCurrentFolderTab()
        {
            var folder = _active.CurrentFolder;
            if (_active.Term != null)
            {
                OpenFolderTabLeft(_active.LaunchProfile?.BrowsePath(folder) ?? folder);
                return;
            }
            if (string.IsNullOrEmpty(folder)) return;
            CaptureTab(_active);
            ActivateTab(CreateTab());
            _ = NavigateTo(folder);
        }

        internal void NewTab_Click(object sender, RoutedEventArgs e)
        {
            CaptureTab(_active);
            ActivateTab(CreateTab());

            // A tab is a place now, not a blank search form. Opening at Home means the location
            // row is never empty and the results pane never starts as a prompt (AddressBar.cs).
            _ = NavigateTo(NewTabFolder);   // Browse.cs, AddressBar.cs
        }

        internal void Tab_MouseDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            // Left-click switching happens on mouse-UP (Tab_DragUp) so a press can
            // begin a drag without switching first - the KillerPDF tab physics.
            if (sender is not FrameworkElement fe || fe.DataContext is not SearchTab t) return;
            if (e.ChangedButton == System.Windows.Input.MouseButton.Middle) { CloseTab(t); e.Handled = true; }
        }

        internal void CloseTab_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button btn && btn.Tag is SearchTab t) CloseTab(t);
        }

        private void CloseActiveTab_Click(object sender, RoutedEventArgs e) => CloseTab(_active);

        private readonly System.Collections.Generic.HashSet<SearchTab> _closingTabs = [];

        private void CloseTab(SearchTab t)
        {
            var owner = LeftPane.Tabs.Contains(t) ? LeftPane : RightPane.Tabs.Contains(t) ? RightPane : null;
            if (owner == null || _closingTabs.Contains(t)) return;
            // The one close that can destroy something: unsaved typing exists nowhere else, so
            // a document tab gets asked first (EditorTabs.cs). Ahead of the fade, because the
            // dialog has to be able to call the whole thing off.
            if (!ConfirmDiscard(t)) return;
            _closingTabs.Add(t);

            t.Cts?.Cancel();   // stop its search; the engine winds down gracefully

            // Fade the tab CHIP out first (when the bar is visible), then remove.
            var cont = owner.TabStrip.ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;
            if (cont != null && owner.Tabs.Count > 1)
            {
                cont.IsHitTestVisible = false;   // no clicks on a dying tab
                var chipFade = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(110))
                {
                    EasingFunction = new System.Windows.Media.Animation.QuadraticEase
                        { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
                };
                chipFade.Completed += (_, _) => FinishCloseTab(owner, t);
                cont.BeginAnimation(OpacityProperty, chipFade);
                return;
            }
            FinishCloseTab(owner, t);
        }

        private void FinishCloseTab(FilePane owner, SearchTab t)
        {
            // The pane is looked up again at the end of a fade: closing the left pane's last tab
            // folds the window and moves the right pane's tabs, a fading one included, to the left.
            owner = LeftPane.Tabs.Contains(t) ? LeftPane : RightPane.Tabs.Contains(t) ? RightPane : owner;
            var focused = Pane;
            bool background = !ReferenceEquals(owner, focused);
            FocusPaneQuiet(owner);
            try { FinishCloseTab(t, updateShared: !background); }
            finally
            {
                _closingTabs.Remove(t);
                // With one pane left, focus belongs to LeftPane whichever pane had it: the close
                // may have folded the window, or the second pane may have closed mid-fade.
                if (background) FocusPaneQuiet(DualPane ? focused : LeftPane);
                UpdatePaneFocusRing();
            }
        }

        private void FinishCloseTab(SearchTab t, bool updateShared = true)
        {
            if (!_tabs.Contains(t)) return;   // guard against a double-fire

            CloseTerminal(t);     // TerminalTabs.cs    - a shell tab has a pty to end
            CloseEditor(t);       // EditorTabs.cs      - a document tab has a control to unhook
            CloseProcessList(t);       // ProcessTabs.cs     - a Task Manager tab has a refresh timer to stop
            CloseEventViewer(t);       // EventViewerTabs.cs - an Event Viewer tab has a background load to cancel
            ClosePerformanceMonitor(t);// PerformanceTabs.cs - a Performance tab has a refresh timer and counters to stop
            CloseRegistryEditor(t);    // RegistryEditorTabs.cs - a Registry Editor tab has a status-clear timer to stop
            CloseStorageAnalyzer(t);   // StorageTabs.cs     - a Storage tab may have a scan mid-walk to cancel

            // Only closing the ACTIVE tab changes what the pane shows - fade that.
            var snap = t == _active ? SnapshotPane() : null;

            int idx = _tabs.IndexOf(t);
            _tabs.Remove(t);

            // Here, not at the tail: closing a tab that was NOT the active one falls straight
            // through to UpdateTabBar without ever reaching ActivateTab, and two of the branches
            // below return early. This is the first point where the tab is out of the pane's
            // collection, which is what the walk asks about, so it is correct wherever the close
            // goes next. The branches that do re-activate simply run it a second time.
            UpdateToolRailLights();

            if (_tabs.Count == 0)
            {
                // Closing the LAST tab of the second pane closes the pane. A pane with nothing
                // in it is not a thing you can be looking at, and handing back a fresh blank tab
                // instead left the only way out of dual pane being to go and find the toggle.
                // The first pane keeps the always-one-tab rule - there is nothing to fall back
                // to there. CloseSecondPane moves focus to the survivor before it hides this one.
                if (DualPane && ReferenceEquals(Pane, RightPane))
                {
                    if (!updateShared) FocusPaneQuiet(LeftPane);
                    CloseSecondPane();   // DualPane.cs
                    return;
                }

                // The FIRST pane's last tab: the right pane's tabs come home and the window folds
                // to one pane, the same way dragging that last tab out does (PaneDrag.cs). A fresh
                // blank tab here left you looking at a folder you never opened while the tab you
                // were working in sat in the other half (2026-11-11).
                // A right-pane tab still fading out of its own close finishes closing FIRST, so
                // the fold never moves a tab the user already closed. Left to its fade, the close
                // rode on an animation of a chip the fold had just taken off the strip, and in a
                // loaded full test run that tab came back to life in the folded pane. Only while
                // a tab stays behind: the right pane emptying here is not a fold any more.
                //
                // When every right tab is fading, nothing on the right survives: this pane takes
                // its fresh tab FIRST, so closing the right pane's last tab has a tab to focus,
                // and the window ends as one pane holding that tab.
                if (DualPane)
                {
                    var fading = RightPane.Tabs.Where(_closingTabs.Contains).ToList();
                    if (fading.Count > 0)
                    {
                        bool none = fading.Count == RightPane.Tabs.Count;
                        if (none) ActivateTab(CreateTab(), updateShared);
                        foreach (var closing in fading) FinishCloseTab(RightPane, closing);
                        FocusPaneQuiet(LeftPane);
                        if (none)
                        {
                            UpdateTabBar();
                            RunPaneCrossfade(snap);
                            return;
                        }
                    }
                }

                if (DualPane && RightPane.Active is { } keep)
                {
                    CollapseToSinglePane(keep);   // PaneDrag.cs
                    return;
                }

                ActivateTab(CreateTab(), updateShared);
                RunPaneCrossfade(snap);
                return;
            }
            if (t == _active)
            {
                ActivateTab(_tabs[Math.Min(idx, _tabs.Count - 1)], updateShared);
                RunPaneCrossfade(snap);
            }
            UpdateTabBar();
        }

        // ── Keyboard tab navigation (Ctrl+Tab / Ctrl+Shift+Tab / Ctrl+1-9) ──
        private void CycleTab(int dir)
        {
            if (_tabs.Count < 2) return;
            int idx = (_tabs.IndexOf(_active) + dir + _tabs.Count) % _tabs.Count;
            SwitchToTab(_tabs[idx]);
        }

        private void JumpToTab(int oneBased)
        {
            if (_tabs.Count == 0) return;
            int idx = oneBased >= 9 ? _tabs.Count - 1 : oneBased - 1;   // Ctrl+9 = last, browser-style
            if (idx >= 0 && idx < _tabs.Count) SwitchToTab(_tabs[idx]);
        }

        // ═══════════════════════════════════════════════════════════
        //  TAB STRIP PHYSICS (ported from KillerPDF Tabs.cs, adapted to the
        //  ItemsControl strip): arm on press; past the threshold the grabbed tab
        //  glues to the cursor and neighbors glide aside as it crosses their
        //  layout-slot midpoints. A plain click still switches on release.
        // ═══════════════════════════════════════════════════════════
        private SearchTab? _tabDragTab;
        private Point  _tabDragStart;
        private double _tabGrabDX;
        private bool   _tabDragging;

        private FrameworkElement? TabContainer(SearchTab t)
            => Pane.TabStrip.ItemContainerGenerator.ContainerFromItem(t) as FrameworkElement;

        private static bool InsideButton(object src)
        {
            var d = src as DependencyObject;
            while (d != null && d is not Button && d is not Window)
                d = System.Windows.Media.VisualTreeHelper.GetParent(d);
            return d is Button;
        }

        private static double LayoutMidX(FrameworkElement fe)
        {
            var slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(fe);
            return slot.X + slot.Width / 2;
        }

        private static void SetTabOffsetX(FrameworkElement tab, double x)
        {
            if (tab.RenderTransform is not System.Windows.Media.TranslateTransform tt)
            {
                tt = new System.Windows.Media.TranslateTransform();
                tab.RenderTransform = tt;
            }
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
            tt.X = x;
        }

        private static void AnimateTabSlide(FrameworkElement? tab, double fromX)
        {
            if (tab == null) return;
            if (tab.RenderTransform is not System.Windows.Media.TranslateTransform tt)
            {
                tt = new System.Windows.Media.TranslateTransform();
                tab.RenderTransform = tt;
            }
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, null);
            var anim = new System.Windows.Media.Animation.DoubleAnimation(fromX, 0, TimeSpan.FromMilliseconds(140))
            {
                EasingFunction = new System.Windows.Media.Animation.CubicEase
                    { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
            };
            tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, anim);
        }

        internal void Tab_DragDown(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement bd || bd.DataContext is not SearchTab t) return;
            if (InsideButton(e.OriginalSource)) return;   // the close x handles its own click
            _tabDragTab   = t;
            _tabDragStart = e.GetPosition(Pane.TabStrip);
            _tabGrabDX    = e.GetPosition(bd).X;
            _tabDragging  = false;
            bd.CaptureMouse();
            e.Handled = true;
        }

        internal void Tab_DragMove(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (sender is not FrameworkElement bd || !bd.IsMouseCaptured || _tabDragTab is null) return;
            var cont = TabContainer(_tabDragTab);
            if (cont == null) return;

            Point pointer = e.GetPosition(Pane.TabStrip);
            double x = pointer.X;
            if (!_tabDragging
                && Math.Abs(pointer.X - _tabDragStart.X) < SystemParameters.MinimumHorizontalDragDistance
                && Math.Abs(pointer.Y - _tabDragStart.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _tabDragging = true;
            Panel.SetZIndex(cont, 3);   // grabbed tab rides above its neighbors

            // Over the other pane the real tab cannot follow the hand - it is still parked in
            // the strip it came from - so a ghost takes over and the reorder stands down
            // (PaneDrag.cs). Coming back into this pane hands control straight back.
            var over = DropTargetPane(e);
            UpdateDragFeedback(_tabDragTab, e, over);
            // Over the chevron, it lights to say a drop there sends the tab into the list (OverflowDrag.cs).
            Pane.TabOverflowBtn.Tag = over == null && OverOverflowChevron(Pane, e) ? "on" : null;
            if (over != null) return;

            // Cleared the window's own frame entirely? Tell whichever OTHER KillerShell window
            // is under the pointer to light up its own drop caret, live (TabHandoff.cs) - the
            // cross-window twin of the ghost/caret feedback UpdateDragFeedback just gave for the
            // in-process other-pane case above.
            UpdateCrossWindowHover(e);   // TabHandoff.cs

            int cur = _tabs.IndexOf(_tabDragTab);
            double slide   = cont.ActualWidth + 1;               // +1 = tab margin gap
            double rawLeft = x - _tabGrabDX;
            double leftEdge  = rawLeft;
            double rightEdge = rawLeft + cont.ActualWidth;
            double maxLeft = Math.Max(0, Pane.TabStrip.ActualWidth - slide);
            double renderLeft = Math.Min(Math.Max(0, rawLeft), maxLeft);

            // Swap when the ADVANCING edge crosses a neighbor's layout-slot midpoint
            // (edge-vs-midpoint gives natural hysteresis, no bounce).
            bool swapped = false;
            if (cur + 1 < _tabs.Count && TabContainer(_tabs[cur + 1]) is { } right && rightEdge > LayoutMidX(right))
            {
                _tabs.Move(cur + 1, cur);
                AnimateTabSlide(TabContainer(_tabs[cur]), slide);    // it jumped left; glide it in from the right
                swapped = true;
            }
            else if (cur - 1 >= 0 && TabContainer(_tabs[cur - 1]) is { } left && leftEdge < LayoutMidX(left))
            {
                _tabs.Move(cur - 1, cur);
                AnimateTabSlide(TabContainer(_tabs[cur]), -slide);   // it jumped right; glide it in from the left
                swapped = true;
            }

            if (swapped) Pane.TabStrip.UpdateLayout();
            var dragged = TabContainer(_tabDragTab);
            if (dragged == null) return;
            var slot = System.Windows.Controls.Primitives.LayoutInformation.GetLayoutSlot(dragged);
            SetTabOffsetX(dragged, renderLeft - slot.X);
        }

        internal void Tab_DragUp(object sender, System.Windows.Input.MouseButtonEventArgs e)
        {
            if (sender is not FrameworkElement bd || !bd.IsMouseCaptured) return;
            e.Handled = true;
            bool wasDragging = _tabDragging;
            var  t = _tabDragTab;
            // Cleared before the release: releasing raises LostMouseCapture, and with the drag
            // already over, Tab_LostCapture leaves this ending to the code below.
            _tabDragTab  = null;
            _tabDragging = false;
            bd.ReleaseMouseCapture();
            HideDragFeedback();       // PaneDrag.cs - the ghost goes whatever the drop turns out to be
            ClearCrossWindowHover();  // TabHandoff.cs - and so does any OTHER window's caret
            Pane.TabOverflowBtn.Tag = null;

            if (!wasDragging)
            {
                if (t != null) SwitchToTab(t);
                return;
            }

            // Dropped on the chevron: the tab goes into the overflow list (OverflowDrag.cs).
            if (t != null && OverOverflowChevron(Pane, e))
            {
                DropStripTabOnOverflow(Pane, t);
                SettleDraggedTab(t);
                return;
            }

            // Dropped over the OTHER pane? Then this was a move, not a reorder (PaneDrag.cs).
            // Checked on release rather than mid-drag on purpose: moving a tab between panes
            // rebuilds its container, which would pull the mouse capture out from under the
            // drag that is still running.
            if (t != null && DropTargetPane(e) is { } target)
            {
                MoveTabToPane(t, target, e);
                return;
            }

            // Let go outside the window entirely? Browser-style, same as a browser tab: land on
            // another KillerShell window and the tab MERGES into it (TabHandoff.cs); land on
            // nothing recognized and it tears out into a new window instead (TabTearOut.cs).
            // Checked after the other-pane case for the same reason as above - and because a
            // drop truly outside the window can never also land on the other pane.
            if (t != null && OutsideWindow(e))
            {
                var screenPt = PointToScreen(e.GetPosition(this));
                var otherHwnd = FindOtherKillerShellWindowAt(screenPt);   // TabHandoff.cs
                if (otherHwnd != IntPtr.Zero) MergeTabIntoWindow(t, otherHwnd);   // TabHandoff.cs
                else TearOutTab(t);                                              // TabTearOut.cs
                return;
            }

            UpdateTabBar();   // a reorder may have moved the active tab on/off the corner
            SettleDraggedTab(t);
        }

        /// <summary>
        /// The capture went away mid-drag without a release here: Alt+Tab, a UAC prompt or
        /// another window took it, so Tab_DragUp will never run. The drag ends where it is:
        /// any reorder already made stands, and the grabbed tab settles into its slot instead
        /// of staying drawn wherever the pointer left it.
        /// </summary>
        internal void Tab_LostCapture(object sender, System.Windows.Input.MouseEventArgs e)
        {
            if (_tabDragTab is not { } t) return;   // a normal release already ended the drag
            bool wasDragging = _tabDragging;
            _tabDragTab  = null;
            _tabDragging = false;
            HideDragFeedback();
            ClearCrossWindowHover();
            Pane.TabOverflowBtn.Tag = null;
            if (!wasDragging) return;
            UpdateTabBar();
            SettleDraggedTab(t);
        }

        // The grabbed tab glides from its dragged offset into its slot, then every tab's drag
        // transform and z-order are cleared.
        private void SettleDraggedTab(SearchTab? t)
        {
            var cont = t != null ? TabContainer(t) : null;
            if (cont?.RenderTransform is System.Windows.Media.TranslateTransform tt && Math.Abs(tt.X) > 0.5)
            {
                var settle = new System.Windows.Media.Animation.DoubleAnimation(0, TimeSpan.FromMilliseconds(120))
                {
                    EasingFunction = new System.Windows.Media.Animation.CubicEase
                        { EasingMode = System.Windows.Media.Animation.EasingMode.EaseOut },
                };
                settle.Completed += (_, _) => CleanupTabTransforms();
                tt.BeginAnimation(System.Windows.Media.TranslateTransform.XProperty, settle);
            }
            else CleanupTabTransforms();
        }

        private void CleanupTabTransforms()
        {
            foreach (var tab in _tabs)
                if (TabContainer(tab) is { } c)
                {
                    c.RenderTransform = null;
                    Panel.SetZIndex(c, 0);
                }
        }
    }
}
