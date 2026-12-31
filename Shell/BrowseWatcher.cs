using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Threading;
using KillerShell.Models;

namespace KillerShell.Shell
{
    // Keeps a browsed folder live. Partial of MainWindow.
    //
    // Search results are a snapshot by nature and get away with going stale. A browsed folder
    // cannot: delete a file in another window and it has to disappear here too, or the listing is
    // lying about the disk.
    //
    // Only the ACTIVE tab is watched. Watching every background tab would mean a handle and a
    // buffer per tab for folders nobody is looking at; instead the watcher follows the active tab
    // and a tab being switched to gets a silent refresh on arrival, which covers anything that
    // changed while it was in the background.
    //
    // Events are debounced rather than applied as they arrive. A single file copy raises several
    // events, and copying a folder of ten thousand raises tens of thousands - applying each one
    // to a sorted, filtered collection view would be the quadratic-insert problem all over again.
    // Below a threshold the pending changes are applied incrementally; above it, relisting the
    // whole folder once is both cheaper and simpler to get right.
    public partial class MainWindow
    {
        private FileSystemWatcher? _watcher;
        private DispatcherTimer?   _watchDebounce;

        private readonly HashSet<string> _touched = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<(string OldPath, string NewPath)> _renamedPairs = [];
        private bool _watchOverflow;

        // Past this many distinct paths in one burst, relist instead of patching entry by entry.
        private const int RelistThreshold = 200;

        private void StartWatching(string folder)
        {
            StopWatching();

            try
            {
                _watcher = new FileSystemWatcher(folder)
                {
                    // Size and LastWrite so an in-place edit refreshes the columns, not just
                    // creates and deletes. Attributes matters to the show-hidden filter: an
                    // existing item can enter or leave the listing without changing its name.
                    NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                                 | NotifyFilters.LastWrite | NotifyFilters.Size
                                 | NotifyFilters.Attributes,
                    IncludeSubdirectories = false,
                };

                _watcher.Created += OnFsEvent;
                _watcher.Deleted += OnFsEvent;
                _watcher.Changed += OnFsEvent;
                _watcher.Renamed += OnFsRenamed;
                _watcher.Error   += OnFsError;

                _watcher.EnableRaisingEvents = true;
                HoldWatchedDrives();   // Drives.cs: so the watch never stops an eject
            }
            catch
            {
                // No watch is possible on some paths - a CD, a locked-down share, a path that
                // vanished between listing and watching. The listing still stands; it just will
                // not update itself.
                StopWatching();
            }
        }

        private void StopWatching()
        {
            _watchDebounce?.Stop();
            _touched.Clear();
            _renamedPairs.Clear();
            _watchOverflow = false;
            if (_watcher == null) return;
            try
            {
                _watcher.EnableRaisingEvents = false;
                _watcher.Created -= OnFsEvent;
                _watcher.Deleted -= OnFsEvent;
                _watcher.Changed -= OnFsEvent;
                _watcher.Renamed -= OnFsRenamed;
                _watcher.Error   -= OnFsError;
                _watcher.Dispose();
            }
            catch { /* already gone */ }
            _watcher = null;
        }

        // These arrive on a threadpool thread, so nothing here touches the collection directly.
        private void OnFsEvent(object sender, FileSystemEventArgs e) => QueueChange(sender, e.FullPath);

        private void OnFsRenamed(object sender, RenamedEventArgs e)
        {
            string oldPath = e.OldFullPath, newPath = e.FullPath;
            Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(sender, _watcher)) return;
                _renamedPairs.Add((oldPath, newPath));
                _touched.Add(oldPath);
                _touched.Add(newPath);

