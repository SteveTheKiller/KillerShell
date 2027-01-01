using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Controls;

namespace KillerShell.Shell
{
    /// <summary>
    /// In a maximized window the panes along the top carry their tabs in the title bar, each strip above its own pane.
    /// </summary>
    /// <remarks>
    /// Nothing is moved to another parent: the whole tiled area rises by one tab strip, so dragging, dropping, the
    /// overflow list and the join between a tab and its pane all work as they do below the title bar. The strips at
    /// the ends are held clear of the wordmark and of the caption buttons, and whatever they leave empty is still
    /// the window's caption, so it drags and double-clicks like one.
    /// </remarks>
    public partial class MainWindow
    {
        // Between the wordmark and the first tab, and between the last tab's strip and the caption buttons.
        private const double TitleTabsGap = 8;

        // The new tab button and the margins around it.
        private const double NewTabRoom = 26;

        private readonly Dictionary<FilePane, (double Left, double Right)> _titleTabs = [];
        private double _titleTabsRise;
        private double _gapAbovePanes;   // compact mode's, 0 under a title bar
        private bool _titleTabsFlat, _titleTabsLifted;
        private (double Title, double Footer) _titleTabsAway;

        /// <summary>True while the top panes' tabs are in the title bar.</summary>
        internal bool TabsInTitleBar => _titleTabs.Count > 0;

        /// <summary>How tall the title bar has to be for the strips in it, 0 when there are none. A strip outgrows
        /// the theme's title bar on 98SE and at the larger text sizes.</summary>
        private double TitleTabsHeight => _titleTabsRise * _appScale;

        private void InitTitleTabs()
        {
            // Everything that moves a pane or a title bar control ends in a layout pass: the sidebar, a divider, the
            // text size, the theme, the language, the tool search box. This settles after the first one.
            RootGrid.LayoutUpdated += (_, _) => SyncTitleTabs();
        }

        private void SyncTitleTabs()
        {
            var strips = TitleTabStrips();
            double rise = strips.Count == 0 ? 0 : strips.Keys.Max(pane => pane.TabBar.ActualHeight);
            var away = (TitleAway, FooterAway);   // CompactMode.cs
            if (strips.Count == _titleTabs.Count && Math.Abs(rise - _titleTabsRise) < 0.01 && _titleTabsFlat == FlatChrome && _titleTabsLifted == LiftsTabNames && _titleTabsAway == away
                && strips.All(now => _titleTabs.TryGetValue(now.Key, out var was)
                    && Math.Abs(was.Left - now.Value.Left) < 0.5 && Math.Abs(was.Right - now.Value.Right) < 0.5))
                return;

            foreach (var pane in _titleTabs.Keys.Where(pane => !strips.ContainsKey(pane))) SetInCaption(pane, false);
            _titleTabs.Clear();
            foreach (var strip in strips)
            {
                _titleTabs[strip.Key] = strip.Value;
                SetInCaption(strip.Key, true);
            }
            _titleTabsRise = rise;
            _titleTabsFlat = FlatChrome;
            _titleTabsLifted = LiftsTabNames;
            _titleTabsAway = away;

            // With the title bar and the footer gone the panes keep the same gutter at the top and the foot as at the side.
            double gutter = (TryFindResource("PaneOuterMargin") as Thickness? ?? new Thickness(0, -1, 4, 0)).Right;
            _gapAbovePanes = gutter * TitleAway;
            if (rise > 0 || FooterAway > 0)
            {
                var own = TryFindResource("ContentPaneMargin") as Thickness? ?? new Thickness(0);
                // As the title bar slides away the strips in it come down to the top of the window.
                PaneHost.Margin = new Thickness(own.Left, (rise > 0 ? -rise * (1 - TitleAway) : own.Top) + _gapAbovePanes,
                    own.Right, own.Bottom + gutter * FooterAway);
            }
            else PaneHost.SetResourceReference(MarginProperty, "ContentPaneMargin");
            // The tab beside it says what the caption would.
            TitleContextHost.Visibility = rise > 0 ? Visibility.Hidden : Visibility.Visible;
            SyncTitleBarMetrics();   // Chrome.Extras.cs
            ApplyPaneMargins();      // Tiling.cs
            UpdatePaneFocusRing();   // Tiling.cs
        }

        /// <summary>
        /// The panes along the top and how far each one's strip is held in from its pane's sides, in the pane's own
        /// units. Empty when the tabs stay with their panes: the window is not maximized, the title bar is put away,
        /// the tabs are along the bottom, no strip is shown, or one of them would be left too little of the title
        /// bar to be read. A pane with a single tab has no strip, and takes part only by staying below the title bar.
        /// </summary>
        private Dictionary<FilePane, (double Left, double Right)> TitleTabStrips()
        {
            var strips = new Dictionary<FilePane, (double Left, double Right)>();
            double shown = 1 - TitleAway;
            if (shown <= 0 || WindowState != WindowState.Maximized || TabsAtBottom || !PaneHost.IsVisible || PaneHost.ActualWidth <= 0) return strips;

            // In RootGrid's own space, which a right-to-left language mirrors along with everything in it.
            var (nameGrowth, buttonsGrowth) = ClassicGrowth();
            double free = TitleMark.TranslatePoint(new Point(TitleMark.ActualWidth, 0), RootGrid).X + (TitleTabsGap + nameGrowth) * _appScale;
            double end = CaptionPanel.TranslatePoint(new Point(), RootGrid).X - (TitleTabsGap + buttonsGrowth) * _appScale;
            double least = TabFloorWidth + TabChevronWidth + NewTabRoom;
            const double area = 10000;
            foreach (var pair in PaneHost.Tree.Arrange(new Rect(0, 0, area, area), _ => default, PaneTiles.Gap).Panes)
            {
                if (pair.Value.Top > 0.5) continue;
                var pane = pair.Key;
                if (pane.ActualWidth <= 0) return [];
                if (pane.TabBar.Visibility != Visibility.Visible) { strips[pane] = default; continue; }
                double left = pane.TranslatePoint(new Point(), RootGrid).X;
                double right = pane.TranslatePoint(new Point(pane.ActualWidth, 0), RootGrid).X;
                double insetLeft = Math.Max(0, free - left) / _appScale, insetRight = Math.Max(0, right - end) / _appScale;
                // The open tool search box takes room for a moment, and the tabs must not jump out of the title bar for it.
                if (!_toolSearchOpen && pane.ActualWidth - insetLeft - insetRight < least) return [];
                strips[pane] = (insetLeft * shown, Math.Min(insetRight, Math.Max(0, pane.ActualWidth - insetLeft)) * shown);
            }
            return strips.Keys.Any(pane => pane.TabBar.Visibility == Visibility.Visible) ? strips : [];
        }

