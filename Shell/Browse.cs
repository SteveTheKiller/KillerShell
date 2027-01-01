using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Models;

namespace KillerShell.Shell
{
    // Browsing a folder. Partial of MainWindow.
    //
    // A browsed listing goes into the SAME collection a search fills (tab.Results), as
    // SearchResult entries with IsDirectory set on the folders. That is the point of the whole
    // design rather than a convenience: it means the three views, the sort, the quick filter,
    // marquee selection, drag and drop and every context-menu command work on browsed entries
    // with no second implementation, and it leaves room for a search to drop its hits into the
    // folder you are already looking at instead of a separate list.
    //
    // Listing runs off the UI thread and lands in one assignment. A folder with 50k entries is
    // not rare (a node_modules, a mail store, a photo dump), and enumerating that on the
    // dispatcher would freeze the window the same way unbounded result batches used to.
    public partial class MainWindow
    {
        /// <summary>
        /// Show <paramref name="folder"/>. Records history unless this IS a history move, which
        /// is what stops Back from pushing the place you just came from and trapping you.
        /// </summary>
        /// <param name="keepSelection">
        /// Carry whatever rows are selected when the listing lands across the refill, matched by
        /// path. Used by tab activation and watcher recovery. A move to a different folder
        /// has no use for it because none of the new rows can share a path with the old selection.
        /// </param>
        /// <param name="backgroundRefresh">Keep the current footer while refreshing the same folder.</param>
        private async Task NavigateTo(string folder, bool record = true, bool keepSelection = false,
                                      bool backgroundRefresh = false)
        {
            // Most callers start a navigation and move on (_ = NavigateTo(...)), so nothing ever
            // observes a fault. Without this, an exception partway through left the tab on its
            // placeholder with no folder and no message. Report it on the tab's status line.
            var tab = _active;
            await ReportListing(NavigateToCore(folder, record, keepSelection, backgroundRefresh), tab, folder);
        }

        private async Task ReportListing(Task listing, SearchTab tab, string folder)
        {
            try { await listing; }
            catch (OperationCanceledException) { }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine(ex);
                SetTabStatusKey(tab, "Str_Status_BadPath", folder);
            }
        }

        /// <summary>
        /// Lists a folder in a pane that is not the focused one. Focus is only borrowed for the first step, never
        /// across the wait, so a slow share cannot point the user's next command at the wrong pane.
        /// </summary>
        private Task ListInPane(FilePane pane, string folder, bool keepSelection = false)
        {
            var keep = Pane;
            if (ReferenceEquals(pane, keep)) return NavigateTo(folder, record: false, keepSelection);
            Task listing;
            FocusPaneQuiet(pane);   // Panes.cs
            try { listing = NavigateToCore(folder, record: false, keepSelection, backgroundRefresh: false, behind: true); }
            finally { FocusPaneQuiet(keep); }
            return ReportListing(listing, pane.Active, folder);
        }

