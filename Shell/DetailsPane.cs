using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using KillerShell.Models;

// Details and preview dock below or to the right of each file listing. Visibility, position,
// dimensions and selection belong to that FilePane, independently of the other pane.
//
// Updates once per selection change (FilePane.xaml.cs forwards ResultsList_SelectionChanged
// here), never on a timer - the folder listing's own file-watcher already keeps the rows
// themselves current, so re-reading "whichever file is now selected" is all this needs to do.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // The least the preview is read at, on its longer side and at 100%. It is a downscaled decode, not
        // a full-resolution load, so scrolling through a folder of large photos never hitches.
        private const int DetailsPreviewPx = 220;

        // The preview column's WIDTH is no longer independently draggable (the old
        // side-splitter proved unhelpful in practice) - it now tracks the strip's own HEIGHT,
        // which is what the horizontal grip below the results list actually resizes. A taller
        // strip reads as wanting a bigger preview, so width = height * ratio; 1.4 is a plain
        // landscape-ish multiplier (wider than tall, like most photos). Its CEILING is no longer
        // a fixed pixel cap - a wide/landscape image should expand until it hits the info on
        // the left - see ApplyDetailsPreviewWidth, which computes the real
        // leftover space instead.
        private const double DetailsPreviewWidthRatio = 1.4;
        private const double DetailsPreviewMinWidth   = 100;

        // What ApplyDetailsPreviewWidth reserves for the fields column so the preview can never
        // crowd it: the label column's own fixed 86px (FilePane.xaml) plus enough for a value to
        // read as more than a sliver. Short values (size/dates) never need it; it exists for a
        // wrapped attributes line or a partially-trimmed path.
        private const double DetailsFieldsMinWidth = 210;
        // DetailsPaneContent's own middle column (FilePane.xaml) - the static 1px divider plus
        // its margin either side.
        private const double DetailsPaneDividerWidth = 16;


        // Bounds for the strip's HEIGHT (the thing the new grip actually drags). No fixed max
        // constant - the ceiling is 50% of the results pane's own height (DetailsPaneCeiling),
        // computed live because that pane's height itself varies with the window. The FLOOR is
        // no longer a guessed constant either - the strip should never shrink below what its
        // details actually need, with the grab handle only allowing growth from there
        // - see DetailsPaneContentFloor, which measures the field rows that are actually showing.
        // The pre-layout starting point (before anything real has been measured) is now
        // FilePane.DetailsPaneHeight's own field default (160) rather than a constant here, since
        // the height itself moved onto the pane.
        // Before the results pane has ever laid out (first paint), there is nothing real to take
        // 50% of - same problem BookmarksCeiling has with TreePanel.ActualHeight, same fallback
        // shape: a generous fixed number rather than clamping everything to zero.
        private const double DetailsPaneHeightFallbackCeiling = 400;

        private static readonly HashSet<string> DetailsImageExtensions = new(StringComparer.OrdinalIgnoreCase)
        {
            ".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp", ".ico", ".tif", ".tiff",
        };

        // Open/closed, user-sized-or-not, and the dragged height itself all live on FilePane now
        // (DetailsPaneOpen/DetailsPaneUserSized/DetailsPaneHeight) - each pane opens, closes and
        // remembers its own. Settings persist per pane under a PaneKey-
        // suffixed key, same convention as the view-state settings in ResultsView.cs.
        private void InitDetailsPane() => AllPanes.ForEach(InitDetailsPane);

        private void InitDetailsPane(FilePane p)
        {
            string key = PaneKey(p);
            p.DetailsPaneOpen = Services.ThemeManager.GetSetting("DetailsPaneOpen" + key) == "1";
            p.DetailsPaneOnRight = Services.ThemeManager.GetSetting("DetailsPanePosition" + key) == "right";
            p.DetailsPaneUserSized = Services.ThemeManager.GetSetting("DetailsPaneUserSized" + key) == "1";
            if (double.TryParse(Services.ThemeManager.GetSetting("DetailsPaneWidth" + key),
                System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double width)
                && !double.IsNaN(width) && !double.IsInfinity(width)) p.DetailsPaneWidth = width;

            string? rawHeight = Services.ThemeManager.GetSetting("DetailsPaneHeight" + key);
            if (!string.IsNullOrEmpty(rawHeight) &&
                double.TryParse(rawHeight, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double parsed)
                && !double.IsNaN(parsed) && !double.IsInfinity(parsed) && parsed >= 0)
            {
                p.DetailsPaneHeight = parsed;   // re-clamped against the live pane in ApplyDetailsPane
            }

            p.DetailsPaneBtn.ContextMenu = new System.Windows.Controls.ContextMenu();
            p.DetailsPaneBtn.ContextMenu.Opened += (_, _) => PopulateDetailsPaneMenu(p);
            p.DetailsPane.IsVisibleChanged += (_, _) => RefreshActiveTabSurface(p);
            p.ResultsPane.SizeChanged += (_, _) => CorrectDetailsPaneHeight(p);
            p.DetailsFieldsGrid.SizeChanged += (_, _) => CorrectDetailsPaneHeight(p);
            p.DetailsScroll.ScrollChanged += (_, e) => { if (e.ViewportHeightChange != 0) CorrectDetailsPaneHeight(p); };
            // A monitor with a higher scale needs a larger picture, and so does a strip that was dragged larger.
            p.DetailsPreviewImage.DpiChanged += (_, _) => RefreshDetailsPicture(p);
            p.DetailsPreviewHost.SizeChanged += (_, _) => RefreshDetailsPicture(p);
            ApplyDetailsPane(p, animate: false);   // no slide-open flash at launch
        }

        /// <summary>Reads the preview again when it is drawn at another size by now. A document is drawn by WPF.</summary>
        private static void RefreshDetailsPicture(FilePane pane)
        {
            if (!pane.DetailsDocument.IsShowing) pane.DetailsPicture?.Refresh();
        }

        /// <summary>The pixels the preview covers on a monitor of this scale, with the app's own zoom.</summary>
        private static int DetailsPicturePixels(FilePane pane, double scale)
            => Services.ScaledPicture.PixelsFor(pane.DetailsPreviewHost.RenderSize, DetailsPreviewPx, scale * TileArt.GetZoom(pane.DetailsPreviewHost));

        internal void DetailsPaneToggle_Click(FilePane pane)
        {
            SetDetailsPanePosition(pane, !pane.DetailsPaneOpen ? 1 : pane.DetailsPaneOnRight ? 0 : 2);
        }

        // 0 = off, 1 = bottom, 2 = right. Explicit choices are idempotent.
        private void SetDetailsPanePosition(FilePane pane, int position)
        {
            pane.DetailsPaneOpen = position != 0;
            pane.DetailsPaneOnRight = position == 2;
            string key = PaneKey(pane);
            Services.ThemeManager.SetSetting("DetailsPaneOpen" + key, pane.DetailsPaneOpen ? "1" : "0");
            Services.ThemeManager.SetSetting("DetailsPanePosition" + key, pane.DetailsPaneOnRight ? "right" : "bottom");
            ApplyDetailsPane(pane, animate: false);
        }

        private static double ClampDetailsPaneWidth(FilePane pane, double width)
        {
            double ceiling = pane.ResultsPane.ActualWidth > 0 ? pane.ResultsPane.ActualWidth * 0.5 : 400;
            double floor = Math.Min(210, ceiling);
            return Math.Max(floor, Math.Min(ceiling, width));
        }

        private static void ConfigureDetailsPaneDock(FilePane pane)
        {
            bool right = pane.DetailsPaneOnRight;
            var panel = pane.DetailsPane;
            panel.BeginAnimation(FrameworkElement.HeightProperty, null);
            panel.BeginAnimation(FrameworkElement.WidthProperty, null);
            System.Windows.Controls.DockPanel.SetDock(panel, right ? System.Windows.Controls.Dock.Right : System.Windows.Controls.Dock.Bottom);
            if (panel.Parent is System.Windows.Controls.DockPanel dock)
            {
                // Reserve the side preview before measuring the header and rows together.
                dock.Children.Remove(panel);
                int position = right ? dock.Children.IndexOf(pane.DetailsHeader)
                    : dock.Children.IndexOf(pane.PaneStatusBar) + 1;
                dock.Children.Insert(position, panel);
            }
            panel.Width = right ? ClampDetailsPaneWidth(pane, pane.DetailsPaneWidth) : double.NaN;
            panel.Height = right ? double.NaN : pane.DetailsPaneHeight;
            if (right) panel.BorderThickness = new Thickness(1, 0, 0, 0);
            else panel.SetResourceReference(System.Windows.Controls.Border.BorderThicknessProperty, "DetailsPaneBorderThickness");
            pane.DetailsScroll.VerticalScrollBarVisibility = right
                ? System.Windows.Controls.ScrollBarVisibility.Auto : System.Windows.Controls.ScrollBarVisibility.Disabled;
            var content = pane.DetailsPaneContent;
            content.MinHeight = 0;
            pane.DetailsPreviewHost.MaxHeight = right ? 320 : double.PositiveInfinity;
            pane.DetailsPreviewHost.Height = double.NaN;
            pane.DetailsPreviewHost.VerticalAlignment = right ? VerticalAlignment.Top : VerticalAlignment.Stretch;
            content.RowDefinitions[0].Height = right ? GridLength.Auto : new GridLength(1, GridUnitType.Star);
            content.RowDefinitions[1].Height = new GridLength(right ? 16 : 0);
            content.RowDefinitions[2].Height = right ? GridLength.Auto : new GridLength(0);
            content.ColumnDefinitions[1].Width = new GridLength(right ? 0 : 16);
            pane.DetailsPreviewCol.Width = new GridLength(right ? 0 : 150);
            System.Windows.Controls.Grid.SetColumn(pane.DetailsPreviewHost, right ? 0 : 2);
            System.Windows.Controls.Grid.SetRow(pane.DetailsPreviewHost, right ? 2 : 0);
            System.Windows.Controls.Grid.SetColumn(pane.DetailsDivider, right ? 0 : 1);
            System.Windows.Controls.Grid.SetRow(pane.DetailsDivider, right ? 1 : 0);
            pane.DetailsDivider.Height = right ? 1 : double.NaN;
            pane.DetailsDivider.HorizontalAlignment = right ? HorizontalAlignment.Stretch : HorizontalAlignment.Center;
            if (right) pane.DetailsDivider.Width = double.NaN;
            else pane.DetailsDivider.SetResourceReference(FrameworkElement.WidthProperty, "DetailsDividerWidth");
            pane.DetailsDivider.Margin = right ? new Thickness(0, 8, 0, 8) : new Thickness(0, 2, 0, 2);
            pane.DetailsFieldsGrid.VerticalAlignment = right ? VerticalAlignment.Top : VerticalAlignment.Center;
            var grip = pane.DetailsPaneGrip;
            grip.Tag = right ? "right" : null;
            grip.Height = right ? double.NaN : 5;
            grip.Width = right ? 5 : double.NaN;
            grip.VerticalAlignment = right ? VerticalAlignment.Stretch : VerticalAlignment.Top;
            grip.HorizontalAlignment = right ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
            grip.Cursor = right ? System.Windows.Input.Cursors.SizeWE : System.Windows.Input.Cursors.SizeNS;
        }

        /// <summary>
        /// The horizontal grip at the top of the strip (FilePane.xaml DetailsPaneGrip) is being
        /// dragged. Same Thumb approach as TreeResizeGrip (Shell/MainWindow.xaml) rather than a GridSplitter
        /// - the strip's Height is also the property the open/close animation drives, and a
        /// splitter would be fighting that. Dragging UP grows the strip, so the delta is
        /// subtracted: a Thumb reports downward movement as positive.
        /// </summary>
        internal static void DetailsPaneGrip_DragDelta(FilePane pane, System.Windows.Controls.Primitives.DragDeltaEventArgs e)
        {
            if (!pane.DetailsPaneOpen) return;

            if (pane.DetailsPaneOnRight)
            {
                pane.DetailsPaneWidth = ClampDetailsPaneWidth(pane, pane.DetailsPane.ActualWidth - e.HorizontalChange);
                pane.DetailsPane.BeginAnimation(FrameworkElement.WidthProperty, null);
                pane.DetailsPane.Width = pane.DetailsPaneWidth;
                return;
            }

            pane.DetailsPaneUserSized = true;

            pane.DetailsPaneHeight = ClampDetailsPaneHeight(pane, pane.DetailsPane.ActualHeight - e.VerticalChange);

            pane.DetailsPane.BeginAnimation(FrameworkElement.HeightProperty, null);
            pane.DetailsPane.Height = pane.DetailsPaneHeight;
            ApplyDetailsPreviewWidth(pane, pane.DetailsPaneHeight);   // recompute live, every tick of the drag
        }

        internal void DetailsPaneGrip_DragCompleted(FilePane pane, System.Windows.Controls.Primitives.DragCompletedEventArgs _)
        {
            string key = PaneKey(pane);
            if (pane.DetailsPaneOnRight)
            {
                Services.ThemeManager.SetSetting("DetailsPaneWidth" + key,
                    pane.DetailsPaneWidth.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
                return;
            }
            Services.ThemeManager.SetSetting("DetailsPaneHeight" + key,
                pane.DetailsPaneHeight.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture));
            Services.ThemeManager.SetSetting("DetailsPaneUserSized" + key, "1");
            // No ForEachPane here any more - only the pane whose grip actually moved changes.
        }

        /// <summary>
        /// How tall the strip is allowed to get for this pane: never more than half of the whole
        /// results pane, so the file listing
        /// above always keeps at least the other half.
        /// </summary>
        private static double DetailsPaneCeiling(FilePane pane)
            => pane.ResultsPane.ActualHeight > 0 ? pane.ResultsPane.ActualHeight * 0.5 : DetailsPaneHeightFallbackCeiling;

        /// <summary>
        /// Measures just the FIELD content (or the empty-state text) exactly as it stands right
        /// now - whichever of Empty/Single/Multi just painted it - and returns the exact height
        /// its rows need. This is the real floor the drag grip can never go below - the strip
        /// must not shrink smaller than its visible details, the grab handle only allows
        /// growth - recomputed on every call rather than cached,
        /// since a different file's populated fields (a wrapped attributes line, a longer path)
        /// need a different floor.
        ///
        /// Deliberately measures ONLY DetailsFieldsGrid/DetailsEmptyText, never the preview
        /// column (DetailsPreviewImage/DetailsPreviewIcon) or the DetailsPaneContent grid as a
        /// whole - the preview is decorative and adapts to whatever height it is given
        /// (Stretch="Uniform"), it never NEEDS a height. Measuring it too was the runaway-growth
        /// bug: with the preview column's width fixed but height passed as
        /// double.PositiveInfinity, a Uniform-stretch Image scales to fill that width and lets
        /// its height run free - desiredHeight = availWidth / aspectRatio - so a portrait or tall
        /// image measured multiple thousand pixels tall, and that reading became the "floor",
        /// which ClampDetailsPaneHeight then had no way to shrink back down from.
        ///
        /// +20 accounts for DetailsPaneContent's own top+bottom Margin (14,10,14,10 in
        /// FilePane.xaml), which is included automatically when DetailsPaneContent itself is
        /// measured but not when a child of it is measured directly. +1 rounds long, never
        /// short, same as every other Measure()-based estimate here.
        /// </summary>
        private static double DetailsPaneContentFloor(FilePane pane)
        {
            FrameworkElement content = pane.DetailsFieldsGrid.Visibility == Visibility.Visible
                ? (FrameworkElement)pane.DetailsFieldsGrid
                : pane.DetailsEmptyText;

            double width = content.ActualWidth > 0
                ? content.ActualWidth
                : (pane.DetailsPane.ActualWidth > 0 ? pane.DetailsPane.ActualWidth : double.PositiveInfinity);

            content.Measure(new Size(width, double.PositiveInfinity));
            return Math.Ceiling(content.DesiredSize.Height) + 20 + 1;
        }

        /// <summary>
        /// Clamps a strip height to the results-pane-derived ceiling and the MEASURED content
        /// floor - the floor bends to the ceiling, letting the floor come down to
        /// meet the ceiling on a very short window rather than forcing a height that cannot fit.
        /// </summary>
        private static double ClampDetailsPaneHeight(FilePane pane, double h)
        {
            double contentFloor = DetailsPaneContentFloor(pane);
            double ceiling = Math.Max(contentFloor, DetailsPaneCeiling(pane));
            double floor = Math.Min(contentFloor, ceiling);
            return Math.Max(floor, Math.Min(ceiling, h));
        }

        /// <summary>
        /// Sets the preview column's width from the strip's current height - the width-follows-
        /// height relationship the drag replaces the old side-splitter with. The ceiling is no
        /// longer a fixed pixel cap - a wide/landscape image should expand until it hits the
        /// info on the left - it is whatever is actually left of the strip's
        /// width once the fields column has its reserved minimum, so a wide pane genuinely lets
        /// a landscape image grow. Stretch="Uniform" on the Image elements (FilePane.xaml) keeps
        /// aspect ratio regardless, so a portrait image still ends up narrower even with room to
        /// spare - that is expected, not a bug.
        /// </summary>
        private static void ApplyDetailsPreviewWidth(FilePane pane, double stripHeight)
        {
            if (pane.DetailsPaneOnRight) return;
            double preferred = Math.Max(DetailsPreviewMinWidth, stripHeight * DetailsPreviewWidthRatio);

            double totalContentWidth = pane.DetailsPaneContent.ActualWidth;
            // A document is there to be read, so it gets half of a wide strip however low that is.
            if (pane.DetailsDocument.IsShowing) preferred = Math.Max(preferred, totalContentWidth / 2);
            double max = totalContentWidth > 0
                ? Math.Max(DetailsPreviewMinWidth, totalContentWidth - DetailsFieldsMinWidth - DetailsPaneDividerWidth)
                : preferred;   // before the first layout pass there is nothing real to measure against

            pane.DetailsPreviewCol.Width = new GridLength(Math.Min(max, preferred));
        }

        /// <summary>Whether the strip currently has nothing meaningful to show - no selection, or
        /// a folder (ShowDetailsEmpty covers both, see UpdateDetailsPaneForSelection). Read
        /// straight off which content block is visible, so this can never disagree with what was
        /// just painted.</summary>
        private static bool IsDetailsPaneEmpty(FilePane pane) => pane.DetailsEmptyText.Visibility == Visibility.Visible;

        /// <summary>
        /// Retains the reserved height, growing when content needs more space.
        /// </summary>
        private static double NormalDetailsPaneHeight(FilePane pane)
            => ClampDetailsPaneHeight(pane, Math.Max(pane.DetailsPaneHeight, DetailsPaneContentFloor(pane)));

        /// <summary>
        /// Keeps the enabled strip's space reserved across selection changes.
        /// </summary>
        private static void SyncDetailsPaneCollapse(FilePane pane, bool animate)
        {
            if (!pane.DetailsPaneOpen || pane.DetailsPane.Visibility != Visibility.Visible) return;
            if (pane.DetailsPaneOnRight)
            {
                pane.DetailsPane.Width = ClampDetailsPaneWidth(pane, pane.DetailsPaneWidth);
                return;
            }

            bool empty = IsDetailsPaneEmpty(pane);
            double target = NormalDetailsPaneHeight(pane);
            pane.DetailsPaneHeight = target;

            if (empty == pane.DetailsPaneCollapsed && Math.Abs(pane.DetailsPane.ActualHeight - target) < 0.5) return;

            pane.DetailsPaneCollapsed = empty;
            ApplyDetailsPreviewWidth(pane, target);
            AnimateDetailsPane(pane, target, animate, collapseWhenDone: false);
        }

        /// <summary>Shows/hides one pane's strip and (re)paints it for that pane's own selection.</summary>
        /// <remarks>
        /// The strip only ever belongs to a FILE LISTING - it describes the pane's file selection,
        /// which a terminal, a document, Task Manager, Event Viewer, Performance and Registry
        /// Editor do not have. This is the one place that owns DetailsPane.Visibility, so the guard
        /// belongs HERE rather than in a caller.
        ///
        /// It was in a caller: ApplyPaneToolbarMode(true) collapses the whole ListingOnlyTools set
        /// on a shell tab. That works right up until anything calls ApplyDetailsPane afterwards -
        /// InitDetailsPane at startup, or Tiling.cs's push into a new pane - because
        /// this method looked only at DetailsPaneOpen and cheerfully put the strip back. With the
        /// setting remembered as open from a previous session, a shell tab came up carrying a
        /// "No item selected" strip along its bottom edge, and it survived three attempts at
        /// fixing it in the callers.
        ///
        /// ResultsList.Visibility is the test rather than the tab kind: every non-listing kind
        /// collapses it on activation and all of them run before this, so it cannot drift from
        /// them the way an enumerated list of kinds would.
        /// </remarks>
        private void ApplyDetailsPane(FilePane pane, bool animate)
        {
            bool listing = pane.ResultsList.Visibility == Visibility.Visible;

            pane.DetailsPaneBtn.Tag = pane.DetailsPaneOpen ? "on" : null;
            ConfigureDetailsPaneDock(pane);
            UpdateDetailsPaneButton(pane);

            if (pane.DetailsPaneOpen && listing)
            {
                pane.DetailsPane.Visibility = Visibility.Visible;
                // Paints the fields/preview for the current selection, then (below) grows or
                // collapses the strip to match - same call UpdateDetailsPaneForSelection makes on
                // every live selection change, so open and select behave identically.
                UpdateDetailsPaneForSelection(pane, animate);
            }
            else
            {
                DropSelectedFolder(pane);   // FolderSizing.cs
                AnimateDetailsPane(pane, 0, animate, collapseWhenDone: true);
            }
            RefreshActiveTabSurface(pane);
        }

        private static void AnimateDetailsPane(FilePane pane, double target, bool animate, bool collapseWhenDone)
        {
            var el = pane.DetailsPane;
            var dimension = pane.DetailsPaneOnRight ? FrameworkElement.WidthProperty : FrameworkElement.HeightProperty;

            void Settle()
            {
                el.BeginAnimation(dimension, null);
                el.SetValue(dimension, target);
                if (collapseWhenDone) el.Visibility = Visibility.Collapsed;
            }

            if (!animate || !Services.Motion.Slides) { Settle(); return; }

            var anim = new DoubleAnimation
            {
                From = pane.DetailsPaneOnRight ? el.ActualWidth : el.ActualHeight,
                To = target,
                Duration = Controls.Anim.Length(Controls.Anim.FoldMs),
                EasingFunction = Controls.Anim.FoldEase,
            };
            anim.Completed += (_, _) => Settle();
            el.BeginAnimation(dimension, anim);
        }

        /// <summary>
        /// Re-measures the strip against its CURRENT content and snaps to that instead of
        /// whatever the open animation guessed - the same estimate-then-correct lesson as the
        /// bookmarks drawer (Bookmarks.cs): a fixed target drifts from a variable-length path or
        /// attributes string, or a preview image with a different aspect ratio than the last one.
        /// Called from DetailsPaneContent's own SizeChanged, and again once the async Created/
        /// Attributes stat and the async image decode land.
        /// </summary>
        internal static void CorrectDetailsPaneHeight(FilePane pane)
        {
            if (!pane.DetailsPaneOpen || pane.DetailsPane.Visibility != Visibility.Visible) return;
            FitDetailsFilename(pane);
            if (pane.DetailsPaneOnRight)
            {
                double width = ClampDetailsPaneWidth(pane, pane.DetailsPaneWidth);
                if (Math.Abs(pane.DetailsPane.Width - width) > 0.5) pane.DetailsPane.Width = width;
                // A picture keeps to a square, and a document takes whatever the fields leave.
                bool document = pane.DetailsDocument.IsShowing;
                double previewHeight = document
                    ? Math.Max(240, Math.Floor(pane.DetailsScroll.ViewportHeight - pane.DetailsFieldsGrid.ActualHeight
                        - pane.DetailsPaneContent.RowDefinitions[1].Height.Value - pane.DetailsPaneContent.Margin.Top - pane.DetailsPaneContent.Margin.Bottom))
                    : Math.Max(120, Math.Min(320, width - 28));
                if (Math.Abs(pane.DetailsPreviewHost.MaxHeight - previewHeight) > 0.5)
                    pane.DetailsPreviewHost.MaxHeight = previewHeight;
                pane.DetailsPreviewHost.Height = document ? previewHeight : double.NaN;
                return;
            }
            ApplyDetailsPreviewWidth(pane, pane.DetailsPane.ActualHeight);

            // Empty content keeps the space reserved by the selection update.
            if (IsDetailsPaneEmpty(pane)) return;

            // Once the user has dragged the grip, the strip keeps whatever height they chose -
            // but NEVER below what the content actually needs. The old unconditional early
            // return assumed the field rows were fixed height; a long filename WRAPS to a second
            // line, and a user-sized strip then clipped it top and bottom - the filename must
            // never get cut off in the details pane. The chosen height still wins
            // whenever it fits; the measured floor only ever lifts it.
            if (pane.DetailsPaneUserSized)
            {
                double floor = ClampDetailsPaneHeight(pane, DetailsPaneContentFloor(pane));
                if (pane.DetailsPane.ActualHeight >= floor - 0.5) return;
                pane.DetailsPane.BeginAnimation(FrameworkElement.HeightProperty, null);
                pane.DetailsPane.Height = floor;
                pane.DetailsPaneHeight = floor;
                ApplyDetailsPreviewWidth(pane, floor);
                return;
            }

            double needed = NormalDetailsPaneHeight(pane);
            pane.DetailsPaneHeight = needed;
            if (Math.Abs(pane.DetailsPane.ActualHeight - needed) < 0.5) return;

            pane.DetailsPane.BeginAnimation(FrameworkElement.HeightProperty, null);
            pane.DetailsPane.Height = needed;
            ApplyDetailsPreviewWidth(pane, needed);
        }

        /// <summary>
        /// Repaints one pane's strip for whatever is now selected in it, then grows or collapses
        /// it to match (SyncDetailsPaneCollapse). No-ops when the strip is closed - no reason to
        /// stat a file or decode a thumbnail nobody can see. A folder shows what it holds
        /// (FolderSizing.cs); a drive, and a folder in an archive or on a phone, has nothing to add up
        /// and is treated like no selection.
        /// </summary>
        internal void UpdateDetailsPaneForSelection(FilePane pane, bool animate = true)
        {
            // Stands down while a selection is being put back rather than made (Tabs.cs
            // ApplySelectionByPath). The rows go in one at a time, so this would repaint the strip
            // - bumping DetailsGen and starting a stat and an image decode - once per row, every
            // time on a part-built selection. That method calls this itself once the whole
            // selection is in, so the strip still ends up describing all of it.
            //
            // The same flag also covers the clear-and-refill of a browsing tab's silent refresh
            // (Browse.cs), where the selection is carried across and lands again a moment later.
            // Without it the empty middle of that refill would reach here and collapse the strip
            // to its empty state, so a selection that never actually went away would blink.
            if (_restoringSelection) return;

            if (!pane.DetailsPaneOpen) { DropSelectedFolder(pane); return; }
            // ...and no-ops on a non-listing tab too, for the same reason ApplyDetailsPane does:
            // this is reachable straight from a selection change, and without the guard it would
            // grow a collapsed strip back open over a terminal.
            if (pane.ResultsList.Visibility != Visibility.Visible) return;

            var list = pane.ResultsList;
            int count = list?.SelectedItems.Count ?? 0;
            int gen = ++pane.DetailsGen;   // invalidates any async stat/decode already in flight
            pane.DetailsPicture = null;
            pane.DetailsThumbnail?.Cancel();
            pane.DetailsThumbnail = null;
            pane.DetailsReading?.Cancel();
            pane.DetailsReading = null;
            pane.DetailsDocument.Clear();
            pane.DetailsPreviewHost.Height = double.NaN;

            pane.DetailsMetadataRows.Children.Clear();
            pane.DetailsPreviewImage.Source = null;
            pane.DetailsPreviewImage.Visibility = Visibility.Collapsed;
            pane.DetailsPreviewIcon.Source = null;
            pane.DetailsPreviewIcon.Visibility = Visibility.Collapsed;

            var folder = count == 1 && list!.SelectedItem is SearchResult { IsDirectory: true } picked && HasFolderSize(pane, picked) ? picked : null;
            if (folder == null) DropSelectedFolder(pane);
            pane.DetailsItemsRow.Visibility = folder == null ? Visibility.Collapsed : Visibility.Visible;

            if (count == 1 && list!.SelectedItem is SearchResult one && (!one.IsDirectory || folder != null))
                ShowDetailsSingle(pane, one, gen);
            else if (count > 1)
                ShowDetailsMulti(pane, [.. list!.SelectedItems.Cast<SearchResult>()]);
            else
                ShowDetailsEmpty(pane);   // nothing selected, or a drive or the like

            SyncDetailsPaneCollapse(pane, animate);
        }

        private static void FitDetailsFilename(FilePane pane)
        {
            var name = pane.DetailsNameText;
            double width = pane.DetailsFieldsGrid.ActualWidth;
            if (width <= 2 || string.IsNullOrEmpty(name.Text)) return;
            var typeface = new System.Windows.Media.Typeface(name.FontFamily, name.FontStyle,
                name.FontWeight, name.FontStretch);
            var measured = new System.Windows.Media.FormattedText(name.Text,
                System.Globalization.CultureInfo.CurrentUICulture, name.FlowDirection, typeface,
                20, name.Foreground, System.Windows.Media.VisualTreeHelper.GetDpi(name).PixelsPerDip);
            // Keep short names at full size. Very long names wrap at the readable minimum.
            double size = Math.Max(12, Math.Min(20, 20 * (width - 2) / Math.Max(1, measured.WidthIncludingTrailingWhitespace)));
            if (Math.Abs(name.FontSize - size) > 0.01) name.FontSize = size;
        }

        private static void ShowDetailsEmpty(FilePane pane)
        {
            pane.DetailsFieldsGrid.Visibility = Visibility.Collapsed;
            pane.DetailsEmptyText.Visibility  = Visibility.Visible;
        }

        private void ShowDetailsSingle(FilePane pane, SearchResult r, int gen)
        {
            pane.DetailsEmptyText.Visibility  = Visibility.Collapsed;
            pane.DetailsFieldsGrid.Visibility = Visibility.Visible;

            pane.DetailsNameText.Text = r.FileName;
            FitDetailsFilename(pane);
            // A folder's size and count fill in when they are known, and stay as they are when it was selected already.
            if (r.IsDirectory) ShowSelectedFolder(pane, r);   // FolderSizing.cs
            else pane.DetailsSizeText.Text = Services.BidiText.Isolate(r.SizeLabel.Length > 0 ? r.SizeLabel : "0 B");
            pane.DetailsModifiedText.Text = r.ModifiedLabel.Length > 0 ? Services.BidiText.Date(r.ModifiedLabel) : "-";
            pane.DetailsPathText.Text = r.ShownPath;
            pane.DetailsTypeText.Text = r.IsDirectory ? Loc("Str_Details_Folder") : DescribeExtension(r.FileName);

            // Created + attributes are not on SearchResult (it is shared with search hits, and
            // eagerly stat-ing two more fields on every row of every search would cost real time
            // for something only ever looked at for ONE selected row at a time). One cheap extra
            // stat here instead, off the UI thread so a slow path - a network share, a removable
            // drive spinning up - cannot hitch the click that selected it.
            pane.DetailsCreatedText.Text = "...";
            pane.DetailsAttrText.Text = "...";
            string path = r.FilePath;
            bool isDir = r.IsDirectory;

            // An archive ENTRY has no file behind it, so there is nothing to stat and nothing
            // to decode: FileInfo and FileStream would both throw on the virtual path and be
            // swallowed by the catches below, which is exception-driven control flow for a
            // case that is known up front. Size and modified are already on the row, straight
            // out of the archive's own directory (Services/ArchiveProvider.cs).
            // An item in the Recycle Bin or on a phone is the same: its row carries everything there is to say.
            bool archiveEntry = r.Binned != null || Services.DevicePath.Is(path)
                                || (Services.ArchiveProvider.TrySplit(path, out _, out string arcEntry) && arcEntry.Length > 0);
            if (archiveEntry)
            {
                pane.DetailsCreatedText.Text = "-";
                pane.DetailsAttrText.Text = "-";
                pane.DetailsPreviewIcon.Source = Services.IconCache.StandIn(r.ArtPath, 128, isDir);
                pane.DetailsPreviewIcon.Visibility = Visibility.Visible;
                pane.DetailsPreviewImage.Visibility = Visibility.Collapsed;
                // A photo in the Recycle Bin is still a file, under the name it was given there.
                if (r.Binned != null && !isDir && IsDetailsImageFile(r.ArtPath)) ReadPhoto(r.ArtPath);
                CorrectDetailsPaneHeight(pane);
                return;
            }

            // A fabricated demo row has no file behind it either, so the stat below would throw
            // into its catch and leave both fields as dashes - which read as a bug in the very
            // captures demo mode exists to produce. The fabricated table answers instead:
            // Created is derived on the entry (DemoFs.Entry.Created, deterministic and earlier
            // than Modified), attributes stay a dash, which is what a normal real file shows
            // anyway. Falls through to the stat for a path demo mode does not know, e.g. a real
            // file opened through a dialog while --demo is up.
            if (DemoMode && Services.DemoFs.Find(path) is { } demoEntry)
            {
                pane.DetailsCreatedText.Text = Services.BidiText.Date(Models.SearchResult.DateLabel(demoEntry.Created));
                pane.DetailsAttrText.Text = "-";
                ApplyDetailsMetadata(pane, Services.FileDetailsMetadata.ForDemo(path));
            }
            else
            _ = Task.Run(() =>
            {
                DateTime created = default;
                string attrs = string.Empty;
                try
                {
                    FileAttributes fa;
                    if (isDir)
                    {
                        var di = new DirectoryInfo(path);
                        created = di.CreationTime;
                        fa = di.Attributes;
                    }
                    else
                    {
                        var fi = new FileInfo(path);
                        created = fi.CreationTime;
                        fa = fi.Attributes;
                    }
                    attrs = DescribeAttributes(fa);
                }
                catch { /* removed or inaccessible between selection and stat - leave the dash */ }
                var metadata = Services.FileDetailsMetadata.Read(path);

                Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gen != pane.DetailsGen) return;   // a newer selection already landed
                    pane.DetailsCreatedText.Text = created == default ? "-" : Services.BidiText.Date(Models.SearchResult.DateLabel(created));
                    pane.DetailsAttrText.Text = attrs.Length > 0 ? attrs : "-";
                    ApplyDetailsMetadata(pane, metadata, r.CloudLabel);
                    CorrectDetailsPaneHeight(pane);
                }));
            });

            // Preview: a real downscaled decode for an image file, the shell's own big icon for
            // everything else (including folders). The icon shows immediately as a placeholder
            // under an image too, so the slot is never blank while the decode is in flight.
            pane.DetailsPreviewIcon.Source = Services.IconCache.StandIn(path, 128, isDir);
            pane.DetailsPreviewIcon.Visibility = Visibility.Visible;

            // --demo has no file behind the selected row, so there is nothing at this path to
            // decode: the preview comes from Services/DemoImages.cs instead, which answers with a
            // photograph from the demo folder beside the repo when there is one and a picture drawn
            // from the path when there is not. Null for a path that is not one of the fabricated
            // pictures, and the strip then keeps the generic icon it already painted above.
            if (!isDir && IsDetailsImageFile(path)) ReadPhoto(path);
            else if (Services.FileThumbnails.Wanted(path, isDir, DetailsPreviewPx))
                ReadPicture(scale => Services.FileThumbnails.Bucket(DetailsPicturePixels(pane, scale), 1), (px, answer) =>
                {
                    pane.DetailsThumbnail?.Cancel();
                    pane.DetailsThumbnail = Services.FileThumbnails.Shared.Load(path, px, answer);
                });

            // A document can be read right here, and keeps its picture or icon until the reading is done.
            if (!isDir && Services.PreviewDocument.Wanted(path))
                pane.DetailsReading = Services.PreviewDocuments.Shared.Load(path, document => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (gen != pane.DetailsGen || document == null) return;
                    pane.DetailsDocument.Show(path, document);
                    pane.DetailsPreviewImage.Visibility = Visibility.Collapsed;
                    pane.DetailsPreviewIcon.Visibility = Visibility.Collapsed;
                    CorrectDetailsPaneHeight(pane);
                })));
            // --demo has no files on disk, but it invents a body for each text file, as the editor shows it.
            else if (!isDir && DemoMode && Services.PreviewDocument.IsPlainText(path) && Services.PreviewDocument.FromText(DemoTextFor(path)) is { } invented)
            {
                pane.DetailsDocument.Show(path, invented);
                pane.DetailsPreviewImage.Visibility = Visibility.Collapsed;
                pane.DetailsPreviewIcon.Visibility = Visibility.Collapsed;
                CorrectDetailsPaneHeight(pane);
            }

            void ReadPhoto(string file) => ReadPicture(scale => DetailsPicturePixels(pane, scale), (px, answer) =>
                Task.Run(() => answer(DemoMode ? Services.DemoImages.Render(file, px) : DecodeDetailsPreview(file, px))));

            void ReadPicture(Func<double, int> pixels, Action<int, Action<BitmapSource?>> read)
            {
                pane.DetailsPicture = new Services.ScaledPicture(pane.DetailsPreviewImage, pixels, read, picture =>
                {
                    if (gen != pane.DetailsGen || pane.DetailsDocument.IsShowing) return;
                    pane.DetailsPreviewImage.Source = picture;
                    pane.DetailsPreviewImage.Visibility = Visibility.Visible;
                    pane.DetailsPreviewIcon.Visibility = Visibility.Collapsed;
                    CorrectDetailsPaneHeight(pane);
                });
                pane.DetailsPicture.Refresh();
            }
        }

        private static void ApplyDetailsMetadata(FilePane pane, Services.FileDetailsMetadata details, string cloud = "")
        {
            pane.DetailsMetadataRows.Children.Clear();
            void Row(string key, string value)
            {
                if (string.IsNullOrEmpty(value)) return;
                value = Services.BidiText.Isolate(value)!;   // "24 bpp" drew as "bpp 24" in a right-to-left window
                var row = new System.Windows.Controls.Grid { Margin = new Thickness(0, 0, 0, 3) };
                row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(86) });
                row.ColumnDefinitions.Add(new System.Windows.Controls.ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var label = new System.Windows.Controls.TextBlock
                {
                    FontSize = 10, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 6, 0),
                };
                label.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, key);
                label.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "MutedTextBrush");
                label.SetResourceReference(System.Windows.Controls.TextBlock.FontFamilyProperty, "MonoFont");
                var text = new System.Windows.Controls.TextBlock
                {
                    Text = value, FontSize = 11, TextWrapping = TextWrapping.Wrap, ToolTip = value,
                };
                text.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextBrush");
                text.SetResourceReference(System.Windows.Controls.TextBlock.FontFamilyProperty, "MonoFont");
                System.Windows.Controls.Grid.SetColumn(text, 1);
                row.Children.Add(label);
                row.Children.Add(text);
                pane.DetailsMetadataRows.Children.Add(row);
            }

            Row("Str_Details_Cloud", cloud);
            if (details.PixelWidth > 0 && details.PixelHeight > 0)
            {
                Row("Str_Details_Dimensions", details.PixelWidth + " × " + details.PixelHeight + " px");
                Row("Str_Details_AspectRatio", details.AspectRatio);
                if (details.BitsPerPixel > 0) Row("Str_Details_ColorDepth", details.BitsPerPixel + " bpp");
                if (details.HasAlpha.HasValue)
                    Row("Str_Details_Transparency", Loc(details.HasAlpha.Value
                        ? "Str_Details_TransparencySupported" : "Str_Details_TransparencyNone"));
            }
            if (details.PageCount.HasValue) Row("Str_Details_Pages", details.PageCount.Value.ToString("N0"));
            if (details.Duration.HasValue)
            {
                var duration = details.Duration.Value;
                Row("Str_Details_Duration", ((long)duration.TotalHours).ToString("00") + ":"
                    + duration.Minutes.ToString("00") + ":" + duration.Seconds.ToString("00"));
            }
            Row("Str_Details_FileVersion", details.FileVersion);
        }

        private static void ShowDetailsMulti(FilePane pane, List<SearchResult> items)
        {
            pane.DetailsEmptyText.Visibility  = Visibility.Collapsed;
            pane.DetailsFieldsGrid.Visibility = Visibility.Visible;

            pane.DetailsNameText.Text = string.Format(Loc("Str_Status_Selected"), items.Count.ToString("N0"));
            FitDetailsFilename(pane);

            // In-memory sum only, never a fresh disk touch: SizeBytes was already stat'd when
            // each row was listed (Browse.cs), so this is cheap even for a big selection.
            long total = 0;
            bool anyFolder = false;
            foreach (var it in items)
            {
                if (it.IsDirectory) { anyFolder = true; continue; }
                total += it.SizeBytes;
            }
            // A trailing "+" when folders are part of the selection: their own contents are not
            // walked, so the true combined total is at least this much, not exactly this much.
            pane.DetailsSizeText.Text = Services.BidiText.Isolate(anyFolder ? DetailsFormatBytes(total) + " +" : DetailsFormatBytes(total));

            pane.DetailsModifiedText.Text = "-";
            pane.DetailsCreatedText.Text = "-";
            pane.DetailsAttrText.Text = "-";
            pane.DetailsTypeText.Text = "-";
            pane.DetailsPathText.Text = items[0].Directory;

            // No single icon reads as "these N different files" - left blank rather than picking
            // one file from the selection at random.
        }

        private static string DescribeExtension(string fileName)
        {
            string ext = Path.GetExtension(fileName);
            if (string.IsNullOrEmpty(ext)) return Loc("Str_Details_NoExt");
            return string.Format(Loc("Str_Details_ExtFile"), ext.TrimStart('.').ToUpperInvariant());
        }

        private static string DescribeAttributes(FileAttributes fa)
        {
            var bits = new List<string>();
            if ((fa & FileAttributes.ReadOnly) != 0) bits.Add(Loc("Str_Details_AttrReadOnly"));
            if ((fa & FileAttributes.Hidden)   != 0) bits.Add(Loc("Str_Details_AttrHidden"));
            if ((fa & FileAttributes.System)   != 0) bits.Add(Loc("Str_Details_AttrSystem"));
            return string.Join(", ", bits);
        }

        private static bool IsDetailsImageFile(string path) => DetailsImageExtensions.Contains(Path.GetExtension(path));

        /// <summary>
        /// Decodes a downscaled preview off the UI thread. Runs entirely inside the calling
        /// (background) thread; the returned bitmap is frozen, so handing it back to the UI
        /// thread afterward is safe. Returns null on any failure (corrupt file, unreadable codec,
        /// file removed mid-decode) rather than throwing - the caller falls back to the icon.
        /// Downscaled AT decode time, not after, and turned the right way up: a portrait photo off
        /// a phone is stored as a landscape frame plus an EXIF tag that WPF does not read on its
        /// own, so the preview used to show it on its side (Services/ImageOrientation.cs).
        /// </summary>
        private static BitmapSource? DecodeDetailsPreview(string path, int px)
            => Services.CloudFiles.IsOnlineOnly(path) ? null : Services.ImageOrientation.Load(path, px, ignoreColorProfile: false);

        private static string DetailsFormatBytes(long b)
        {
            if (b <= 0) return "0 B";
            if (b < 1024) return b + " B";
            double kb = b / 1024.0;
            if (kb < 1024) return kb.ToString("0") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0") + " MB";
            return (mb / 1024.0).ToString("0.00") + " GB";
        }
    }
}
