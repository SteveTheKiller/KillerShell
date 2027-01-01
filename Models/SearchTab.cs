using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Threading;

using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Models
{
    // One search tab: a complete, independent search - folder + terms + filters +
    // include/exclude + results + run state. The left panel and results pane always
    // show the ACTIVE tab; switching tabs swaps every ItemsSource/field over to the
    // incoming tab (see MainWindow ApplyTab/CaptureTab).
    public class SearchTab(string title) : INotifyPropertyChanged
    {
        public ObservableCollection<TermGroup>    Groups  { get; } = [];
        public ObservableCollection<SearchFilter> Filters { get; } = [];
        public ResultRows Results { get; } = [];

        // Each tab owns its engine so searches on different tabs never share state.
        public SearchEngine Engine { get; } = new();
        public CancellationTokenSource? Cts;
        // Notifying, so the tab strip's icon (TabFolderIconConverter) re-evaluates when a search
        // starts and ends. A plain field never repainted the tab, so a search tab kept whatever
        // the converter answered when the tab was first drawn, which was usually nothing.
        private bool _isSearching;
        public bool IsSearching
        {
            get => _isSearching;
            set { _isSearching = value; Notify(); }
        }

        // True once this tab has run a search, so a finished search keeps its search icon even
        // while its terms still live in the left panel rather than in Groups.
        private bool _hasSearch;
        public bool HasSearch
        {
            get => _hasSearch;
            set { _hasSearch = value; Notify(); }
        }

        // ── Shell (Terminal/) ────────────────────────────────────
        // A terminal tab owns its control, and the control owns the pty. Held here rather than
        // rebuilt on activation because a shell has STATE: rebuilding it on every tab switch
        // would kill whatever was running in it.
        // Internal, not public: TerminalControl is internal, and this model is public.
        internal KillerShell.Terminal.TerminalControl? Term;

        /// <summary>True when this tab is a shell rather than a folder or a search.</summary>
        public bool IsTerminal => Term != null;

        /// <summary>
        /// The shell's own exe (pwsh.exe/powershell.exe/cmd.exe), set alongside Term. Not used
        /// to run anything - CommandLine already did that - only so something wanting a REAL
        /// icon for a shell tab (the tab-strip overflow menu, Tabs.cs) can ask IconCache for the
        /// system's own PowerShell/cmd icon instead of an app-drawn glyph.
        /// </summary>
        internal string? TermExePath;
        internal KillerShell.Terminal.TerminalProfile? LaunchProfile;

        // ── Editing (Editing/) ───────────────────────────────────
        // A document tab owns its editor, and the editor owns the text, the undo stack and the
        // caret. Held here rather than rebuilt on activation for the same reason the shell is:
        // rebuilding it on every tab switch would throw away all three, and unsaved changes with
        // them. Internal, not public: EditorControl is internal, and this model is public.
        internal KillerShell.Editing.EditorControl? Editor;

        /// <summary>True when this tab is a document rather than a folder, search or shell.</summary>
        public bool IsEditor => Editor != null;

        // ── Task Manager (Tools/ProcessListControl.cs) ────────────
        // A process-list tab owns its control the same way a shell owns its pty and a document
        // owns its editor: the control holds a live refresh timer, a filter and the grid's own
        // sort/scroll state, and rebuilding it on every tab switch would throw all of that away.
        // Internal, not public: ProcessListControl is internal, and this model is public.
        // A property that announces its flag: the tab is in the strip before its tool attaches, and the
        // tab template keys its face on these flags (FilePane.xaml), so a silent field left that face stale.
        internal KillerShell.Tools.ProcessListControl? Procs
        {
            get => _procs;
            set { _procs = value; Notify(nameof(IsProcessList)); }
        }
        private KillerShell.Tools.ProcessListControl? _procs;

        /// <summary>True when this tab is a Task Manager rather than a folder, search, shell or document.</summary>
        public bool IsProcessList => Procs != null;

        // ── Event Viewer (Tools/EventViewerControl.cs) ─────────────
        // Same "own host, own control" reasoning as Procs above: the control holds the log
        // source/level pickers, the filter text and the grid's own sort/scroll state, plus a
        // background load loop that would restart from nothing on every tab switch if this were
        // rebuilt instead of moved. Internal, not public: EventViewerControl is internal, and
        // this model is public.
        internal KillerShell.Tools.EventViewerControl? Events
        {
            get => _events;
            set { _events = value; Notify(nameof(IsEventViewer)); }
        }
        private KillerShell.Tools.EventViewerControl? _events;

        /// <summary>True when this tab is an Event Viewer rather than a folder, search, shell,
        /// document or Task Manager.</summary>
        public bool IsEventViewer => Events != null;

        // ── Performance Monitor (Tools/PerformanceMonitorControl.cs) ────
        // Same "own host, own control" reasoning as Procs/Events above: the control holds the
        // live refresh timer, the sparkline history for each metric, and a one-time cache of the
        // static hardware info - rebuilding it on every tab switch would throw the graph history
        // away and re-run the WMI hardware query for no reason. Internal, not public:
        // PerformanceMonitorControl is internal, and this model is public.
        internal KillerShell.Tools.PerformanceMonitorControl? Perf
        {
            get => _perf;
            set { _perf = value; Notify(nameof(IsPerformanceMonitor)); }
        }
        private KillerShell.Tools.PerformanceMonitorControl? _perf;

        /// <summary>True when this tab is the Performance Monitor rather than a folder, search,
        /// shell, document, Task Manager or Event Viewer.</summary>
        public bool IsPerformanceMonitor => Perf != null;

        // ── Registry Editor (Tools/RegistryEditorControl.cs) ────────────
        // Same "own host, own control" reasoning as Procs/Events/Perf above: the control holds
        // the loaded tree (which keys are expanded, which values are cached for the selected
        // key) and rebuilding it on every tab switch would throw the whole browse position away.
        // Internal, not public: RegistryEditorControl is internal, and this model is public.
        internal KillerShell.Tools.RegistryEditorControl? Registry
        {
            get => _registry;
            set { _registry = value; Notify(nameof(IsRegistryEditor)); }
        }
        private KillerShell.Tools.RegistryEditorControl? _registry;

        /// <summary>True when this tab is the Registry Editor rather than a folder, search,
        /// shell, document, Task Manager, Event Viewer or Performance Monitor. Admin-only -
        /// see Shell/RegistryEditorTabs.cs.</summary>
        public bool IsRegistryEditor => Registry != null;

        // ── Storage Analyzer (Tools/StorageAnalyzerControl.cs) ──────────
        // Same "own host, own control" reasoning as the tool tabs above: the control holds
        // the whole scanned tree - a full drive walk - and rebuilding it on a tab switch
        // would throw the entire scan away. Internal, not public: StorageAnalyzerControl is
        // internal, and this model is public.
        internal KillerShell.Tools.StorageAnalyzerControl? Storage
        {
            get => _storage;
            set { _storage = value; Notify(nameof(IsStorageAnalyzer)); }
        }
        private KillerShell.Tools.StorageAnalyzerControl? _storage;

        /// <summary>True when this tab is the Storage Analyzer rather than any other kind.</summary>
        public bool IsStorageAnalyzer => Storage != null;

        // ── Remote connections (Tools/ConnectionsControl.cs) ────────────
        internal KillerShell.Tools.ConnectionsControl? Connections
        {
            get => _connections;
            set { _connections = value; Notify(nameof(IsConnections)); }
        }
        private KillerShell.Tools.ConnectionsControl? _connections;

        /// <summary>True when this tab is the list of saved connections. What one of them opens is a tab of its own.</summary>
        public bool IsConnections => Connections != null;

        // ── Browsing (Browse.cs) ─────────────────────────────────
        // A tab is either showing a folder's contents or a search's results, in the same
        // Results collection. IsBrowsing says which, so the sort can put folders first and the
        // nav buttons know whether they mean anything.
        //
        // Both notifying (2026-08-02, needed for the tab strip's real folder icon,
        // TabFolderIconConverter): a plain field never repaints a bound row on its own - the
        // same trap CLAUDE.md documents for KillerNotes' sidebar - and CurrentFolder changes
        // constantly without the tab itself being replaced, on every navigation within it.
        private bool _isBrowsing;
        public bool IsBrowsing
        {
            get => _isBrowsing;
            set { _isBrowsing = value; Notify(); }
        }

        private string _currentFolder = string.Empty;
        public string CurrentFolder
        {
            get => _currentFolder;
            set { _currentFolder = value; Notify(); }
        }

        /// <summary>A tab brought back from a saved line, which has a place but no rows yet. True until its rows are in.</summary>
        public bool NeedsListing;

        // Back / forward, browser-style: a list of visited folders plus a cursor into it, rather
        // than two stacks, so Forward survives going Back several steps.
        public List<string> History      = [];
        public int          HistoryIndex = -1;

        // Search config captured from the left panel when switching away.
        public string RootPath        = string.Empty;
        public string IncludePatterns = "*.*";
        public string ExcludePatterns = string.Empty;
        public bool   CaseSensitive;

        // Last-known footer/status text so a tab switch restores what this search showed.
        public string StatusMessage = string.Empty;
        public string ScannedLabel  = string.Empty;
        public string StatsLabel    = string.Empty;

        // Raw pieces behind the rendered lines above: resource key + args instead of
        // final text, so a live language switch can re-render EVERY tab's status
        // (RelocalizeDynamicUi). Null/-1 = nothing stored (transient text stays as-is).
        public string?   StatusKey;
        public object[]? StatusArgs;
        // One optional completion detail, kept separate from the primary status and its tone.
        public string?   StatusSupplementKey;
        public object[]? StatusSupplementArgs;
        public long      ScannedCount = -1;
        public object[]? PipeArgs;     // {count, source title, query} for Str_Pipe_Scope
        // Human-readable summary of what this tab last searched for, shown in the
        // results header so old tabs stay self-explanatory.
        public string QueryLabel    = string.Empty;

        // Results sort (mirrors the HTML report): 0 = as found, 1 = name,
        // 2 = location, 3 = size, 4 = modified, 5 = type, 6 = created,
        // 7 = dimensions, 8 = duration, 9 = artist, 10 = date taken.
        public int  SortIndex = 4;
        public bool SortAsc;

        // Counts the sorts, so a read that a newer one replaced stops (Results.cs ReadForSort).
        internal int SortRun;

        // Quick filter (Ctrl+F) narrowing the visible results by name/path.
        public string FilterText = string.Empty;

        // Which rows were selected when this tab was last switched away from, so activating it
        // again can put the selection back (Tabs.cs CaptureTab / RestoreTabSelection).
        //
        // PATHS, not SearchResult objects, because the rows are REBUILT: activating a tab re-binds
        // ResultsList.ItemsSource to this collection, and a browsing tab additionally re-lists its
        // folder from disk into a fresh set of SearchResult instances. Holding the old objects
        // would restore a selection of rows that are no longer in the list, which selects nothing.
        // A path still identifies the same file across both rebuilds.
        public List<string> SelectedPaths = [];

        // Where its list was scrolled to at that moment, null at the top (Controls/ListPlace.cs).
        internal Controls.ListPlace? Place;

        // Piped scope: when set, this tab searches THIS file list (a snapshot of another
        // tab's results) instead of walking RootPath. Picking a folder clears it.
        public List<string>? PipeFiles;
        public string PipeLabel = string.Empty;   // breadcrumb shown in the location row

        private string _title = title;
        public string Title
        {
            get => _title;
            set { _title = value; Notify(); }
        }

        private bool _isActive;
        public bool IsActive
        {
            get => _isActive;
            set { _isActive = value; Notify(); }
        }

        // True only for the ACTIVE tab of the FOCUSED pane, and only while two panes are open.
        // The focus ring has to continue around the active tab - the tab and the pane are one
        // surface, so a ring that stops at the tab strip reads as broken. Notifying, because it
        // is bound in the tab template and changes without the row being rebuilt (see the note
        // in CLAUDE.md about non-notifying bound properties on this model).
        private bool _paneFocused;
        public bool PaneFocused
        {
            get => _paneFocused;
            set { _paneFocused = value; Notify(); }
        }

        // Active tab of the pane that does NOT have focus. Its accent lip drops to the dimmed
        // TabEdgeBrush - two lips at full accent both claim to be the live pane. Not simply
        // !PaneFocused: with one pane open there is no focused/unfocused distinction to draw,
        // and the single pane's lip stays bright.
        private bool _paneDimmed;
        public bool PaneDimmed
        {
            get => _paneDimmed;
            set { _paneDimmed = value; Notify(); }
        }

        // True only while the 98SE tab band is visible. The tab template uses this to select
        // the classic face colors and crisp bevels without changing any modern theme.
        private bool _useRetroTabChrome;
        public bool UseRetroTabChrome
        {
            get => _useRetroTabChrome;
            set { _useRetroTabChrome = value; Notify(); }
        }

        // MDL2 glyph shown before the title, empty for a folder or search tab. Notifying,
        // because it is bound in the tab template (see the note in CLAUDE.md about
        // non-notifying bound properties on this model).
        private string _tabGlyph = string.Empty;
        public string TabGlyph
        {
            get => _tabGlyph;
            set { _tabGlyph = value; Notify(); }
        }

        // Sitting on the pane's right edge, which is the last visible tab only when the bounded
        // strip fills the available band and the overflow chevron is hidden. The tab's 1px right
        // border is a divider between tabs, so a tab on the edge drops it. UpdateTabBar sets this
        // on every add, close, drag-reorder and resize.
        private bool _isLast;
        public bool IsLast
        {
            get => _isLast;
            set { _isLast = value; Notify(); }
        }

        // Leftmost visible tab in the strip. The classic theme uses this to align the selected
        // tab's raised perimeter with the pane's inner bevel. Set beside IsLast on every add,
        // close, drag-reorder and resize.
        private bool _isFirst;
        public bool IsFirst
        {
            get => _isFirst;
            set { _isFirst = value; Notify(); }
        }

        // The visible tab just left of the active one (KillerPDF's BeforeActive). Its 1px right divider would sit
        // against the active tab's outline, and the active tab is the divider there, so this tab drops it. Never set
        // on 98SE, whose tabs are told apart by their bevels. UpdateTabBar sets it beside IsFirst.
        private bool _beforeActive;
        public bool BeforeActive
        {
            get => _beforeActive;
            set { if (_beforeActive != value) { _beforeActive = value; Notify(); } }
        }

        // In the strip right now, as opposed to behind the chevron. The strip caps the NUMBER of
        // tabs rather than letting them shrink without limit (Tabs.cs ApplyTabWindow), and a tab
        // outside the window collapses - UniformGrid ignores a collapsed child when it divides
        // the band, so the ones left still fill it edge to edge. True by default: a tab is in the
        // strip until something works out that it does not fit.
        private bool _isStripVisible = true;
        public bool IsStripVisible
        {
            get => _isStripVisible;
            set { _isStripVisible = value; Notify(); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Notify([CallerMemberName] string? name = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
    }
}
