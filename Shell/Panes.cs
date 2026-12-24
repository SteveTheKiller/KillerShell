using System.Collections.ObjectModel;
using System.Linq;
using KillerShell.Models;

namespace KillerShell.Shell
{
    // Which pane the window's commands act on. Partial of MainWindow.
    //
    // The focused pane moves with the click and every command keeps working untouched, which is
    // why the named controls are reached through this one property rather than being referenced
    // directly at 133 call sites. Tabs.cs, Results.cs and FileCommands.cs never had to learn how
    // many panes there are, because they were already asking for "the focused pane".
    public partial class MainWindow
    {
        private FilePane? _focus;

        /// <summary>
        /// The pane every command acts on. Resolved on first use rather than in the ctor: the
        /// panes are built by InitializeComponent, and some initialization runs before that
        /// finishes.
        /// </summary>
        internal FilePane Pane => _focus ??= LeftPane;

        /// <summary>
        /// Point every command at <paramref name="pane"/>. Raised by a click anywhere inside a
        /// pane (FilePane's ctor).
        /// </summary>
        internal void FocusPane(FilePane pane)
        {
            // A pane on its way out still takes clicks until its slide ends (Tiling.cs ClosePane).
            if (_focus == pane || !PaneHost.Tree.Contains(pane)) return;
            CaptureTab(_active);
            _focus = pane;

            // The window chrome - search panel, footer line, nav buttons - shows the focused
            // pane's tab, so moving focus has to re-point it at that pane's active tab.
            if (pane.Active != null) ActivateTab(pane.Active);

            UpdatePaneFocusRing();   // Tiling.cs - the accent ring follows focus
        }

        /// <summary>A card over the window that the pane keys wait behind.</summary>
        private bool OverlayUp => ShortcutsOverlay.IsVisible || AboutOverlay.IsVisible || FontsOverlay.IsVisible
            || PatternHelpOverlay.IsVisible;

        /// <summary>F6 goes on to the next pane in reading order and round to the first again, Shift+F6 the other way.</summary>
        private void SwitchFocusedPane(int step)
        {
            if (!Tiled || OverlayUp) return;

            var target = NextPane(Pane, step);
            if (!target.IsVisible || target.Active == null) return;
            if (Pane.AddressBox.IsVisible) EndEditAddress();
            FocusPane(target);
            FocusTabContent(target, target.Active);
        }

        /// <summary>Puts the keyboard in what the pane's tab shows, once it is on screen.</summary>
        private void FocusTabContent(FilePane target, Models.SearchTab tab)
        {
            QueueTabFocus(tab, () =>
            {
                if (tab.Term != null) tab.Term.Focus();
                else if (tab.Editor != null) tab.Editor.TextArea.Focus();
                else if (tab.Procs != null) tab.Procs.FocusFilter();
                else if (tab.Events != null) tab.Events.FocusFilter();
                else if (tab.Registry != null) tab.Registry.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
                else if (tab.Perf != null) tab.Perf.MoveFocus(new System.Windows.Input.TraversalRequest(System.Windows.Input.FocusNavigationDirection.First));
                else if (tab.Storage != null) tab.Storage.Focus();
                else if (tab.Connections != null) tab.Connections.FocusSearch();
                else target.ResultsList.Focus();
            });
        }

        private FilePane NextPane(FilePane pane, int step = 1)
        {
            var panes = PaneHost.Tree.Panes.ToList();
            return panes[(panes.IndexOf(pane) + step + panes.Count) % panes.Count];
        }

        /// <summary>
        /// Move focus WITHOUT re-pointing the window chrome or the focus ring. Used only while
        /// working on a pane that is not the one the user is looking at (Tiling.cs SeedPane): the
        /// point is to run Tabs.cs's own CreateTab/ActivateTab against a chosen pane and then put
        /// focus straight back, so the visible chrome must not follow the detour.
        /// </summary>
        private void FocusPaneQuiet(FilePane pane) => _focus = pane;

        private void QueueTabFocus(SearchTab tab, System.Action focus)
        {
            var owner = Pane;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new System.Action(() =>
            {
                if (ReferenceEquals(Pane, owner) && ReferenceEquals(owner.Active, tab) && owner.IsVisible)
                    focus();
            }));
        }

        /// <summary>The panes on screen, in reading order.</summary>
        private System.Collections.Generic.IEnumerable<FilePane> LivePanes() => PaneHost.Tree.Panes;

        /// <summary>
        /// A stable settings-key suffix for what each pane keeps for itself across restarts (zoom, density,
        /// column widths, its details strip and its bar). It goes with the pane's slot, so a layout that comes
        /// back finds every pane the way it was; the first two keep the names they had when there were only two.
        /// </summary>
        private static string PaneKey(FilePane p) => p.Slot switch { 0 => "L", 1 => "R", _ => "P" + (p.Slot + 1) };

        /// <summary>
        /// Run <paramref name="apply"/> once per live pane, with focus pointed at each in turn,
        /// then hand focus back.
        ///
        /// This exists for WINDOW-WIDE settings that are mirrored into per-pane controls - the
        /// show-hidden and folders-on-top toggles, and (at startup / when a new pane opens)
        /// applying each pane's own results view mode so none is left sitting on whatever its
        /// XAML happened to default to. Those write through `Pane`, so on their own they only
        /// ever reached the focused pane.
        ///
        /// The results view mode itself is NOT window-wide any more (2026-08-03) - each
        /// pane keeps its own (FilePane.ViewMode) and changing it now only touches the pane you
        /// changed it in. ApplyResultsView still runs through here because the FIRST time a pane
        /// becomes live its template/panel have never been set up at all.
        ///
        /// Per-TAB state is not this. That legitimately belongs to one pane and is applied by
        /// ActivateTab.
        /// </summary>
        private void ForEachPane(System.Action apply)
        {
            var keep = Pane;
            foreach (var p in LivePanes()) { FocusPaneQuiet(p); apply(); }
            FocusPaneQuiet(keep);
        }

        // Tabs belong to a PANE, not to the window (FilePane.Tabs / FilePane.Active). These two
        // keep the old field names so the ~100 call sites across Tabs.cs, Session.cs, Results.cs
        // and the rest read exactly as they did - they now just resolve against whichever pane
        // has focus instead of against one window-wide collection.
        private ObservableCollection<SearchTab> _tabs => Pane.Tabs;

        private SearchTab _active
        {
            get => Pane.Active;
            set => Pane.Active = value;
        }
    }
}
