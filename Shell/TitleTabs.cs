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
        private bool _titleTabsFlat;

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
            if (strips.Count == _titleTabs.Count && Math.Abs(rise - _titleTabsRise) < 0.01 && _titleTabsFlat == FlatChrome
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

            if (rise > 0)
            {
                var own = TryFindResource("ContentPaneMargin") as Thickness? ?? new Thickness(0);
                PaneHost.Margin = new Thickness(own.Left, -rise, own.Right, own.Bottom);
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
        /// units. Empty when the tabs stay with their panes: the window is not maximized, the tabs are along the
        /// bottom, a strip is not shown, or one of them would be left too little of the title bar to be read.
        /// </summary>
        private Dictionary<FilePane, (double Left, double Right)> TitleTabStrips()
        {
            var strips = new Dictionary<FilePane, (double Left, double Right)>();
            if (WindowState != WindowState.Maximized || TabsAtBottom || !PaneHost.IsVisible || PaneHost.ActualWidth <= 0) return strips;

            // In RootGrid's own space, which a right-to-left language mirrors along with everything in it.
            double free = TitleLogoPanel.TranslatePoint(new Point(TitleLogoPanel.ActualWidth, 0), RootGrid).X + TitleTabsGap;
            double end = CaptionPanel.TranslatePoint(new Point(), RootGrid).X - TitleTabsGap;
            double least = TabFloorWidth + TabChevronWidth + NewTabRoom;
            const double area = 10000;
            foreach (var pair in PaneHost.Tree.Arrange(new Rect(0, 0, area, area), _ => default, PaneTiles.Gap).Panes)
            {
                if (pair.Value.Top > 0.5) continue;
                var pane = pair.Key;
                if (pane.TabBar.Visibility != Visibility.Visible || pane.ActualWidth <= 0) return [];
                double left = pane.TranslatePoint(new Point(), RootGrid).X;
                double right = pane.TranslatePoint(new Point(pane.ActualWidth, 0), RootGrid).X;
                double insetLeft = Math.Max(0, free - left) / _appScale, insetRight = Math.Max(0, right - end) / _appScale;
                // The open tool search box takes room for a moment, and the tabs must not jump out of the title bar for it.
                if (!_toolSearchOpen && pane.ActualWidth - insetLeft - insetRight < least) return [];
                strips[pane] = (insetLeft, Math.Min(insetRight, Math.Max(0, pane.ActualWidth - insetLeft)));
            }
            return strips;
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
            DressStripButton(pane.NewTabBtn, raised, "PaneViewButton");
            DressStripButton(pane.TabOverflowBtn, raised, "RailButton");
        }

        private static void DressStripButton(Button button, bool raised, string plain)
        {
            if (button.TryFindResource(raised ? "ChromeButton" : plain) is not Style style || ReferenceEquals(button.Style, style)) return;
            button.Style = style;
            button.Width = raised ? 20 : 22;
            button.Height = raised ? 18 : 20;
        }
    }
}