        // The listing belongs to the pane it started in and lands there even when focus has moved on. `behind` says
        // that pane was never the focused one, so the footer, the watcher and the tree stay where they are.
        private async Task NavigateToCore(string folder, bool record, bool keepSelection,
                                          bool backgroundRefresh, bool behind = false)
        {
            if (string.IsNullOrWhiteSpace(folder)) return;

            // A sign-in can wait while another request navigates this same pane.
            var pane = Pane;
            var tab = _active;
            var current = pane.NavigationRequests.Begin(() => ReferenceEquals(tab, pane.Active)
                && (behind || ReferenceEquals(Pane, pane)), backgroundRefresh);

            // This PC is a listing, not a directory, so it skips the path checks entirely.
            bool thisPc = IsThisPc(folder);

            // An archive location is the SAME kind of thing: a listing that no directory backs.
            // It rides the This PC path rather than growing a second one - no GetFullPath (the
            // a virtual path's separator is not a filename character), no Directory.Exists, no
            // watcher, no tree reveal. What must exist is the archive FILE.
            bool archive = Services.ArchiveProvider.TrySplit(folder, out string arcPath, out string arcEntry);
            if (archive && (DemoMode ? !Services.DemoArchives.Contains(arcPath) : !File.Exists(arcPath)))
            {
                SetTabStatusKey(_active, "Str_Status_BadPath", arcPath);
                return;
            }

            // The Recycle Bin is another listing with no folder of its own (RecycleBinView.cs).
            bool bin = IsRecycleBin(folder);
            if (bin) Services.BinState.LookAgain();

            // So are the network and a computer on it, which is listed by its shares (NetworkView.cs).
            bool network = IsNetwork(folder);
            string? computer = Services.WindowsNetwork.ComputerOf(folder);
            if (computer != null) folder = computer;
            bool device = Services.DevicePath.Is(folder);   // a phone or a camera (DeviceView.cs)
            bool noFolder = thisPc || archive || bin || network || device || computer != null;

            if (!noFolder)
            {
                try { folder = Path.GetFullPath(folder); }
                catch { SetTabStatusKey(_active, "Str_Status_BadPath", folder); return; }

                // Demo mode browses a machine that is not on disk (DemoFileSystem.cs), so the
                // existence check is what would stop every fabricated folder from opening -
                // including a double-click on one in the listing or a click on one in the tree.
                // GetFullPath above still runs: it only needs the path to be syntactically legal,
                // which every fabricated path is.
                if (!DemoMode && !Directory.Exists(folder))
                {
                    // A share may only want an account. Asked when you go there, never for a refresh or a restored tab.
                    bool opens = record && await SignedInFor(folder);   // NetworkView.cs
                    if (!current()) return;
                    if (!opens) SetTabStatusKey(tab, "Str_Status_BadPath", folder);
                    if (!opens) return;
                }
            }

            bool quiet =backgroundRefresh && tab.IsBrowsing
                         && string.Equals(tab.CurrentFolder, folder, StringComparison.Ordinal)
                         && tab.StatusKey != "Str_Status_Listing";

            if (record && !string.Equals(tab.CurrentFolder, folder, StringComparison.OrdinalIgnoreCase))
            {
                // A new move truncates anything forward of here, the way every browser does it.
                if (tab.HistoryIndex < tab.History.Count - 1)
                    tab.History.RemoveRange(tab.HistoryIndex + 1, tab.History.Count - tab.HistoryIndex - 1);
                tab.History.Add(folder);
                tab.HistoryIndex = tab.History.Count - 1;
            }

            // Re-listing the folder already on screen (the folder changed on disk, a click back into
            // the pane, a view option) keeps the view where you left it.
            bool relisting = tab.IsBrowsing && tab == _active
                             && string.Equals(tab.CurrentFolder, folder, StringComparison.OrdinalIgnoreCase);

            // A results tab that opens a folder is a folder listing from here on, so the summary of
            // the search it used to show ("14 matches  name: invoice") goes with those results.
            if (!tab.IsBrowsing)
            {
                tab.StatsLabel = tab.QueryLabel = tab.ScannedLabel = string.Empty;
                if (tab == _active)
                {
                    Pane.StatsText.Text = Pane.QueryText.Text = string.Empty;
                    Pane.ScannedText.Visibility = Visibility.Collapsed;
                }
            }
            bool wasThisPc = tab.IsBrowsing && IsThisPc(tab.CurrentFolder);
            tab.CurrentFolder = folder;
            tab.IsBrowsing    = true;
            // This PC draws drive tiles in place of the pane's own view (ResultsView.cs), so the
            // panel and template swap on the way in and back on the way out.
            if (tab == _active && wasThisPc != thisPc) ApplyResultsViewToPane();
            // Every folder opens in its own remembered sort, Modified newest first until you pick
            // another one there (ResultsView.cs). ApplySort below puts it on the new rows.
            ApplyFolderSort(tab, folder);
            tab.Title         = PlaceTitle(folder) ?? (archive ? ArchiveTitle(arcPath, arcEntry) : FolderTitle(folder));   // TitleContext.cs

            // Cancel a listing still running for the folder we just left, or a slow network
            // share would land its results on top of the folder you moved to.
            if (!behind) StopWatching();
            pane.ListCts?.Cancel();
            pane.ListCts = new CancellationTokenSource();
            var ct = pane.ListCts.Token;
            SyncFolderSizes(pane);   // FolderSizing.cs: the scans of the folder we just left end here

            // The sentinel is never shown: the address row reads "This PC" the way Explorer's
            // does. It is what CaptureTab stores as the tab's search root too, which is not a
            // directory, so pressing Search here opens the folder picker instead of scanning.
            string shown = device ? Services.DevicePath.Shown(folder) : IsPlaceSentinel(folder) ? tab.Title : folder;
            Pane.RootPathBox.Text    = shown;
            Pane.ScopePathLabel.Text = shown;
            UpdateNavButtons();
            if (!quiet && !behind) SetTabStatusKey(tab, "Str_Status_Listing", shown);

            List<SearchResult> entries;
            bool listingFailed = false;
            string? archiveError = null;
            // Off the UI thread: reading capacity touches each volume, and a mapped share that
            // has gone away can take seconds to say so.
            if (thisPc)
            {
                try { entries = await Task.Run(ListDrives, ct); }
                catch (OperationCanceledException) { return; }
                entries.AddRange(DevicesInThisPc());   // DeviceView.cs
            }
            else if (device)
            {
                List<SearchResult>? found = null;
                try { found = await Task.Run(() => Devices.List(folder) is { } items ? DeviceRows(folder, items) : null, ct); }
                catch (OperationCanceledException) { return; }
                catch (IOException) { listingFailed = true; }
                if (found == null && !listingFailed)
                {
                    // Deleted, or the cable is out, so the tab shows the nearest place that is left.
                    if (ct.IsCancellationRequested || !ReferenceEquals(tab, pane.Active)) return;
                    await ListInPane(pane, ParentOf(folder)!);
                    if (record) SetTabStatusKey(tab, "Str_Status_BadPath", shown);
                    return;
                }
                entries = found ?? [];
            }
            else if (bin)
            {
                entries = [];
                // A demo never shows what somebody really deleted.
                try { if (!DemoMode) entries = await Task.Run(() => BinRows(Bin.List()), ct); }
                catch (OperationCanceledException) { return; }
                catch (IOException) { listingFailed = true; }
            }
            else if (network)
            {
                // The ones found before show at once, and the rest are added as they answer.
                var known = _computers.ToList();
                try { entries = await Task.Run(() => NetworkRows(known), ct); }
                catch (OperationCanceledException) { return; }
            }
            else if (computer != null)
            {
                var shares = await ListShares(computer, mayAsk: record);
                entries = shares ?? [];
                listingFailed = shares == null;
            }
            else if (archive && DemoMode)
                entries = ArchiveRows(arcPath, Services.DemoArchives.List(arcPath, arcEntry));
            else if (archive)
            {
                // Off the UI thread like an ordinary listing: reading a tar means walking the
                // whole file, and a big one on a slow disk would otherwise freeze the window.
                string capturedArc = arcPath, capturedEntry = arcEntry;
                try
                {
                    var listed = await Task.Run(() =>
                    {
                        var rows = Services.ArchiveProvider.List(capturedArc, capturedEntry, out string? err, ct);
                        return (rows, err);
                    }, ct);
                    archiveError = listed.err;
                    entries = ArchiveRows(capturedArc, listed.rows);
                }
                catch (OperationCanceledException) { return; }
            }
            else
            {
                try
                {
                    var listed = await Task.Run(() =>
                    {
                        var rows = ListFolder(folder, ct, out bool failed);
                        return (rows, failed);
                    }, ct);
                    entries = listed.rows;
                    listingFailed = listed.failed;
                }
                catch (OperationCanceledException) { return; }
            }

            if (ct.IsCancellationRequested || !ReferenceEquals(tab, pane.Active)) return;

            // Nothing below waits, so pointing the window at this pane and back is one step to everyone else.
            var focused = Pane;
            bool front = ReferenceEquals(pane, focused);
            FocusPaneQuiet(pane);   // Panes.cs
            try { FillListing(); }
            finally { FocusPaneQuiet(focused); }

            // Watch AFTER the listing lands, so the first events cannot arrive against a
            // collection that is still being filled (BrowseWatcher.cs). There is no directory
            // behind This PC to watch, so the previous folder's watcher is simply dropped.
            // Nothing to watch behind a fabricated folder either - and pointing the watcher at a
            // REAL folder while the listing shows invented rows is worse than not watching: the
            // first event has ApplyWatchChanges reconcile the list against the disk, which deletes
            // every fabricated row on screen (BrowseWatcher.cs).
            // Nothing to watch inside an archive either - the entries are not files on disk, and
            // pointing the watcher at the archive's own folder would have a save two folders
            // away reconcile the listing against the disk and delete every row on screen.
            // The focused pane's folder is the watched one, whichever listing lands last.
            if (front && (noFolder || DemoMode)) StopWatching();
            else if (front) StartWatching(folder);

            if (network)
            {
                FindComputers();   // NetworkView.cs
                ShowNetworkStatus(tab);
            }
            else if (archiveError != null) SetTabStatusKey(tab, "Str_Status_ArchiveFailed", archiveError);
            else if (listingFailed) SetTabStatusKey(tab, "Str_Status_BadPath", shown);
            // A locked phone is there, and shows nothing until it's unlocked.
            else if (device && entries.Count == 0 && !Services.DevicePath.IsItem(folder)) SetTabStatusKey(tab, "Str_Device_Locked");
            else
            {
                SetTabStatusKey(tab, "Str_Status_Listed", entries.Count.ToString("N0"));
                if (front && quiet && pane.ResultsList.SelectedItems.Count == 1
                          && pane.ResultsList.SelectedItem is SearchResult selected)
                    SetFooterStatus(selected.ShownPath);
                else if (front && quiet && pane.ResultsList.SelectedItems.Count > 1)
                    SetFooterStatus(string.Format(Loc("Str_Status_Selected"),
                        pane.ResultsList.SelectedItems.Count.ToString("N0")));
            }
            UpdateTabBar();

            UpdateFavoriteStar();   // Bookmarks.cs - a new folder changes what the star means
            UpdateRecentsButton();   // Recents.cs - the chevron is browse-only

            // Recorded AFTER the listing succeeded, not before: a path that turned out to be
            // unreadable is not somewhere you were, and putting it in the list would hand you a
            // row that fails every time you pick it.
            // Archive locations are deliberately NOT recorded: the recents menu drops any row
            // that fails Directory.Exists, so every one of them would be filtered out on the
            // next open anyway - a list entry that can never appear is worse than none.
            // A computer is left out for the same reason.
            if (!behind && !noFolder && !listingFailed) RecordRecent(folder);   // Recents.cs

            // Point the tree at where we landed, whichever route got us here - the tree's own
            // selection handler is what called this in the first place when it was the route,
            // and RevealInTree guards that case (FolderTree.cs). Not awaited: expanding the
            // chain can touch a slow drive and the listing is already on screen.
            // The tree is rooted AT the drives, so This PC is above everything it can show and
            // there is nothing to reveal.
            // The tree shows directories, and nothing inside an archive is one.
            // A re-list of the folder already on screen is not a move: the tree already shows it,
            // and revealing it again scrolled the tree back to it while you were scrolled away.
            if (front && !noFolder && !relisting) _ = RevealInTree(folder);
            return;

            void FillListing()
            {
                // The rows selected RIGHT NOW, read one statement before they are destroyed.
                //
                // The refill below is what breaks a selection: Clear() drops every SearchResult the
                // list is holding and the folder is re-listed into brand new instances, so the objects
                // the ListBox had selected are not in the collection any more. That is why the silent
                // refresh a browsing tab gets on activation emptied the selection of a tab that was
                // ALREADY on screen - clicking the other pane and clicking back re-activates the same
                // tab, which refreshes it, which wiped the row that was selected and blanked the
                // details strip with it.
                //
                // Captured HERE, and NOT before the listing task was awaited, which is the trap. A
                // pane takes focus on PreviewMouseDown (FilePane's ctor), so the whole activation -
                // and this navigation with it - starts BEFORE the click reaches the row underneath and
                // changes the selection. A snapshot taken back there is the selection the user just
                // clicked AWAY from, and re-applying it after the refill would undo their click. Read
                // at the last possible instant it is whatever is genuinely selected when the listing
                // lands: a plain refocus keeps the rows it had, a click on a row keeps that row.
                var keptPaths = keepSelection ? LiveSelectedPaths(pane, tab) : null;   // Tabs.cs

                // The strip must not blink through the refill either. Clearing the collection raises
                // SelectionChanged with nothing selected, and the details pane keys off exactly that
                // (DetailsPane.cs, forwarded by FilePane.xaml.cs) - so without the flag it would
                // collapse to its empty state and grow straight back a moment later, for a selection
                // that never actually went away. Same flag and the same reason as RestoreTabSelection
                // (Tabs.cs); ApplySelectionByPath below repaints the strip ONCE at the end.
                //
                // Only while a selection is being carried. Every other navigation goes through
                // untouched, selection changes and all - a move to a new folder SHOULD blank the strip.
                bool keeping = keptPaths != null;
                // Read the place before the refill and put it back after, or the refill ends up at the
                // top or wherever the restored selection pulls it. Another folder starts at the top,
                // which the list doesn't do by itself: it stays as far down as the last folder was.
                var place = Controls.ListPlace.Of(pane.ResultsList);
                // Before the refill, so the sizes known already are there to sort by. The folder that was on screen keeps
                // its sizes where nothing changed, and one you go to is read again (FolderSizing.cs).
                SyncFolderSizes(pane)?.Ask(entries, again: !relisting);
                if (keeping) _restoringSelection = true;
                tab.NeedsListing = false;
                try
                {
                    tab.Results.Refill(entries, () =>
                    {
                        ApplySort(tab);       // Results.cs - folders-first is added there while browsing
                        ApplyFilter(tab);
                    });
                }
                finally { if (keeping) _restoringSelection = false; }

                // ...and the carried rows go back on, matched by path (Tabs.cs). AFTER the sort and
                // the filter, never between them and the refill: both re-shape the collection view the
                // list is bound to, and a selection applied first would be re-evaluated underneath it.
                if (keptPaths != null && keptPaths.Count > 0) ApplySelectionByPath(pane, tab, keptPaths);
                // Done before anyone scrolls to a row of the new folder, which it would undo.
                if (relisting) place?.PutBack(pane.ResultsList);
                else
                {
                    tab.Place = null;
                    if (place != null) Controls.ListPlace.ToTop(pane.ResultsList);
                }

                pane.ResultsHeader.Text = string.Format(Loc("Str_Lbl_ResultsCount"), tab.Results.Count);
                UpdateLocationColumn();  // ViewOptions.cs - browsing needs no per-row folder
            }
        }

