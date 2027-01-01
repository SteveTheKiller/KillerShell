using KillerShell.Models;
using KillerShell.Tools;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;

// Which bar a pane wears. Partial of MainWindow.
//
// Five kinds of tab, and only ever one bar up:
//
//   listing        LocationRow    back / forward / up / star / address / view / sort / filter
//   shell          TerminalBar    where the shell is, plus the shell verbs   (TerminalBar.cs)
//   document       the editor bar save / undo / redo / find / go to / wrap / gear (EditorBar.cs)
//   Task Manager   (none)         the filter box lives inside ProcessListControl itself
//   Event Viewer   (none)         the log/level pickers and filter box live inside EventViewerControl
//   Performance    (none)         the gauges and their readouts live inside PerformanceMonitorControl
//   Registry       (none)         the address bar, tree and value grid live inside RegistryEditorControl
//
// They used to be one row for all three, with the listing tools hidden on a shell tab. That was
// fine while a shell was the only other kind, because a shell does have a working directory and
// the address row could just about carry it. A DOCUMENT has nothing the row can say: back and
// forward have no history to walk, up has nowhere to go, the star saves a folder you are not
// looking at, and the view and sort buttons act on a list that is not on screen. Chrome you have
// to read past to reach the two controls you wanted is worse than no chrome. A Task Manager tab
// is the same story again, minus even a bar of its own to carry - there is nothing about a
// process list a location row could say, and its one control (the filter box) already lives
// inside ProcessListControl (Shell/ProcessTabs.cs). An Event Viewer tab is the same story a
// third time, with its own control (Tools/EventViewerControl.cs) carrying its own filter row. A
// Performance tab is the same story a fourth time - there is nothing to filter or navigate over a
// set of live gauges, so it wears no bar either. A Registry Editor tab is the same story a fifth
// time, with its own control (Tools/RegistryEditorControl.cs) carrying its own address bar.
//
// The shell and document bars live inside their own hosts (FilePane.xaml), so they appear and
// disappear with the thing they belong to. The only decision left here is the location row.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>
        /// Show the location row only on a listing tab. Called from ActivateTab.
        /// </summary>
        /// <remarks>
        /// Alt+M's per-pane hide still wins (MenuBar.cs): a pane whose row the user has put away
        /// keeps it away when they switch back to a folder tab, rather than having it handed
        /// back by a tab switch they did not think of as a request for chrome.
        ///
        /// The animated path is deliberately not used. Alt+M slides because the row is the thing
        /// you are looking at when you press it; a tab switch replaces the whole pane at once,
        /// and a row sliding shut underneath that reads as lag rather than as motion.
        /// </remarks>
        private void ApplyPaneBars(SearchTab t)
        {
            RefreshActiveTabSurface(Pane);
            SetLocationRow(Pane, hidden: !WearsLocationRow(t) || Pane.MenuBarHidden, animate: false);
        }

        internal void RefreshActiveTabSurface(FilePane pane)
        {
            pane.RefreshBottomTabPeek();
            var t = pane.Active;
            if (t == null) return;
            ApplyBarPlacement(pane);   // TabPlacement.cs: the bars follow a bottom tab row
            // Bars sit against the tab row on either side now, so a bottom tab meets the page's foot only while
            // Alt+M has the bar put away; otherwise it joins its bar exactly as a top tab does.
            bool tabsBelow = Grid.GetRow(pane.TabBar) == 2;
            bool bottom = tabsBelow && pane.MenuBarHidden;
            if (WearsLocationRow(t))
            {
                // What the tab meets with the bar put away: the list's paper, which the headings lie on too. 98SE and a
                // contrast theme have a strip behind the headings.
                FrameworkElement content = !tabsBelow && pane.ViewMode == 2 && pane.TryFindResource("CutPaper") is not true
                    ? pane.DetailsHeaderBand : pane.ResultsSurface;
                if (tabsBelow)
                {
                    // The summary spans the bottom edge; side details leave the listing beside it.
                    if (pane.PaneStatusBar.Visibility == Visibility.Visible)
                        content = pane.ResultsPane;
                    else if (pane.DetailsPane.Visibility == Visibility.Visible && !pane.DetailsPaneOnRight)
                        content = pane.DetailsPane;
                }
                Bind(FilePane.MenuBarContentBrushProperty, content, "Background");
                Bind(FilePane.MenuBarShownBrushProperty, pane.LocationRow, "Background");
            }
            else if (t.Term != null)
            {
                Bind(FilePane.MenuBarContentBrushProperty, t.Term, nameof(Terminal.TerminalControl.ScreenBackground));
                Bind(FilePane.MenuBarShownBrushProperty, pane.TerminalBarRow, "Background");
            }
            else if (t.Editor != null)
            {
                Bind(FilePane.MenuBarContentBrushProperty, t.Editor, "Background");
                Bind(FilePane.MenuBarShownBrushProperty, pane.EditorBarRow, "Background");
            }
            else
            {
                FrameworkElement? tool = (FrameworkElement?)t.Procs ?? (FrameworkElement?)t.Events
                    ?? (FrameworkElement?)t.Perf ?? (FrameworkElement?)t.Registry ?? (FrameworkElement?)t.Storage ?? t.Connections;
                if (tool != null)
                {
                    // The admin tools' active tab joins their bar (ToolTabChrome.WrapBar), not the page under the rows.
                    if (t.IsProcessList || t.IsEventViewer || t.IsRegistryEditor || t.IsConnections)
                        pane.SetResourceReference(FilePane.MenuBarShownBrushProperty, "ToolBarBrush");
                    else
                        Bind(FilePane.MenuBarShownBrushProperty, tool, "Background");
                    Bind(FilePane.MenuBarContentBrushProperty, tool, "Background");
                }
            }
            if (t.Term != null)
                Bind(FilePane.MenuBarContentForegroundProperty, t.Term, nameof(Terminal.TerminalControl.ScreenForeground));
            else
                pane.ClearValue(FilePane.MenuBarContentForegroundProperty);

            // The active tab's ink paints the surface it joins: the page's bar (the location, shell or document row)
            // on either side; a listing, shell or document whose bar is put away, or any bottom tab, meets the page.
            // A shell or editor with its bar hidden kept the bar's menu ink and read as a shadow over its screen.
            // A bottom listing whose status row or bottom details are showing meets the frame's menu surface, not
            // the list (the frame and DetailsPane are MenuBackgroundBrush, the list is ListPaneBrush).
            bool meetsFrame = bottom && WearsLocationRow(t)
                && (pane.PaneStatusBar.Visibility == Visibility.Visible
                    || (pane.DetailsPane.Visibility == Visibility.Visible && !pane.DetailsPaneOnRight));
            var (inkBrush, inkScreen) = meetsFrame ? ("MenuBackgroundBrush", false)
                : TabJoinSurface(t, bottom || (pane.MenuBarHidden && (WearsLocationRow(t) || t.Term != null || t.Editor != null)));
            pane.ActiveTabInkBrush = inkBrush;
            pane.ActiveTabInkScreen = inkScreen;

            void Bind(DependencyProperty property, object source, string path)
                => pane.SetBinding(property, new Binding(path) { Source = source });
        }

        // The brush key and strength each page is inked with: the listing and Performance on the list surface, the
        // shell and editor on their own screens, the admin tools on the pane surface at screen strength
        // (ToolTabChrome.Ink). A tab that meets a bar instead takes the bar's menu surface, the tool tabs' filter bar
        // (ToolTabChrome.WrapBar) included; Storage keeps its bar on the page, so it always meets the page.
        private static (string Brush, bool Screen) TabJoinSurface(SearchTab t, bool meetsPage)
        {
            if (t.IsPerformanceMonitor) return ("ListPaneBrush", false);
            // Storage's frame is the menu surface on Trash Polka (StorageAnalyzerControl.ApplySurfaces).
            if (t.IsStorageAnalyzer) return ("MenuBackgroundBrush", true);
            // The admin tools' bars travel with the tabs (ToolTabChrome.PlaceBars), so their tab always meets the bar.
            if (t.IsProcessList || t.IsEventViewer || t.IsRegistryEditor || t.IsConnections) return ("MenuBackgroundBrush", false);
            if (!meetsPage) return ("MenuBackgroundBrush", false);
            // A screen that keeps its own fill (the LCD skin) shows no ink, so neither does its tab: an unknown key
            // leaves tabInk unpainted and the face shows the screen's own color (MenuBarShownBrush).
            if (t.Term != null) return (t.Term.ShowsScreenInk ? "TerminalBackgroundBrush" : "", t.Term.ShowsScreenInk);
            if (t.Editor != null) return ("EditorBackgroundBrush", true);
            return ("ListPaneBrush", false);
        }

        /// <summary>
        /// True only for a LISTING tab - the one kind the location row has anything to say
        /// about. Every other kind wears its own bar instead (shell, document) or carries its
        /// controls inside its own control (Task Manager, Event Viewer, Performance, Registry,
        /// Storage).
        /// </summary>
        /// <remarks>
        /// The rule lives here, in one predicate, because it has to be enforced in TWO places
        /// and used to be spelled out in only one. ApplyPaneBars runs on a tab switch; the
        /// Alt+M menubar toggle (MenuBar.cs) reaches the same row without going through a
        /// tab switch at all, and it had no tab-kind test. Toggling it on a shell tab therefore
        /// slid the folder location row open directly ABOVE the shell's own bar and the tab came
        /// up wearing two identical stacked bars until the next tab switch tidied it away. It
        /// was reachable in one keystroke on any pane whose row was already hidden - which
        /// includes every elevated / --shell startup window, since that path hides the row up
        /// front (TerminalTabs.cs). SetLocationRow now consults this on every call, so no caller
        /// can hand the row to a tab that does not wear one.
        /// </remarks>
        private static bool WearsLocationRow(SearchTab? t)
            => t != null
               && !t.IsTerminal && !t.IsEditor && !t.IsProcessList && !t.IsEventViewer
               && !t.IsPerformanceMonitor && !t.IsRegistryEditor && !t.IsStorageAnalyzer && !t.IsConnections;
    }
}
