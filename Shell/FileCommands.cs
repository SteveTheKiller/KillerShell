using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // ═══════════════════════════════════════════════════════════
    //  FILE COMMANDS  -  what the keys and the menu actually call
    // ═══════════════════════════════════════════════════════════
    // The thin layer between a gesture and Services/FileOps: work out what to act on, where to
    // act, confirm if the action destroys something, hand it to FileOpDialog, then report.
    // Partial of MainWindow.
    //
    // Every one of these needs a TARGET FOLDER, and a search tab does not have one - its rows
    // come from all over the disk. So paste and new-folder are browse-only, and the ones that
    // act on the selection rather than on a folder (copy, cut, delete, rename) work in both.
    public partial class MainWindow
    {
        /// <summary>
        /// Ask before recycling a folder. On by default, and persisted like every other
        /// preference. The delete prompt's own tick box turns it off; the About card is where it
        /// can be turned back on, because a switch that can only be thrown one way, from a dialog
        /// you are trying to get past, is a trap rather than a preference.
        /// </summary>
        internal static bool ConfirmFolderDelete
        {
            get => Services.ThemeManager.GetSetting("ConfirmFolderDelete") != "0";
            set => Services.ThemeManager.SetSetting("ConfirmFolderDelete", value ? "1" : "0");
        }

        /// <summary>The folder a paste or a new folder would land in, or null on a search tab.</summary>
        private string? TargetFolder() => TargetFolder(Pane);

        /// <summary>
        /// Same, but for a SPECIFIC pane rather than whichever one is currently focused. A drop
        /// needs this: the pane you drag FROM keeps focus for the whole gesture (nothing about an
        /// in-flight OLE drag moves it), so resolving through the focused pane's tab landed a
        /// cross-pane drop back in the SOURCE pane's own folder instead of wherever the cursor
        /// actually was in the destination pane (2026-08-03: dropped in the right pane, landed
        /// back in the right pane's own folder).
        /// </summary>
        private static string? TargetFolder(FilePane pane)
        {
            var tab = pane.Active;
            return tab != null && tab.IsBrowsing && !string.IsNullOrEmpty(tab.CurrentFolder)
                   && Directory.Exists(tab.CurrentFolder)
                       ? tab.CurrentFolder
                       : null;
        }

        /// <summary>Selected rows, or the row under the pointer if nothing is selected.</summary>
        private List<string> SelectedPaths()
            => [.. FilesForCommand(_menuSeed).Where(p => File.Exists(p) || Directory.Exists(p))];

        /// <summary>The same, for a command that would take the item from where it is. A whole drive or share never goes.</summary>
        private List<string> MovablePaths()
        {
            var paths = SelectedPaths();
            if (!paths.Any(FileOps.IsWhole)) return paths;
            SetTabStatusKey(_active, "Str_Status_OpFailed");
            return [];
        }

        // ── Context-menu entry points ────────────────────────────
        // Thin wrappers rather than wiring the menu straight at the commands: the menu passes
        // (sender, args) and the commands take none, and a wrapper each keeps the XAML readable.
        internal void MenuCut_Click(object sender, RoutedEventArgs e)       => CutSelection();
        internal void MenuCopy_Click(object sender, RoutedEventArgs e)      => CopySelection();
        internal void MenuPaste_Click(object sender, RoutedEventArgs e)     => PasteIntoCurrentFolder();
        internal void MenuRename_Click(object sender, RoutedEventArgs e)    => RenameSelection();
        internal void MenuNewFolder_Click(object sender, RoutedEventArgs e) => NewFolderHere();

        /// <summary>
        /// Menu delete recycles. Shift-clicking the entry deletes permanently, the same modifier
        /// the key uses - so the two routes to Delete behave identically.
        /// </summary>
        internal void MenuDelete_Click(object sender, RoutedEventArgs e)
            => DeleteSelection(permanent: (System.Windows.Input.Keyboard.Modifiers
                                           & System.Windows.Input.ModifierKeys.Shift) != 0);

        // ── Clipboard ────────────────────────────────────────────

        /// <summary>
        /// Cut is Copy with a different Preferred DropEffect. Nothing moves until the paste - the
        /// same contract Explorer has, and the reason a cut you never paste is harmless.
        /// </summary>
        internal void CutSelection()      => PutFilesOnClipboard(DragDropEffects.Move);
        internal void CopySelection()     => PutFilesOnClipboard(DragDropEffects.Copy);

        private void PutFilesOnClipboard(DragDropEffects effect)
        {
            if (effect == DragDropEffects.Copy && DeviceSelection() is { Count: > 0 } onDevice) { PutDevicesOnClipboard(onDevice); return; }   // DeviceView.cs
            var files = effect == DragDropEffects.Move ? MovablePaths() : SelectedPaths();
            if (files.Count == 0) return;

            try
            {
                var list = new System.Collections.Specialized.StringCollection();
                foreach (var f in files) list.Add(f);

                var data = new DataObject();
                data.SetFileDropList(list);

                // Without this blob the receiving app picks its own idea of copy versus move.
                var blob = new MemoryStream(BitConverter.GetBytes((int)effect));
                data.SetData("Preferred DropEffect", blob);

                Clipboard.SetDataObject(data, true);
                SetTabStatusKey(_active, "Str_Status_CopiedFiles", files.Count.ToString("N0"));
            }
            catch { SetTabStatusKey(_active, "Str_Status_ClipboardBusy"); }
        }

        /// <summary>
        /// Pastes whatever is on the clipboard into the browsed folder, honoring the drop effect
        /// the copying app asked for - so a cut from Explorer moves here, and a copy copies.
        /// </summary>
        internal void PasteIntoCurrentFolder()
        {
            if (PastedWithDevice()) return;   // DeviceView.cs
            string? target = TargetFolder();

            // Inside an archive TargetFolder() is null - nothing in there passes Directory.Exists
            // - so the keyboard route to adding is picked up here instead (ArchiveEdit.cs).
            string archivePath = "", archiveFolder = "";
            bool intoArchive = target == null && ArchiveTarget(out archivePath, out archiveFolder);

            if (target == null && !intoArchive) { SetTabStatusKey(_active, "Str_Status_PasteNeedsFolder"); return; }

            string[] files;
            bool move = false;

            try
            {
                if (!Clipboard.ContainsFileDropList()) return;

                var list = Clipboard.GetFileDropList();
                files = list.Cast<string>().Where(p => p != null).ToArray()!;
                if (files.Length == 0) return;

                // DROPEFFECT_MOVE is bit 1. Absent blob means copy, which is the safe reading.
                if (Clipboard.GetDataObject()?.GetData("Preferred DropEffect") is MemoryStream ms)
                {
                    var b = new byte[4];
                    ms.Position = 0;
                    if (ms.Read(b, 0, 4) == 4)
                        move = ((DragDropEffects)BitConverter.ToInt32(b, 0) & DragDropEffects.Move) != 0;
                }
            }
            catch { SetTabStatusKey(_active, "Str_Status_ClipboardBusy"); return; }

            // Adding to an archive is always a COPY, even from a Cut. The move half would be a
            // delete of the user's originals on the strength of a rewrite that has only just
            // finished, and the archive is not a safer place to have put them.
            if (intoArchive) { _ = ArchiveAdd(files, archivePath, archiveFolder); return; }

            _ = RunCopyMove(files, target!, move);
        }

        // ── Drop ─────────────────────────────────────────────────

        /// <summary>
        /// A real file drop onto a browsed folder. Explorer's modifier rules: Shift moves, Ctrl
        /// copies, and with neither it is a move within the same volume and a copy across one -
        /// which is what makes dragging to another drive feel safe and dragging within one feel
        /// like rearranging.
        /// </summary>
        internal async System.Threading.Tasks.Task DropOntoFolder(string[] sources, string target, DragDropEffects allowed, bool ctrl, bool shift)
        {
            if (sources.Length == 0 || !Directory.Exists(target)) return;

            // Refuse to drop a folder into itself or into its own child - the walk would never
            // terminate and the user would watch it fill the disk.
            foreach (string s in sources)
                if (Directory.Exists(s) && IsInside(target, s))
                {
                    SetTabStatusKey(_active, "Str_Status_DropIntoSelf");
                    return;
                }

            bool move = shift || (!ctrl && (allowed & DragDropEffects.Move) != 0 && SameRoot(sources[0], target));
            System.Diagnostics.Debug.WriteLine($"[DragDiag] DropOntoFolder: ctrl={ctrl}, shift={shift}, allowed={allowed}, sameRoot={SameRoot(sources[0], target)}, move={move}");

            // A drop onto a folder row is "take me there", not just "file work somewhere else" -
            // Explorer does not do this, but a drop that leaves you staring at the folder you
            // just emptied the file out of does not feel like it landed anywhere (2026-08-03 -
            // navigate there and scroll to the dropped file). Copying leaves the source in
            // place, so only a move navigates.
            //
            // Awaited (not fired-and-forgotten) so the caller - Window_Drop - only touches
            // focus for the source-pane refresh once THIS pane's own post-move refresh has
            // actually finished (see RefreshSourcePaneIfStale's comment for what breaks
            // otherwise: NavigateTo bails out if focus moved out from under it mid-listing).
            await RunCopyMove(sources, target, move, navigateAfterMove: move);
        }

        private static bool IsInside(string candidate, string ancestor)
        {
            try
            {
                string a = Path.GetFullPath(ancestor).TrimEnd(Path.DirectorySeparatorChar);
                string c = Path.GetFullPath(candidate).TrimEnd(Path.DirectorySeparatorChar);
                return c.Equals(a, StringComparison.OrdinalIgnoreCase)
                    || c.StartsWith(a + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        private static bool SameRoot(string a, string b)
        {
            try
            {
                return string.Equals(Path.GetPathRoot(Path.GetFullPath(a)),
                                     Path.GetPathRoot(Path.GetFullPath(b)),
                                     StringComparison.OrdinalIgnoreCase);
            }
            catch { return false; }
        }

        // ── Delete ───────────────────────────────────────────────

        /// <summary>
        /// Delete recycles; Shift+Delete destroys. Only the destroying one asks first - a recycle
        /// is undoable from Explorer, so a prompt on every delete trains people to click through
        /// the prompt that actually matters.
        /// </summary>
        internal void DeleteSelection(bool permanent)
        {
            // Inside an archive there is no Recycle Bin to send anything to and nothing on disk
            // for SelectedPaths() to find, so both routes land in the archive's own delete -
            // which rewrites the file and always asks first, whether or not Shift was held
            // (ArchiveEdit.cs).
            if (ArchiveSelection() is { Count: > 0 } inArchive) { _ = ArchiveDelete(inArchive); return; }

            // From the Recycle Bin there is only for good, so both routes ask (RecycleBinView.cs).
            if (InBin(Pane)) { _ = DeleteFromBin(); return; }
            if (DeviceSelection() is { Count: > 0 } onDevice) { DeleteFromDevice(onDevice); return; }   // no bin there either (DeviceView.cs)

            DeletePaths(MovablePaths(), permanent);
        }

        /// <summary>
        /// Recycles the given items, or deletes them for good when <paramref name="permanent"/>,
        /// with the same prompts as the Delete key. Also what a drop on the Recycle Bin place
        /// does (ResultsInteraction.cs).
        /// </summary>
        internal void DeletePaths(List<string> paths, bool permanent)
        {
            if (paths.Count == 0) return;
            if (paths.Any(FileOps.IsWhole)) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }   // a drive dragged to the bin

            // A recycled FOLDER asks first, unless that has been turned off. Windows does not,
            // and for a single file that is right - it is one undo away in the bin. A folder is
            // different in kind: the count is unknown until it is gone, one keystroke can take a
            // tree, and the row that goes need not be the row you thought you were on. Files on
            // their own still recycle silently, so the common case keeps its speed.
            //
            // Permanent delete below asks unconditionally and always has. This switch does not
            // reach it: turning off a prompt for something recoverable must not quietly turn off
            // the prompt for something that is not.
            if (!permanent && ConfirmFolderDelete && paths.Any(Directory.Exists))
            {
                string fmsg = string.Format(Loc("Str_Dlg_RecycleFolderMsg"), paths.Count.ToString("N0"));
                var fdlg = new ConfirmDialog(fmsg, Services.VisibleName.PathList(paths, 8),
                                             Loc("Str_Btn_Delete"),
                                             check1Label: Loc("Str_Chk_DontAskAgain")) { Owner = this };
                fdlg.ShowDialog();
                if (!fdlg.Confirmed) return;

                // Only honored on a CONFIRMED delete. Ticking the box and then canceling means
                // "not this one", not "never ask me again".
                if (fdlg.Check1Checked) ConfirmFolderDelete = false;
            }

            if (permanent)
            {
                string msg = string.Format(Loc("Str_Dlg_DeleteMsg"), paths.Count.ToString("N0"));
                var dlg = new ConfirmDialog(msg, Services.VisibleName.PathList(paths, 8),
                                            Loc("Str_Btn_Delete")) { Owner = this };
                dlg.ShowDialog();
                if (!dlg.Confirmed) return;

                var r = FileOpDialog.Delete(this, paths);
                ReportResult(r);
            }
            else
            {
                // No progress dialog: the shell owns this one and shows its own if it is slow.
                var since = DateTime.UtcNow;
                var r = FileOps.Recycle(paths);
                // Some can go before the shell refuses the rest, so undo is told about the ones that did.
                Undoable.Push(UndoKind.Delete, [.. paths.Where(p => !File.Exists(p) && !Directory.Exists(p)).Select(p => FileChange.Recycled(p.TrimEnd('\\'), since))]);

                // The shell's Access Denied box is suppressed now (FOF_NOERRORUI), so a refusal
                // arrives as a flag and is answered in our own dialog instead. Skipping the
                // refresh is deliberate: nothing has been deleted yet, and if the elevated retry
                // goes ahead the watcher picks the change up when that process finishes.
                if (r.AccessDenied && !IsElevated) { OfferElevatedRecycle(paths); return; }

                ReportResult(r);
                _ = ListAgain([RecycleBin]);   // RecycleBinView.cs
            }

            _ = RefreshAfterFileOp();
        }

        /// <summary>
        /// The shell refused the recycle on permissions. Windows used to draw its own Access
        /// Denied box here; this is the same offer in KillerShell's dialog. An elevated retry is
        /// genuinely the only thing that can still do it, so the offer is worth making rather
        /// than reporting a failure and stopping.
        /// </summary>
        private void OfferElevatedRecycle(List<string> paths)
        {
            var dlg = new ConfirmDialog(Loc("Str_Dlg_DeleteDeniedMsg"),
                                        Services.VisibleName.PathList(paths, 8),
                                        Loc("Str_Btn_RetryAdmin")) { Owner = this };
            dlg.ShowDialog();

            if (!dlg.Confirmed) { SetTabStatusKey(_active, "Str_Status_DeleteDenied"); return; }

            RecycleElevated(paths);   // Elevation.cs
        }

        // ── New folder / rename ──────────────────────────────────

        internal void NewFolderHere()
        {
            if (ArchiveTarget(out _, out _)) { _ = ArchiveNewFolder(); return; }
            if (InDevice(Pane)) { _ = NewFolderOnDevice(); return; }   // DeviceView.cs

            string? target = TargetFolder();
            if (target == null) { SetTabStatusKey(_active, "Str_Status_PasteNeedsFolder"); return; }

            string? made = FileOps.NewFolder(target, Loc("Str_Fo_NewFolderName"));
            if (made == null) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }

            _ = RefreshAfterFileOp();

            // Straight into a rename, the way Explorer does - a folder called "New folder" is
            // never what anyone wanted, it is just the fastest way to get to naming one. Making it and
            // naming it is one thing to undo.
            Undoable.Push(UndoKind.NewFolder, [FileChange.Made("", AskForName(made) ?? made)]);
        }

        internal void RenameSelection()
        {
            // Same reason as DeleteSelection: an archive entry is not on disk, so it has to be
            // routed before SelectedPaths() filters it away (ArchiveEdit.cs).
            if (ArchiveSelection() is { Count: > 0 } inArchive) { _ = ArchiveRename(inArchive[0]); return; }
            if (DeviceSelection() is { Count: > 0 } onDevice) { _ = RenameOnDevice(onDevice[0]); return; }   // DeviceView.cs

            string? p = MovablePaths().FirstOrDefault();
            if (p == null) return;
            RenamePath(p);
        }

        private void RenamePath(string path)
        {
            if (AskForName(path) is { } renamed && !string.Equals(path, renamed, StringComparison.Ordinal))
                Undoable.Push(UndoKind.Rename, [FileChange.Moved(path, renamed, Directory.Exists(renamed))]);
        }

        /// <summary>Asks for a new name and gives it. Returns the new path, or null when nothing was renamed.</summary>
        private string? AskForName(string path)
        {
            var dlg = new RenameDialog(Path.GetFileName(path)) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return null;

            string? err = FileOps.Rename(path, dlg.NewName);
            if (err != null) { SetTabStatusKey(_active, "Str_Status_RenameFailed", LocReason(err)); return null; }

            // A nickname follows its item to the new name (Services/Nicknames.cs).
            string renamed = Path.Combine(Path.GetDirectoryName(path.TrimEnd('\\')) ?? "", dlg.NewName);
            Services.Nicknames.Move(path, renamed);
            _ = RefreshAfterFileOp();
            return renamed;
        }

        // ── Shared plumbing ──────────────────────────────────────

        private async System.Threading.Tasks.Task RunCopyMove(string[] sources, string target, bool move, bool navigateAfterMove = false)
        {
            var tab = _active;
            var r = FileOpDialog.CopyOrMove(this, sources, target, move);
            Undoable.Push(move ? UndoKind.Move : UndoKind.Copy, r.Changes);   // UndoFiles.cs
            await RefreshAfterFileOp();

            // The watcher only follows the focused pane, so the other pane sat stale when it was
            // showing the destination (or, for a move, the source) until it was clicked or F5'd.
            var touched = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { target.TrimEnd('\\') };
            if (move)
                foreach (var s in sources)
                    if (Path.GetDirectoryName(s.TrimEnd('\\')) is string p) touched.Add(p.TrimEnd('\\'));
            foreach (var other in LivePanes().ToList())
                if (other != Pane && other.Active is { IsBrowsing: true } t
                    && !string.IsNullOrEmpty(t.CurrentFolder) && touched.Contains(t.CurrentFolder.TrimEnd('\\')))
                    await RefreshSourcePaneIfStale(other);   // ResultsInteraction.cs

            // Awaited rather than fired-and-forgotten: DropOntoFolder's caller (Window_Drop)
            // needs this pane's own refresh to be fully landed before it goes near focus again
            // for the source-pane refresh, or the two race (see RefreshSourcePaneIfStale).
            if (navigateAfterMove && !r.Canceled && r.SucceededTargets.Count > 0)
                await NavigateToAndSelectAll(target, r.SucceededTargets);
            ReportResult(r, tab);
        }

        /// <summary>
        /// Go to the folder, then select and scroll to whichever of these paths actually landed
        /// there. Real destination paths are needed rather than the sources' own filenames because
        /// a KeepBoth conflict resolution can rename what actually landed (FileOps.UniqueName).
        /// </summary>
        private async System.Threading.Tasks.Task NavigateToAndSelectAll(string folder, List<string> files)
        {
            await NavigateTo(folder);   // Browse.cs

            var hits = files.Select(f => _active.Results.FirstOrDefaultPath(f))
                             .Where(h => h != null)
                             .Cast<SearchResult>()
                             .ToList();
            if (hits.Count == 0) return;

            Pane.ResultsList.SelectedItems.Clear();
            foreach (var h in hits) Pane.ResultsList.SelectedItems.Add(h);
            Pane.ResultsList.ScrollIntoView(hits[0]);
        }

        private void ReportResult(FileOpResult r, SearchTab? owner = null)
        {
            var tab = owner ?? _active;
            if (r.IntoItself)
            {
                SetTabStatusKey(tab, "Str_Status_DropIntoSelf");
                return;
            }
            if (r.Failed.Count > 0)
                SetTabStatusKey(tab, "Str_Status_OpPartial",
                                r.Succeeded.ToString("N0"), r.Failed.Count.ToString("N0"));
            else if (r.Canceled)
                SetTabStatusKey(tab, "Str_Status_OpCanceled", r.Succeeded.ToString("N0"));
            else
                SetTabStatusKey(tab, "Str_Status_OpDone", r.Succeeded.ToString("N0"));
            AppendDirectoryLinkStatus(tab, r.SkippedDirectoryLinks);
        }

        private void AppendDirectoryLinkStatus(SearchTab tab, int skipped)
        {
            if (skipped == 0) return;
            tab.StatusSupplementKey = "Str_Status_DirectoryLinksSkipped";
            tab.StatusSupplementArgs = [skipped.ToString("N0")];
            RefreshTabStatus(tab);
        }

        /// <summary>
        /// Bring the tree back in step after a file operation, and the listing too when nothing
        /// else is watching it. The tree has no watcher of its own, so it is always refreshed.
        /// </summary>
        private System.Threading.Tasks.Task RefreshAfterFileOp()
        {
            var refresh = System.Threading.Tasks.Task.CompletedTask;
            // Only when nothing else will do it. The watcher patches the active folder entry by
            // entry (BrowseWatcher.cs), which is the one way a delete can leave the scroll
            // position where it was; re-listing here as well cleared and refilled the collection
            // and threw the pane back to the top of the folder on every single file operation.
            // A null watcher means there is nothing to patch the list - This PC, demo mode, a
            // share that refused a watch - and there the re-list is still the only refresh.
            if (_watcher == null && _active != null && _active.IsBrowsing
                && !string.IsNullOrEmpty(_active.CurrentFolder))
                refresh = NavigateTo(_active.CurrentFolder!, record: false);   // Browse.cs

            _ = RefreshTreeAsync();   // FolderTree.cs
            return refresh;
        }
    }
}