        // ── Archives as folders ──────────────────────────────────
        /// <summary>Tab title inside an archive: the entry folder if there is one, otherwise
        /// the archive's own file name, so a tab never reads as a bare "zip".</summary>
        private static string ArchiveTitle(string archivePath, string entryPath)
        {
            if (entryPath.Length == 0) return Path.GetFileName(archivePath);
            int slash = entryPath.LastIndexOf('/');
            return slash < 0 ? entryPath : entryPath[(slash + 1)..];
        }

        /// <summary>
        /// Archive entries as listing rows. FilePath is the VIRTUAL path, so every existing
        /// row behavior keeps working unchanged - double-click routes back through
        /// ActivateEntry, the details pane and the icon lookup read the extension off the end
        /// of it, and sorting sees ordinary names and sizes.
        /// </summary>
        private static List<SearchResult> ArchiveRows(string archivePath, List<Services.ArchiveEntryInfo> entries)
        {
            var rows = new List<SearchResult>(entries.Count);
            int seq = 0;
            foreach (var e in entries)
            {
                rows.Add(new SearchResult
                {
                    FilePath    = Services.ArchiveProvider.Combine(archivePath, e.EntryPath),
                    FileName    = e.Name,
                    Directory   = archivePath,
                    IsDirectory = e.IsDirectory,
                    SizeBytes   = e.Size,
                    Modified    = e.Modified,
                    Seq         = seq++,
                });
            }
            return rows;
        }