        // Only the tabs and their buttons answer the mouse up there. The rest of the strip stays the window's caption.
        private static void SetInCaption(FilePane pane, bool inCaption)
        {
            foreach (var part in new UIElement[] { pane.TabStripHost, pane.NewTabBtn, pane.TabOverflowBtn })
            {
                if (inCaption) System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(part, true);
                else part.ClearValue(System.Windows.Shell.WindowChrome.IsHitTestVisibleInChromeProperty);
            }
            // 98SE's title bar is the accent itself, where every button is a raised one.
            bool raised = inCaption && FlatChrome;
            bool lifted = inCaption && LiftsTabNames;
            DressStripButton(pane.NewTabBtn, raised, lifted, "PaneViewButton");
            DressStripButton(pane.TabOverflowBtn, raised, lifted, "SmallGlyphButton");
            foreach (string key in new[] { "TabPadding", "TabFocusPadding" })
            {
                if (lifted && Application.Current?.TryFindResource(key) is Thickness own)
                    pane.TabBar.Resources[key] = new Thickness(own.Left, own.Top - NameLift, own.Right, own.Bottom + NameLift);
                else pane.TabBar.Resources.Remove(key);
            }
        }

        // The title bar has more room under the app's name than over it (KillerUI TitleBarSize). What is in a tab goes up this
        // much to stand on the name's line, and the tab keeps its height. 98SE and contrast themes have a plain title.
        private const double NameLift = 2;
        private static bool LiftsTabNames => !FlatChrome && !SystemParameters.HighContrast;

        private static void DressStripButton(Button button, bool raised, bool lifted, string plain)
        {
            if (button.TryFindResource(raised ? "ChromeButton" : plain) is Style style) button.Style = style;
            if (raised) return;   // SizeStripButtons
            button.Width = 22;
            button.Height = 20;
            button.Margin = new Thickness(2, 4, 2, lifted ? 6 : 3);
            button.VerticalAlignment = VerticalAlignment.Center;
        }

        /// <summary>98SE's title bar around tabs in a band this tall, without the tabs' feet, which stand on the page.</summary>
        private static double ClassicCaption(double band) =>
            KillerFamily.Windowing.TitleTabs.ClassicBar(band - KillerFamily.Windowing.TitleTabs.Clear);

        /// <summary>In 98SE's title bar the buttons beside the tabs are as large as the window's, and in line with them.</summary>
        /// <param name="row">The title bar's height in the window.</param>
        private void SizeStripButtons(double row)
        {
            if (!FlatChrome || _titleTabsRise <= 0) return;
            if (TitleBarParts.TryFindResource("CaptionButtonWidth") is not double width || TitleBarParts.TryFindResource("CaptionButtonHeight") is not double height) return;
            // The strips stand on the foot of the row, which can be a fraction of a pixel taller than they are.
            var place = new Thickness(2, (TitleBarParts.Height - height) / 2 - (row / _appScale - _titleTabsRise), 2, 0);
            var panes = _titleTabs.Keys.ToList();
            var resized = panes.FirstOrDefault(pane => pane.NewTabBtn.Width != width);
            foreach (var pane in panes)
                foreach (var button in new[] { pane.NewTabBtn, pane.TabOverflowBtn })
                {
                    button.Width = width;
                    button.Height = height;
                    button.Margin = place;
                    button.VerticalAlignment = VerticalAlignment.Top;
                }
            if (resized is not null) TabBarResized(resized);   // Tabs.cs, every pane at once
        }

        /// <summary>How much wider the icon with the name and the window's buttons get once 98SE's tabs are up between them.
        /// Counting it before they go up keeps the tabs from going up, losing that room and coming down again without end,
        /// which would freeze the window.</summary>
        private (double Name, double Buttons) ClassicGrowth()
        {
            if (!FlatChrome || TabsInTitleBar || TryFindResource("TabBandHeight") is not double band
                || TitleBarParts.TryFindResource("CaptionButtonWidth") is not double now || TitleBarParts.TryFindResource("TitleBarHeight") is not double low) return default;
            double pixels = _appScale * System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleY;
            double bar = Math.Ceiling(ClassicCaption(band) * pixels - 0.01) / pixels;
            double wide = KillerFamily.Windowing.TitleTabs.ClassicButton(bar, pixels).Width;
            // The icon fills the bar, and the name grows a little less than the bar does.
            return (TitleMark.ActualWidth * Math.Max(0, bar / low - 1), CaptionPanel.Children.OfType<Button>().Count(button => button.IsVisible) * Math.Max(0, wide - now));
        }
    }
}