                _watchDebounce ??= CreateDebounceTimer();
                _watchDebounce.Stop();
                _watchDebounce.Start();
            }, DispatcherPriority.Background);
        }

        // Recover a lost batch by relisting. A provider that cannot monitor changes must
        // stop instead: recreating its watcher would repeat the same failure indefinitely.
        //
        // Deleting the watched folder ITSELF also lands here. Windows ends the watch with
        // Access Denied and raises no Deleted event for it, on local disks and SMB shares alike,
        // so treating every error as a provider failure left the listing standing in a folder
        // that was gone and the tree still showing it. Once the handle is closed the folder is
        // checked, and a missing one goes through the flush, which walks up to the nearest
        // surviving parent and refreshes the tree there.
        private void OnFsError(object sender, ErrorEventArgs e)
        {
            if (e.GetException() is InternalBufferOverflowException)
                QueueChange(sender, string.Empty, overflow: true);
            else
                Dispatcher.InvokeAsync(() =>
                {
                    if (!ReferenceEquals(sender, _watcher)) return;
                    string? folder = _active?.IsBrowsing == true ? _active.CurrentFolder : null;
                    StopWatching();
                    if (!string.IsNullOrEmpty(folder) && !Directory.Exists(folder)) FlushWatchChanges();
                }, DispatcherPriority.Background);
        }

        private void QueueChange(object sender, string path, bool overflow = false)
        {
            Dispatcher.InvokeAsync(() =>
            {
                if (!ReferenceEquals(sender, _watcher)) return;
                if (overflow) _watchOverflow = true;
                if (path.Length > 0) _touched.Add(path);

                _watchDebounce ??= CreateDebounceTimer();
                _watchDebounce.Stop();
                _watchDebounce.Start();
            }, DispatcherPriority.Background);
        }

        private DispatcherTimer CreateDebounceTimer()
        {
            // Long enough to swallow the several events a single save produces, short enough that
            // a change you made yourself feels immediate.
            var t = new DispatcherTimer(DispatcherPriority.Background)
                { Interval = TimeSpan.FromMilliseconds(400) };
            t.Tick += (_, _) => { t.Stop(); FlushWatchChanges(); };
            return t;
        }

        /// <summary>
        /// The closest parent of a vanished folder that still exists. When the whole drive or
        /// share is gone, every parent fails, and the walk ends at This PC, which is not a
        /// directory and never "exists" on disk.
        /// </summary>
        internal static string? NearestSurvivingAncestor(string folder, Func<string, bool> exists)
        {
            string? up = folder;
            while (up != null && !IsPlaceSentinel(up) && !exists(up)) up = ParentOf(up);
            return IsNetwork(up) ? ThisPc : up;   // a computer that is gone has nothing to offer there either
        }

        private async void FlushWatchChanges()
        {
            var tab = _active;
            if (tab == null || !tab.IsBrowsing) { _touched.Clear(); _watchOverflow = false; return; }

            string folder = tab.CurrentFolder;

            // The folder we are standing in was itself deleted or renamed. Walk up to the nearest
            // parent that still exists rather than sitting on a listing of nothing.
            if (!Directory.Exists(folder))
            {
                _touched.Clear();
                _renamedPairs.Clear();
                _watchOverflow = false;
                string? up = NearestSurvivingAncestor(folder, Directory.Exists);
                if (up != null)
                {
                    await NavigateTo(up);
                    // The surviving ancestor, not the folder that went away: refreshing a node
                    // that no longer exists does nothing, and it is the PARENT that is still
                    // showing the dead child (FolderTree.cs).
                    _ = RefreshTreeBranch(up);
                }
                return;
            }

            bool relist = _watchOverflow || _touched.Count > RelistThreshold;
            var paths = _touched.ToList();
            var pairs = _renamedPairs.ToList();
            _touched.Clear();
            _renamedPairs.Clear();
            _watchOverflow = false;

            // The tree is a second view of these same folders, and this watcher is the only thing
            // that hears about changes made anywhere other than this app's own file commands -
            // the terminal, another application, an installer. RefreshAfterFileOp covers the
            // commands; nothing covered the rest, so the tree kept the children it read when the
            // branch was first expanded. Not awaited: the listing below is what the user is
            // looking at, and a slow drive must not hold it up.
            _ = RefreshTreeBranch(folder);   // FolderTree.cs

            if (relist)
            {
                await NavigateTo(folder, record: false, keepSelection: true, backgroundRefresh: true);
                return;
            }

            ApplyWatchChanges(tab, paths, pairs);
        }

        // One pass per changed path. Each is classified by what is on disk NOW rather than by
        // which event fired, because the events are already stale by the time the debounce
        // expires: a create followed by a delete should end as "not there", whichever order the
        // notifications happened to arrive in.
        private void ApplyWatchChanges(SearchTab tab, List<string> paths, List<(string OldPath, string NewPath)> pairs)
        {
            var byPath = new Dictionary<string, SearchResult>(StringComparer.OrdinalIgnoreCase);
            foreach (var r in tab.Results) byPath[r.FilePath] = r;

            int nextSeq = tab.Results.Count == 0 ? 0 : tab.Results.Max(r => r.Seq) + 1;
            bool changed = false;
            bool selectionChanged = false;
            bool renamedInPlace = false;

            // Renames first, and IN PLACE: the generic create/delete loop below would otherwise
            // see the old path vanish and the new path appear and treat that as an unrelated
            // remove-then-add, which drops the row's object identity - exactly what selection and
            // the details-pane preview are keyed on (2026-08-03: renaming the selected file
            // showed a different, wrong thumbnail). Mutating the SAME object keeps the container,
            // the selection and the preview all pointed at the one row that actually changed.
            foreach (var (oldPath, newPath) in pairs)
            {
                string? parent = Path.GetDirectoryName(newPath);
                if (!string.Equals(parent, tab.CurrentFolder, StringComparison.OrdinalIgnoreCase)) continue;
                if (!File.Exists(newPath) && !Directory.Exists(newPath)) continue;

                // If the old row was filtered out, leave the new path for the generic pass: it
                // will either add a newly-visible name or reject a still-hidden one. If the row
                // exists and the new name/attributes are filtered, remove it here instead of
                // mutating the visible row into a dot/hidden/system entry.
                if (!byPath.TryGetValue(oldPath, out var existing)) continue;

                bool wasSelected = ReferenceEquals(Pane.ResultsList?.SelectedItem, existing);

                if (ShouldHideListingPath(newPath))
                {
                    tab.Results.Remove(existing);
                    changed = true;
                    if (wasSelected) selectionChanged = true;

                    paths.Remove(oldPath);
                    paths.Remove(newPath);
                    byPath.Remove(oldPath);
                    continue;
                }

                existing.ApplyRename(newPath, Path.GetFileName(newPath));
                if (existing.IsDirectory) Pane.Sizing?.Touched(existing);   // a scan of the old name finds nothing
                changed = true;
                renamedInPlace = true;
                if (wasSelected) selectionChanged = true;

                paths.Remove(oldPath);
                paths.Remove(newPath);
                byPath.Remove(oldPath);
                byPath[newPath] = existing;
            }

            // Keeping a synced file, freeing its space or sending it changes only its mark.
            bool synced = paths.Count > 0 && Services.CloudFiles.IsSynced(tab.CurrentFolder);

            foreach (var path in paths)
            {
                // Only entries directly in this folder. A watcher is not recursive, but a rename
                // of the folder itself reports paths that are not children of it.
                string? parent = Path.GetDirectoryName(path);
                if (!string.Equals(parent, tab.CurrentFolder, StringComparison.OrdinalIgnoreCase))
                    continue;

                bool isDir  = Directory.Exists(path);
                bool isFile = File.Exists(path);
                byPath.TryGetValue(path, out var existing);

                if (!isDir && !isFile)
                {
                    if (existing != null) { tab.Results.Remove(existing); changed = true; }
                    continue;
                }

                // Hidden, system and dot-prefixed entries leave only while the switch is off.
                // The same predicate is used by the full listing, so watcher activity cannot
                // silently undo what the toolbar says should be visible.
                if (ShouldHideListingPath(path))
                {
                    if (existing != null) { tab.Results.Remove(existing); changed = true; }
                    continue;
                }

                if (existing == null)
                {
                    var entry = MakeEntry(path, tab.CurrentFolder, isDir, nextSeq++);
                    if (entry != null)
                    {
                        if (synced) entry.Cloud = Services.CloudFiles.ReadOne(path);
                        tab.Results.Add(entry);
                        if (isDir) Pane.Sizing?.Ask([entry]);   // FolderSizing.cs
                        changed = true;
                    }
                    continue;
                }

                if (synced)
                {
                    var mark = Services.CloudFiles.ReadOne(path);
                    if (mark != existing.Cloud)
                    {
                        existing.Cloud = mark;
                        if (ReferenceEquals(Pane.ResultsList?.SelectedItem, existing)) selectionChanged = true;
                    }
                }

                // Already listed: refresh the columns that can move under us. Size and date are
                // plain properties with no change notification, so the row is replaced rather
                // than mutated - cheaper than making every column notifying for this one case.
                if (isDir) FolderTouched(Pane, existing);   // FolderSizing.cs: something was put in it or taken out
                else
                {
                    var fresh = MakeEntry(path, tab.CurrentFolder, false, existing.Seq);
                    if (fresh != null && (fresh.SizeBytes != existing.SizeBytes ||
                                          fresh.Modified  != existing.Modified))
                    {
                        fresh.Cloud = existing.Cloud;
                        // Replacing drops the row from the list's selection, so a selected file
                        // that grew is selected again (RowReplace.cs). Only for the tab on screen:
                        // the list's selection belongs to it, not to a tab in the background.
                        var list = ReferenceEquals(tab, _active) ? Pane.ResultsList : null;
                        bool hadFocus = list?.ItemContainerGenerator.ContainerFromItem(existing)
                            is System.Windows.UIElement { IsKeyboardFocusWithin: true };
                        if (RowReplace.Replace(tab.Results, list?.SelectedItems, existing, fresh))
                        {
                            changed = true;
                            // The keyboard caret was on the old row: put it on the fresh one.
                            if (hadFocus) list!.Dispatcher.BeginInvoke(new Action(() =>
                            {
                                if (list.ItemContainerGenerator.ContainerFromItem(fresh) is System.Windows.UIElement row) row.Focus();
                            }), System.Windows.Threading.DispatcherPriority.Loaded);
                        }
                    }
                }
            }

            if (changed)
                Pane.ResultsHeader.Text = string.Format(Loc("Str_Lbl_ResultsCount"), tab.Results.Count);

            // A rename has to re-sort; nothing else here does. The view carries SortDescriptions
            // (ApplySort, Results.cs), so an item ADDED or REPLACED is inserted in the right place
            // on its own - but a rename deliberately mutates the existing row in place to keep its
            // object identity, and a collection view does not reorder for a property change. The
            // row therefore sat wherever its OLD name put it until the folder was navigated,
            // re-sorted or refreshed with F5.
            //
            // Gated on a rename actually happening rather than on `changed`: re-applying the sort
            // rebuilds the view's SortDescriptions, which refreshes the whole view, and doing that
            // on every watcher tick would move the scroll position out from under anyone watching
            // a folder that is being written to.
            //
            // Sorted by something only the file itself can say, a new row lands without it. That
            // sorts once more when the file has been read, and not at all when nothing was.
            if (renamedInPlace) ApplySort(tab);   // Results.cs
            else
            {
                if (changed && tab.SortIndex > 6) ReadForSort(tab);
                if (changed) Pane.ViewState.NeedsChanged();   // ColumnFit.cs
            }

            // The renamed row's own object survived, so the name/path fields shown in the
            // details strip still read the OLD name until this refreshes them - the file's bytes
            // did not change, so the already-decoded preview image is left alone on purpose.
            if (selectionChanged) UpdateDetailsPaneForSelection(Pane, animate: false);
        }

        private static bool ShouldHideListingPath(string path)
        {
            try
            {
                return ShouldHideListingEntry(Path.GetFileName(path), File.GetAttributes(path));
            }
            catch { return false; }
        }

        // Anything that vanishes between being noticed and being stat'd just does not get added;
        // the next event will pick it up if it comes back.
        private static SearchResult? MakeEntry(string path, string folder, bool isDir, int seq)
        {
            try
            {
                if (isDir)
                {
                    var d = new DirectoryInfo(path);
                    return new SearchResult
                    {
                        FilePath    = d.FullName,
                        FileName    = d.Name,
                        Directory   = folder,
                        IsDirectory = true,
                        Modified    = d.LastWriteTime,
                        Created     = d.CreationTime,
                        Seq         = seq,
                    };
                }

                var f = new FileInfo(path);
                return new SearchResult
                {
                    FilePath  = f.FullName,
                    FileName  = f.Name,
                    Directory = folder,
                    SizeBytes = f.Length,
                    Modified  = f.LastWriteTime,
                    Created   = f.CreationTime,
                    Seq       = seq,
                };
            }
            catch { return null; }
        }
    }
}