        // ── This PC ──────────────────────────────────────────────
        // The top of the browse hierarchy: Up from a drive root lands here instead of stopping
        // dead, and it lists the drives the way Explorer's This PC does.
        //
        // It is a LISTING, not a folder - no path on disk contains C:\ and D:\ - so it travels
        // as a sentinel that cannot collide with a real path (':' is illegal in a Windows path
        // except after the drive letter). Everything downstream that needs a genuine directory
        // is gated either on IsThisPc or on Directory.Exists, which it already was: the search
        // root falls back to the folder picker, TargetFolder() returns null so paste and
        // new-folder stay disabled, and the watcher and tree reveal are skipped above. That is
        // what keeps This PC browse-only without a second code path for it.
        internal const string ThisPc = ":ThisPC:";

        internal static bool IsThisPc(string? path) => string.Equals(path, ThisPc, StringComparison.Ordinal);

        // The Recycle Bin: a sentinel like This PC, listed by RecycleBinView.cs. Dropping files on
        // its saved place or its listing recycles them.
        internal const string RecycleBin = ":RecycleBin:";

        internal static bool IsRecycleBin(string? path) => string.Equals(path, RecycleBin, StringComparison.Ordinal);

        /// <summary>A saved place that is not a folder on disk.</summary>
        internal static bool IsPlaceSentinel(string? path) => IsThisPc(path) || IsRecycleBin(path) || IsNetwork(path) || Services.DevicePath.Is(path);

