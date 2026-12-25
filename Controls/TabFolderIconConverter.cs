using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell
{
    // The tab strip's icon, for EVERY kind of tab - a folder tab's own folder icon, and the brand
    // art for a shell, an editor, Processes, Event Viewer, Performance, Registry Editor or
    // Storage Analyzer.
    //
    // It started as folder-tabs-only (a browsing tab used to carry no icon at all, because
    // TabGlyph - the strip's other slot - was a Segoe MDL2 glyph reserved for the non-folder
    // kinds). Now that there is real art for every kind, this answers for all of them and the
    // glyph slot is only a fallback for anything without a picture (2026-08-08).
    //
    // The tab itself is the first MultiBinding value. CurrentFolder, IsBrowsing and TabGlyph are
    // additional values so WPF reruns this converter when navigation or terminal state changes.
    public sealed class TabFolderIconConverter : IValueConverter, IMultiValueConverter
    {
        private static bool IsSearchTab(SearchTab t) =>
            t.PipeFiles != null || t.Filters.Count > 0
            || t.Groups.Any(g => g.Terms.Any(x => !string.IsNullOrWhiteSpace(x.Pattern)));

        // The size the strip draws it at (FilePane.xaml tabFolderIcon).
        public object? Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => value is SearchTab t ? PictureOf(t, 20, onDisk: true) : null;

        /// <summary>A tab's picture, for the strip and for its window's icon (Services/WindowArt.cs).</summary>
        /// <param name="pixels">The size before scaling. The Killer icons have a drawing for each small one.</param>
        /// <param name="onDisk">Leaves out the picture of a folder that is gone. That asks the disk, or a network that may not answer.</param>
        internal static ImageSource? PictureOf(SearchTab t, int pixels, bool onDisk)
        {
            // Ordered by how specific the test is. IsBrowsing is LAST of the real kinds because a
            // tab can be browsing and something else at the same time.
            if (t.IsTerminal)
            {
                // Read off the GLYPH the strip already carries rather than the terminal's own
                // state: TerminalProfile hands the tab E756 for a shell and E7EF for an elevated
                // one, and TerminalTabs.cs swaps in E711 when the shell exits. TerminalControl
                // does not expose its profile, and duplicating the decision here would let the
                // icon and the glyph disagree about the same tab.
                return IconCache.Art(Glyph(t) switch
                {
                    (char)0xE711 => "dead_shell_icon",
                    (char)0xE7EF => "admin_term_icon",
                    _            => "term_icon",
                }, pixels);
            }
            if (t.IsEditor)             return IconCache.Art("text_editor_icon", pixels);
            if (t.IsProcessList)        return IconCache.Art("task_manager", pixels);
            if (t.IsEventViewer)        return IconCache.Art("event_viewer", pixels);
            if (t.IsPerformanceMonitor) return IconCache.Art("perf_icon", pixels);
            if (t.IsRegistryEditor)     return IconCache.Art("registry_editor_icon", pixels);
            // The analyzer represents disk usage, so use the exact theme-aware hard-drive art
            // the folder tree uses for drive roots instead of its old generic MDL2 dash.
            if (t.IsStorageAnalyzer)    return IconCache.Art("drive_icon", pixels);

            // A SEARCH tab. Tested on IsSearching, NOT on !IsBrowsing: a fresh or Home tab is
            // also not browsing, and keying off that would have stamped the search icon on every
            // empty tab. A search tab carries a CurrentFolder too - its last-clicked result's
            // folder - which is why this has to come before the folder branch.
            // IsSearching is only true while the engine runs, so a finished search, a piped tab
            // and a restored or --demo search tab are recognized by what they hold instead.
            if (t.IsSearching || (!t.IsBrowsing && (t.HasSearch || IsSearchTab(t)))) return IconCache.Art("search_results_icon", pixels);

            if (!t.IsBrowsing || string.IsNullOrEmpty(t.CurrentFolder)) return null;
            // This PC is a sentinel, not a directory, so the existence check below would drop it.
            if (Shell.MainWindow.IsThisPc(t.CurrentFolder)) return IconCache.ForComputer(pixels);
            if (Shell.MainWindow.IsRecycleBin(t.CurrentFolder)) return IconCache.ForRecycleBin(pixels);
            // A --demo folder is fabricated (DemoFileSystem.cs) and not on disk, so ask the demo
            // table too; IconCache answers demo paths from the same table the folder tree uses.
            if (onDisk && !Shell.MainWindow.IsListingOnly(t.CurrentFolder) && !Directory.Exists(t.CurrentFolder)
                && !(Shell.MainWindow.DemoMode && DemoFs.Has(t.CurrentFolder))) return null;

            // The strip's PixelImage finds the drawing for the size it covers, which is why the fix for a
            // crushed tab icon is the Width/Height in FilePane.xaml, not this number.
            return IconCache.For(t.CurrentFolder, pixels, isDirectory: true);
        }

        private static char Glyph(SearchTab t) =>
            string.IsNullOrEmpty(t.TabGlyph) ? '\0' : t.TabGlyph[0];

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        public object? Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length == 0 ? null : Convert(values[0], targetType, parameter, culture);

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }

    /// <summary>
    /// True when <see cref="TabFolderIconConverter"/> has art for this tab. The tab template hides
    /// the Segoe MDL2 glyph when it does, so a shell or Processes tab shows its picture instead of
    /// both. One converter asking the other keeps the two decisions from drifting apart.
    /// </summary>
    public sealed class TabHasArtConverter : IValueConverter, IMultiValueConverter
    {
        private static readonly TabFolderIconConverter Icon = new();

        public object Convert(object value, Type targetType, object parameter, CultureInfo culture)
            => Icon.Convert(value, typeof(ImageSource), parameter!, culture) != null;

        public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture)
            => throw new NotSupportedException();

        public object Convert(object[] values, Type targetType, object parameter, CultureInfo culture)
            => values.Length != 0 && Icon.Convert(values[0], typeof(ImageSource), parameter!, culture) != null;

        public object[] ConvertBack(object value, Type[] targetTypes, object parameter, CultureInfo culture)
            => throw new NotSupportedException();
    }
}
