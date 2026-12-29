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
            string? folder = ShowsFolderSizes(pane) ? pane.Active.CurrentFolder : null;
            if (string.Equals(pane.Sizing?.Folder, folder, StringComparison.OrdinalIgnoreCase)) return pane.Sizing;

            pane.Sizing?.Stop();
            pane.Sizing = null;
            if (folder == null) return null;

            Services.FolderSizes? sizing = null;
            sizing = pane.Sizing = new Services.FolderSizes(folder,
                DemoMode ? (path, _) => Services.DemoFs.SizeOf(path) : Services.FolderSizes.Measure,
                () => { if (ReferenceEquals(pane.Sizing, sizing)) SortBySizeAgain(pane); });
            if (!DemoMode) HoldWatchedDrives();   // Drives.cs: so a scan never stops an eject
            // On the way to another folder the old one's rows are still in the list.
            sizing.Ask(pane.Active.Results.Where(row => string.Equals(row.Directory, folder, StringComparison.OrdinalIgnoreCase)));
            return sizing;
        }

        /// <summary>Only where the sizes are of use, and only in a folder on a disk or a share: a phone, an archive, the
        /// Recycle Bin and a list of drives or computers have none to read.</summary>
        private static bool ShowsFolderSizes(FilePane pane)
            => pane.Active is { IsBrowsing: true } tab && pane.ViewState.FolderSizes
               && ((pane.ViewMode == 2 && pane.ViewState.SizeVisible) || tab.SortIndex == 3)
               && !string.IsNullOrEmpty(tab.CurrentFolder) && !IsPlaceSentinel(tab.CurrentFolder)
               && Services.WindowsNetwork.ComputerOf(tab.CurrentFolder) == null
               && !Services.ArchiveProvider.TrySplit(tab.CurrentFolder, out _, out _);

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