        /// <summary>
        /// The drives, as browse entries, each with its capacity and free space for the This PC
        /// tiles. Run off the UI thread: the space query touches each volume.
        /// </summary>
        internal static List<SearchResult> ListDrives()
        {
            var list = new List<SearchResult>();
            int seq = 0;

            // The fabricated volumes, so This PC agrees with the tree's roots (DemoFileSystem.cs).
            if (DemoMode)
            {
                foreach (var root in Services.DemoFs.Drives)
                {
                    var (total, free) = Services.DemoFs.DriveSpace(root);
                    list.Add(new SearchResult
                    {
                        FilePath    = root,
                        FileName    = Services.DemoFs.DriveLabel(root),
                        Directory   = string.Empty,
                        IsDirectory = true,
                        SizeBytes   = 0,
                        Modified    = default,
                        Seq         = seq++,
                        // Invented capacities, so a capture shows the bars the real listing has.
                        DriveTotalBytes = total,
                        DriveFreeBytes  = free,
                    });
                }
                return list;
            }

            DriveInfo[] drives;
            try { drives = DriveInfo.GetDrives(); }
            catch (IOException) { return list; }
            catch (UnauthorizedAccessException) { return list; }

            foreach (var d in drives)
            {
                string root;
                try { root = d.RootDirectory.FullName; }
                catch { continue; }

                // A drive that is not ready (empty optical, card reader, dead share) throws here;
                // it still lists, just without a bar.
                long total = 0, free = 0;
                try
                {
                    if (d.IsReady) { total = d.TotalSize; free = d.AvailableFreeSpace; }
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }

                list.Add(new SearchResult
                {
                    FilePath    = root,
                    // Same "Local Disk (C:)" label the tree uses, from the one place that
                    // builds it (FolderTree.cs), so the two cannot drift.
                    FileName    = FolderNode.DriveLabel(d),
                    Directory   = string.Empty,
                    IsDirectory = true,
                    // Left at 0 like a folder: the space goes on the tile's bar instead.
                    SizeBytes   = 0,
                    Modified    = default,
                    Seq         = seq++,
                    DriveTotalBytes = total,
                    DriveFreeBytes  = free,
                });
            }

            // Over a remote desktop, the drives of the PC it comes from, after this PC's own and named for it.
            // Their space is a trip across the connection, so they list without a bar.
            foreach (var (path, name) in Services.RemoteHostDrives.Read(Services.LocaleManager.Loc("Str_Tree_HostDrive")))
                list.Add(new SearchResult
                {
                    FilePath    = path,
                    FileName    = name,
                    Directory   = string.Empty,
                    IsDirectory = true,
                    SizeBytes   = 0,
                    Modified    = default,
                    Seq         = seq++,
                });

            return list;
        }

