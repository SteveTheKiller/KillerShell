using System;
using System.Linq;

namespace KillerShell.Shell
{
    // The sizes of folders in the size column (Services/FolderSizes.cs does the reading). Partial of MainWindow.
    //
    // Off until you pick it from the menu on the column headings: it reads every folder below the one you open, which for
    // the root of a drive is the whole drive.
    public partial class MainWindow
    {
        /// <summary>
        /// Starts, keeps or ends the reading of folder sizes in a pane, by what the pane shows right now. Safe to call
        /// whenever any of that may have changed. Returns null when the pane shows no folder sizes.
        /// </summary>
        private Services.FolderSizes? SyncFolderSizes(FilePane pane)
        {
            var sizing = SyncSizing(pane);
            if (pane.SelectedFolder is not { } selected) return sizing;
            // The selected folder follows, or goes with the folder it is in.
            if (pane.Active is { IsBrowsing: true } tab && string.Equals(tab.CurrentFolder, selected.Folder, StringComparison.OrdinalIgnoreCase)) selected.Use(sizing);
            else DropSelectedFolder(pane);
            return sizing;
        }

        private static Func<string, System.Threading.CancellationToken, Services.FolderSize?> MeasureFolder
            => DemoMode ? (path, _) => Services.DemoFs.SizeOf(path) : Services.FolderSizes.Measure;

        // ── The selected folder, in the details strip (DetailsPane.cs) ──

        /// <summary>A folder whose contents can be added up. A drive has its space on its tile instead.</summary>
        private static bool HasFolderSize(FilePane pane, Models.SearchResult row)
            => row.IsDirectory && pane.Active is { IsBrowsing: true } tab && HasFolderSizes(tab.CurrentFolder)
               && string.Equals(row.Directory, tab.CurrentFolder, StringComparison.OrdinalIgnoreCase);

        private void ShowSelectedFolder(FilePane pane, Models.SearchResult row)
        {
            if (pane.SelectedFolder is { } same && string.Equals(same.Path, row.FilePath, StringComparison.OrdinalIgnoreCase)) return;
            DropSelectedFolder(pane);
            ShowFolderSize(pane, null, reading: true);
            pane.SelectedFolder = new Services.SelectedFolder(row, MeasureFolder, (size, reading) => ShowFolderSize(pane, size, reading));
            if (!DemoMode) HoldWatchedDrives();   // Drives.cs
            pane.SelectedFolder.Use(SyncSizing(pane));
        }

        internal static void ShowFolderSize(FilePane pane, Services.FolderSize? size, bool reading)
        {
            string none = reading ? "..." : "-";
            pane.DetailsSizeText.Text = size == null ? none : Services.BidiText.Isolate(new Models.SearchResult { IsDirectory = true, FolderSize = size }.SizeLabel);
            pane.DetailsItemsText.Text = size == null ? none : ((long)size.Files + size.Folders).ToString("N0");
        }

        private static void DropSelectedFolder(FilePane pane, int wait = 0)
        {
            pane.SelectedFolder?.Stop(wait);
            pane.SelectedFolder = null;
        }

        /// <summary>The watcher saw something put into this folder of the list or taken out (BrowseWatcher.cs).</summary>
        private static void FolderTouched(FilePane pane, Models.SearchResult row)
        {
            pane.Sizing?.Touched(row);
            if (pane.SelectedFolder is { } selected && string.Equals(selected.Path, row.FilePath, StringComparison.OrdinalIgnoreCase)) selected.Changed(row);
        }

        /// <summary>What the app does to files itself counts for every folder above them, in every pane. Of what other programs
        /// do further down, Windows tells the list of a folder nothing, and F5 reads it again.</summary>
        private void FollowFileChanges()
        {
            void Changed(System.Collections.Generic.IReadOnlyList<Services.FileChange> changes)
                // The original of a copy is where it was.
                => SizesChanged(changes.Select(change => change.To).Concat(changes.Where(change => change.Kind != Services.ChangeKind.Copied).Select(change => change.From)));
            Undoable.Changed += Changed;
            Closed += (_, _) => Undoable.Changed -= Changed;
            // Back from another program, which may have changed something in these folders.
            Activated += (_, _) => LookAtSizes();
        }

        internal void LookAtSizes()
        {
            if (DemoMode) return;
            foreach (var pane in LivePanes())
            {
                pane.Sizing?.Look();
                pane.SelectedFolder?.Look();
            }
        }

        private void SizesChanged(System.Collections.Generic.IEnumerable<string> paths)
        {
            var folders = Services.FolderSizes.Outdate(paths);
            foreach (var pane in LivePanes())
            {
                pane.Sizing?.Touched(folders);
                pane.SelectedFolder?.Changed(folders);
            }
        }

        // ── The size column ──────────────────────────────────────

        private Services.FolderSizes? SyncSizing(FilePane pane)
        {
            string? folder = ShowsFolderSizes(pane) ? pane.Active.CurrentFolder : null;
            if (string.Equals(pane.Sizing?.Folder, folder, StringComparison.OrdinalIgnoreCase)) return pane.Sizing;

            pane.Sizing?.Stop();
            pane.Sizing = null;
            if (folder == null) return null;

            Services.FolderSizes? sizing = null;
            sizing = pane.Sizing = new Services.FolderSizes(folder, MeasureFolder,
                () => { if (ReferenceEquals(pane.Sizing, sizing)) SortBySizeAgain(pane); });
            if (!DemoMode) HoldWatchedDrives();   // Drives.cs: so a scan never stops an eject
            // On the way to another folder the old one's rows are still in the list.
            sizing.Ask(pane.Active.Results.Where(row => string.Equals(row.Directory, folder, StringComparison.OrdinalIgnoreCase)));
            return sizing;
        }

        /// <summary>Only where the sizes are of use.</summary>
        private static bool ShowsFolderSizes(FilePane pane)
            => pane.Active is { IsBrowsing: true } tab && pane.ViewState.FolderSizes
               && ((pane.ViewMode == 2 && pane.ViewState.SizeVisible) || tab.SortIndex == 3)
               && HasFolderSizes(tab.CurrentFolder);

        /// <summary>Only a folder on a disk or a share: a phone, an archive, the Recycle Bin and a list of drives or
        /// computers have no sizes to read.</summary>
        private static bool HasFolderSizes(string? folder)
            => !string.IsNullOrEmpty(folder) && !IsPlaceSentinel(folder)
               && Services.WindowsNetwork.ComputerOf(folder) == null
               && !Services.ArchiveProvider.TrySplit(folder!, out _, out _);

        // Once, when everything has been read: sorting after each folder would move the rows under the pointer.
        private void SortBySizeAgain(FilePane pane)
        {
            if (pane.Active is not { SortIndex: 3 } tab) return;
            var place = Controls.ListPlace.Of(pane.ResultsList);
            ApplySort(tab);   // Results.cs
            place?.PutBack(pane.ResultsList);
        }

        /// <summary>The choice in the headings menu was turned on or off.</summary>
        private void FolderSizesChanged(FilePane pane)
        {
            SyncFolderSizes(pane);
            if (pane.ViewState.FolderSizes)
            {
                // Sizes known from before are on the rows already, with nothing left to read that would sort them.
                if (pane.Active is { SortIndex: 3 } shown) ApplySort(shown);
                return;
            }
            foreach (var tab in pane.Tabs)
            {
                foreach (var row in tab.Results) row.FolderSize = null;
                if (tab.SortIndex == 3) ApplySort(tab);
            }
        }
    }
}
