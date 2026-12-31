using System.Windows;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>
    /// KillerShell's side of the family theme engine. ThemeManager.cs is the KillerUI template and is never edited here:
    /// the sizes and colors that only KillerShell's views use, and its own tab and card spacing, come in through its hooks.
    /// </summary>
    internal static class AppTheme
    {
        /// <summary>Call once before the first theme is loaded, which LocaleManager.Initialize can do too.</summary>
        internal static void Configure()
        {
            ThemeManager.AppTokens = AppTokens;
            ThemeManager.AppDerivedTokens -= AppDerivedTokens;
            ThemeManager.AppDerivedTokens += AppDerivedTokens;
        }

        // Before the family contract, so these win over its defaults and a theme's own value wins over them.
        private static void AppTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            // 98SE's sunken cells already part the status from the version.
            ThemeManager.SetIfAbsent(d, "FooterVersionDividerVisibility",
                d["FooterCellLightThickness"] is Thickness { Left: > 0 } ? Visibility.Collapsed : Visibility.Visible);
            // 4 from the pane, as every other toolbar sits.
            ThemeManager.SetIfAbsent(d, "StorageBarMargin", new Thickness(4));

            // The Performance cards sit 4 apart, tighter than the 8 they keep from the pane's edges:
            // 2 around each card, and 6 more inside the pane's edges
            // (MonitorStripMargin above the panels, MonitorPanelsPadding around them), so 8 there.
            // 98SE states its own tile margin and a 0 grid, and both performance insets follow its
            // grid so its cells still run to the pane edge.
            bool gridStated = d.Contains("MonitorGridMargin");
            ThemeManager.SetIfAbsent(d, "MonitorTileMargin", new Thickness(2));
            // The Storage Analyzer map's outer margin. No bottom: the status line under the map is the app
            // footer's height on its own, and 5px more stood it 29px tall beside a 24px footer.
            ThemeManager.SetIfAbsent(d, "MonitorGridMargin", new Thickness(2, 0, 2, 0));
            ThemeManager.SetIfAbsent(d, "MonitorStripMargin", gridStated ? d["MonitorGridMargin"] : new Thickness(6, 6, 6, 0));
            ThemeManager.SetIfAbsent(d, "MonitorPanelsPadding", gridStated ? d["MonitorGridMargin"] : new Thickness(6, 0, 6, 6));
            // The panels' scrollbar lies over that 8px right gutter instead of taking a column of its own, so the
            // cards line up with the strip's tiles above. 98SE's cells run to the pane edge with no gutter, so its
            // Win98 bar keeps its column.
            ThemeManager.SetIfAbsent(d, "MonitorScrollGutter", !gridStated);
            ThemeManager.SetIfAbsent(d, "ToolTableInset", new Thickness(0));

            // The tabs have no top gap: the family's 3px read as dead room between the title bar and the tabs and
            // pushed the page down with them. 98SE sets its own.
            ThemeManager.SetIfAbsent(d, "TabMargin", new Thickness(0, 0, 0, 1));
            ThemeManager.SetIfAbsent(d, "TabActiveMargin", new Thickness(0));
            ThemeManager.SetIfAbsent(d, "TabInactiveFirstMargin", new Thickness(0, 0, 0, 1));
            ThemeManager.SetIfAbsent(d, "TabInactiveLastMargin", new Thickness(0, 0, 0, 1));
            ThemeManager.SetIfAbsent(d, "TabActiveFirstMargin", new Thickness(0));
            ThemeManager.SetIfAbsent(d, "TabActiveLastMargin", new Thickness(0));
            // How far a tab's edges hang past its right side (Tabs.cs ApplyTabWindow). 98SE sets 2.
            ThemeManager.SetIfAbsent(d, "TabEdgeOverhang", 0.0);

            // The main window's title icon, and the icon of a dialog with a taller caption row, are centered in
            // their row, so they take no top margin of their own. A theme that states TitleIconMargin states both.
            ThemeManager.SetIfAbsent(d, "MainTitleIconMargin", d["TitleIconMargin"] is Thickness icon ? icon : new Thickness(0, 0, 7, 0));
        }

        // After the family contract: values built from family ones.
        private static void AppDerivedTokens(ResourceDictionary d, Theme theme, Accent accent)
        {
            bool flat = d["UseDialogCaption"] is true;
            // One fixed color per Performance graph, so no two metrics share one; Light states its own darker set.
            Tools.PerformanceGraphBrushes.Complete(d);
            // The admin tools' bar, its table header band and the active tab over them: the file browser's menu
            // tier. 98SE keeps its window-face bars, as its folder bars do (Tiling.cs focus ring).
            ThemeManager.Mirror(d, "ToolBarBrush", theme == Theme.SE98 ? "PaneBrush" : "MenuBackgroundBrush");
            // The search panel's mode buttons (AppStyles.xaml ModeButton): the outline button's words, and in 98SE the
            // accent they have there.
            bool cut = d["CutPaper"] is true;
            ThemeManager.Mirror(d, "ModeButtonTextBrush", cut ? "OutlineTextBrush" : "PrimaryBrush");
            ThemeManager.Mirror(d, "ModeButtonHoverTextBrush", cut ? "OutlineHoverTextBrush" : "OnPrimaryBrush");
            // The shortcuts card's two views and the layers of its keyboard: cut pieces, the picked one in the selection's
            // color. 98SE has bare words with a slash between them, and the picked word in the accent.
            ThemeManager.Mirror(d, "PickedWordBrush", cut ? "SelectionFg" : "PrimaryBrush");
            ThemeManager.Mirror(d, "UnpickedWordBrush", cut ? "QuietTextBrush" : "MutedTextBrush");
            d["WordTogglePadding"] = cut ? new Thickness(8, 3, 8, 3) : new Thickness(0);
            d["WordToggleGap"] = new Thickness(cut ? 4 : 0, 0, 0, 0);
            d["WordToggleSlashVisibility"] = cut ? Visibility.Collapsed : Visibility.Visible;
            // The open tab is filled with a marker stroke, and its X and its one-color icon have the name's color there. A closed
            // tab's name is quiet until the pointer is on it. 98SE has no stroke and keeps its gray.
            ThemeManager.Mirror(d, "TabMarkBrush", cut ? "TabMarkerTextBrush" : "MutedTextBrush");
            ThemeManager.Mirror(d, "TabHoverNameBrush", cut ? "TextBrush" : "MutedTextBrush");
            if (cut) d["TabCloseMargin"] = new Thickness(4, -4, 1, 0);   // the X stands on the stroke, clear of its ragged end
            // The X of the details windows: red where buttons are cut, the caption's color in 98SE.
            ThemeManager.Mirror(d, "DetailsCloseBrush", cut ? "CloseMarkBrush" : "ChromeTextBrush");
            // The sidebar's drag line (MainWindow.xaml TreeResizeGrip) fades out at its ends in 98SE only.
            if (!cut)
            {
                var fade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
                fade.GradientStops.Add(new GradientStop(Colors.Transparent, 0));
                fade.GradientStops.Add(new GradientStop(Colors.Black, 0.045));
                fade.GradientStops.Add(new GradientStop(Colors.Black, 0.955));
                fade.GradientStops.Add(new GradientStop(Colors.Transparent, 1));
                fade.Freeze();
                d["TreeGripFade"] = fade;
            }
            // The active tab's top corners (FilePane.xaml tabBd). A theme that outlines its tabs the retro way
            // (98SE) has a square bevel, so the face is square too: a rounded face left its corner pixels open and
            // the neighbouring tab's black outline showed through as a dot. Every other theme takes KillerPDF's 8px,
            // which the foot's curve turns over into the pane (TabSurfaceBorder.DrawFlare).
            ThemeManager.SetIfAbsent(d, "TabActiveCornerRadius", d["RetroActiveTabOutlineVisibility"] is Visibility.Visible
                ? new CornerRadius(0) : new CornerRadius(8, 8, 0, 0));
            // The search panel's rows (MainWindow.xaml SearchPanel). 98SE stands its fields, dropdowns and square
            // buttons at the Win98 field height and its push buttons at the dialog button height; 32 elsewhere.
            ThemeManager.SetIfAbsent(d, "SearchFieldHeight", flat && d["CompactInputMinHeight"] is double field ? field : 32.0);
            ThemeManager.SetIfAbsent(d, "SearchActionHeight", flat && d["DialogButtonHeight"] is double action ? action : 32.0);
            // The shortcuts viewer starts below 98SE's caption band, so its top there is only the 8px gap under that band.
            // The bottom inset is tighter: only the one-line hint sits there.
            d["ShortcutsContentMargin"] = flat ? new Thickness(24, 8, 24, 12) : new Thickness(24, 18, 24, 10);
            // The Fonts card, which pads its own sides: 8px top and bottom by the dialog rule
            // (8 sides, 4 between side-by-side pieces), and 12px more at the top clears the caption band.
            d["OverlayCardContentMargin"] = flat ? new Thickness(0, 20, 0, 20) : new Thickness(0, 8, 0, 20);
            Desktop.BarColors.Complete(d);
        }
    }
}