        // Everything in one pass, each entry stat'd once. Enumerating the FileSystemInfo rather
        // than the path string means Windows hands back size and timestamp with the entry, so the
        // sort keys cost nothing extra - the same trick worth doing in the search engine.
        internal static List<SearchResult> ListFolder(string folder, CancellationToken ct, out bool failed)
        {
            failed = false;
            var list = new List<SearchResult>();
            int seq = 0;

            // Demo mode lists the fabricated machine (DemoFileSystem.cs). Every field the real
            // pass below sets is set here too, and set the same way, because the sort keys, the
            // details columns and the icon view all read them - a row that skipped SizeBytes or
            // Seq would sort and draw differently from its neighbors for no visible reason.
            if (DemoMode)
            {
                foreach (var e in Services.DemoFs.Children(folder))
                {
                    // Demo entries have no Windows attributes, but dot-name behavior must be
                    // identical to a real folder so screenshots exercise the actual switch.
                    if (!ShowHidden && e.Name.StartsWith(".", StringComparison.Ordinal)) continue;
                    list.Add(new SearchResult
                    {
                        FilePath    = Path.Combine(folder, e.Name),
                        FileName    = e.Name,
                        Directory   = folder,
                        IsDirectory = e.IsDir,
                        SizeBytes   = e.IsDir ? 0 : e.Size,
                        Modified    = e.Modified,
                        Created     = e.Created,
                        Seq         = seq++,
                    });
                }
                return list;
            }

            try
            {
                // ONE interleaved pass, not directories-then-files.
                //
                // Enumerating them separately baked folders-first into the listing itself, which
                // left the folders-on-top toggle with nothing to do: under the default "as found"
                // sort the view carries no SortDescription at all, so switching the option off
                // just fell back to the underlying collection order - which was already grouped.
                // The toggle looked dead because the grouping was never the sort's doing.
                //
                // Discovery order is genuinely mixed now (NTFS hands these back alphabetically),
                // so "as found" means what it says and folders-first is purely a view concern.
                foreach (var e in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    if (ct.IsCancellationRequested) return list;

                    // One Attributes read, reused: each call is a stat on some providers.
                    FileAttributes a;
                    try { a = e.Attributes; } catch { continue; }   // vanished mid-enumeration

                    if (ShouldHideListingEntry(e.Name, a)) continue;   // ViewOptions.cs

                    bool isDir = (a & FileAttributes.Directory) != 0;
                    list.Add(new SearchResult
                    {
                        FilePath    = e.FullName,
                        FileName    = e.Name,
                        Directory   = folder,
                        IsDirectory = isDir,
                        SizeBytes   = isDir ? 0 : SafeLength((FileInfo)e),
                        Modified    = SafeWriteTime(e),
                        Created     = SafeCreateTime(e),
                        Seq         = seq++,
                    });
                }
            }
            catch (UnauthorizedAccessException) { failed = true; }
            catch (IOException) { failed = true; }

            if (list.Count > 0 && Services.CloudFiles.Read(folder) is { Count: > 0 } marks)
                foreach (var row in list)
                    if (marks.TryGetValue(row.FileName, out var mark)) row.Cloud = mark;
            return list;
        }

