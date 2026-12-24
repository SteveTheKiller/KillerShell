using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // The Recycle Bin as a listing. Partial of MainWindow.
    //
    // A row's path is made up from the sentinel and the item's id, so it exists nowhere on disk. Every file command checks
    // that first, which keeps rename, cut, hash and the rest away from the files Windows stores the bin in. What does work
    // here goes through the row's BinItem: restore, delete for good, and empty.
    public partial class MainWindow
    {
        /// <summary>The bin this window works with. Tests put a made-up one here.</summary>
        internal static IRecycleBin Bin { get; set; } = new Services.RecycleBin();

        /// <summary>Draws the bin again when it was filled or emptied, for as long as the window is open. Only the bin: its place
        /// among the bookmarks, and the tabs that show it with their window's icon.</summary>
        private void FollowBin()
        {
            BinState.Changed += DrawBin;
            Closed += (_, _) => BinState.Changed -= DrawBin;
        }

        private void DrawBin()
        {
            foreach (var place in _bookmarks.Where(place => IsRecycleBin(place.Path))) place.NotifyIcon();
            foreach (var tab in AllPanes.SelectMany(pane => pane.Tabs).Where(tab => tab.IsBrowsing && IsRecycleBin(tab.CurrentFolder)))
                tab.TabGlyph = tab.TabGlyph;   // has the picture worked out again (TabFolderIconConverter.cs, TitleContext.cs)
        }

        private static bool InBin(FilePane pane) => pane.Active is { IsBrowsing: true } tab && IsRecycleBin(tab.CurrentFolder);

        /// <summary>The pointer is on the Recycle Bin: its saved place, or a pane listing it.</summary>
        private bool OverBin(DependencyObject? under)
            => BookmarkUnder(under) is { } place ? IsRecycleBin(place.Path)
             : FolderNodeUnder(under) == null && PaneUnder(under) is { } pane && InBin(pane);

        internal static List<SearchResult> BinRows(IEnumerable<BinItem> items)
            => [.. items.Select((item, order) => new SearchResult
            {
                FilePath    = RecycleBin + "\\" + item.Id,
                FileName    = item.Name,
                Directory   = item.Folder,
                IsDirectory = item.IsDirectory,
                SizeBytes   = item.IsDirectory ? 0 : item.Size,
                Modified    = item.DeletedUtc == default ? default : item.DeletedUtc.ToLocalTime(),
                Seq         = order,
                Binned      = item,
            })];

        /// <summary>The bin's right-click card. An item can go back or go for good, and empty space offers to empty it all.</summary>
        private void FillBinCard(ContextMenu card, List<SearchResult> rows)
        {
            var empty = CardMenus.Tile("emptybin", 0xE74D, "Str_Menu_EmptyBin", null, null, () => AfterMenuCloses(() => _ = EmptyBin()), _active.Results.Count > 0);
            if (rows.Count == 0)
            {
                card.Items.Add(CardMenus.Tiles(card, [empty]));   // no header: the tile already names the bin, and is narrower than its name
                return;
            }
            card.Items.Add(CardMenus.HeaderSlot(card, ResultCardHeader(rows), Loc("Str_Btn_Delete"), "Delete", () => AfterMenuCloses(() => _ = DeleteFromBin())));
            var restore = CardMenus.Tile("restore", 0xE7A7, "Str_Bin_Restore", null, null, () => _ = ChangeBin(BinSelection(), Bin.Restore));
            var path = CardMenus.Tile("copypath", 0xE8C8, "Str_Menu_CopyPath", "Str_Storage_CopyPath", "Ctrl+Shift+C", () => MenuCopyPath_Click(this, new RoutedEventArgs()));
            card.Items.Add(CardMenus.Tiles(card, [restore, path, empty]));
        }

        private List<BinItem> BinSelection() => [.. MenuRows().Select(row => row.Binned).OfType<BinItem>()];

        private Task DeleteFromBin()
        {
            var items = BinSelection();
            return items.Count > 0 && AgreedToLose("Str_Dlg_BinDeleteMsg", items) ? ChangeBin(items, Bin.Delete) : Task.CompletedTask;
        }

        private async Task ChangeBin(List<BinItem> items, Func<IReadOnlyList<BinItem>, FileOpResult> change)
        {
            if (items.Count == 0) return;
            var tab = _active;
            try
            {
                var result = await Task.Run(() => change(items));
                await ListAgain([RecycleBin, .. result.SucceededTargets.Select(path => Path.GetDirectoryName(path)!)]);
                if (result.SucceededTargets.Count > 0) _ = RefreshTreeAsync();   // FolderTree.cs
                ReportResult(result, tab);
            }
            catch (IOException) { SetTabStatusKey(tab, "Str_Status_OpFailed"); }
        }

        private async Task EmptyBin()
        {
            var tab = _active;
            try
            {
                // Asked about what is in it now, which can be more than the list on screen.
                var items = await Task.Run(Bin.List);
                if (items.Count == 0 || !AgreedToLose("Str_Dlg_BinEmptyMsg", items)) return;
                bool done = await Task.Run(Bin.Empty);
                await ListAgain([RecycleBin]);
                if (done) SetTabStatusKey(tab, "Str_Status_OpDone", items.Count.ToString("N0"));
                else SetTabStatusKey(tab, "Str_Status_OpFailed");
            }
            catch (IOException) { SetTabStatusKey(tab, "Str_Status_OpFailed"); }
        }

        private bool AgreedToLose(string question, IReadOnlyList<BinItem> items)
        {
            var dialog = new ConfirmDialog(string.Format(Loc(question), items.Count.ToString("N0")),
                VisibleName.PathList(items.Select(item => item.OriginalPath), 8), Loc("Str_Btn_Delete")) { Owner = this };
            dialog.DefaultToCancel();   // there is no undo behind this one
            dialog.ShowDialog();
            return dialog.Confirmed;
        }

        /// <summary>Lists every pane showing one of these places again. Nothing watches the bin, and only the focused pane's folder is watched.</summary>
        private async Task ListAgain(IReadOnlyCollection<string> places)
        {
            if (places.Contains(RecycleBin)) BinState.LookAgain();
            foreach (var pane in LivePanes().ToList())
                if (pane.Active is { IsBrowsing: true } tab && places.Contains(tab.CurrentFolder, StringComparer.OrdinalIgnoreCase)
                    && !(_watcher != null && ReferenceEquals(tab, _active)))   // that one is kept current row by row (BrowseWatcher.cs)
                    await ListInPane(pane, tab.CurrentFolder);   // Browse.cs
        }
    }
}