        // A file can vanish or refuse a stat between being enumerated and being read. Neither is
        // worth losing the whole listing over.
        private static DateTime SafeWriteTime(FileSystemInfo i)
        {
            try { return i.LastWriteTime; } catch { return default; }
        }

        // Already in hand: the enumeration's find data carries the creation time, so this is
        // not a second stat.
        private static DateTime SafeCreateTime(FileSystemInfo i)
        {
            try { return i.CreationTime; } catch { return default; }
        }

        private static long SafeLength(FileInfo f)
        {
            try { return f.Length; } catch { return 0; }
        }

        private static string FolderTitle(string folder)
        {
            string name = Path.GetFileName(folder.TrimEnd(Path.DirectorySeparatorChar));
            return name.Length > 0 ? name : folder;   // a drive root has no name component
        }

        // ── History ──────────────────────────────────────────────
        internal async void NavBack_Click(object sender, RoutedEventArgs e)
        {
            var t = _active;
            if (t.HistoryIndex <= 0) return;
            t.HistoryIndex--;
            await NavigateTo(t.History[t.HistoryIndex], record: false);
        }

        internal async void NavForward_Click(object sender, RoutedEventArgs e)
        {
            var t = _active;
            if (t.HistoryIndex >= t.History.Count - 1) return;
            t.HistoryIndex++;
            await NavigateTo(t.History[t.HistoryIndex], record: false);
        }

        internal async void NavUp_Click(object sender, RoutedEventArgs e)
        {
            string? parent = ParentOf(_active.CurrentFolder);
            if (parent != null) await NavigateTo(parent);
        }

        // Null only at the very top: a drive root's parent is This PC, and This PC has none.
        //
        // The path goes to GetParent AS IS. Trimming the trailing separator first turned "C:\"
        // into "C:", which Windows reads as a DRIVE-RELATIVE path and resolves against whatever
        // that drive's current directory happens to be - so Up from C:\ jumped to a folder near
        // the process's working directory instead of going up. Untrimmed, GetParent("C:\")
        // returns null, which is exactly the drive-root signal wanted here. Nothing else can
        // arrive with a trailing separator: NavigateTo runs every path through GetFullPath,
        // which only leaves one on a drive root.
        internal static string? ParentOf(string folder)
        {
            if (string.IsNullOrEmpty(folder)) return null;
            if (Services.DevicePath.Is(folder)) return Services.DevicePath.ParentOf(folder) ?? ThisPc;
            if (IsPlaceSentinel(folder)) return null;
            if (Services.WindowsNetwork.ComputerOf(folder) != null) return NetworkPlace;
            if (Services.WindowsNetwork.ShareOf(folder) is { } share && string.Equals(share, folder.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase))
                return share.Substring(0, share.LastIndexOf('\\'));   // the computer

            // Inside an archive, Up walks the entry path first and then steps OUT of the
            // archive into the folder holding it, so climbing never dead-ends at the archive
            // root (Services/ArchiveProvider.cs).
            if (Services.ArchiveProvider.TrySplit(folder, out string arc, out string entry))
            {
                if (entry.Length > 0) return Services.ArchiveProvider.Parent(folder);
                folder = arc;   // at the archive root: up means the archive FILE's own folder
            }

            try
            {
                var parent = System.IO.Directory.GetParent(folder);
                return parent?.FullName ?? ThisPc;
            }
            catch { return null; }
        }

        private void UpdateNavButtons()
        {
            var t = _active;
            Pane.NavBackBtn.IsEnabled    = t.HistoryIndex > 0;
            Pane.NavForwardBtn.IsEnabled = t.HistoryIndex < t.History.Count - 1;
            Pane.NavUpBtn.IsEnabled      = ParentOf(t.CurrentFolder) != null;
        }

        /// <summary>Enter a folder, or open a file. What a double-click means in browse mode.</summary>
        internal async void ActivateEntry(SearchResult r)
        {
            if (r.Binned != null) return;   // nothing in the Recycle Bin opens before it is restored
            if (r.IsDirectory) { await NavigateTo(r.FilePath); return; }
            if (Services.DevicePath.Is(r.FilePath)) { await OpenFromDevice(r); return; }   // DeviceView.cs

            // A zip or a tarball is a place, not a document: entering it is what a file browser
            // is for, and launching it would hand the job to whatever else is installed. Only
            // formats this build can actually read enter - a .rar still launches, because
            // WinRAR opening it is more useful than an error (Services/ArchiveProvider.cs).
            if (Services.ArchiveProvider.IsReadable(r.FilePath)
                && (DemoMode ? Services.DemoArchives.Contains(r.FilePath) : File.Exists(r.FilePath)))
            {
                await NavigateTo(r.FilePath);
                return;
            }

            // Inside an archive there is nothing on disk to launch, so the entry is extracted
            // to a temp copy first and THAT is opened. The copy is deliberately a copy: edits
            // to it do not travel back into the archive, which is honest about what read-only
            // browsing can promise.
            if (Services.ArchiveProvider.TrySplit(r.FilePath, out string arc, out string entry) && entry.Length > 0)
            {
                if (DemoMode)
                {
                    if (Services.DemoArchives.TextFor(r.FilePath) != null) OpenForEditing(r.FilePath);
                    else SetTabStatusKey(_active, "Str_Status_BadPath", r.FilePath);
                    return;
                }
                SetTabStatusKey(_active, "Str_Status_Extracting", r.FileName);
                var tab = _active;

                // A block lambda returning the tuple, NOT an expression one: the out-parameter
                // has to be captured to report WHY an extraction failed, and an expression
                // lambda mixing a pattern with a null branch leaves Task.Run's return type to
                // inference, which is exactly where a nullability warning would come from.
                var (temp, error) = await Task.Run(() =>
                {
                    string? p = Services.ArchiveProvider.ExtractToTemp(arc, entry, out string? err);
                    return (Path: p, Error: err);
                });

                if (temp == null)
                {
                    SetTabStatusKey(tab, "Str_Status_ExtractFailed", error != null ? LocReason(error) : r.FileName);
                    return;
                }
                SetTabStatus(tab, string.Empty);
                ReportShellOpen(tab, OpenAssociatedPath(temp));
                return;
            }

            if (File.Exists(r.FilePath))
                ReportShellOpen(_active, OpenAssociatedPath(r.FilePath));
        }
    }
}
