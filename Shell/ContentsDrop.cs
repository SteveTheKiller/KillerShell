using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // Drops that bring contents and no file on disk: a mail attachment, or something inside Explorer's zip view
    // (Services/DroppedContents.cs). Partial of MainWindow.
    public partial class MainWindow
    {
        /// <summary>A folder or a writable archive takes them. Anywhere else there is nothing to do with a file that isn't saved anywhere.</summary>
        private bool TakesContents(DragEventArgs e, out string? folder, out string archive, out string inArchive)
        {
            folder = null;
            archive = inArchive = "";
            var under = e.OriginalSource as DependencyObject;
            if ((e.AllowedEffects & DragDropEffects.Copy) == 0 || OverBin(under)) return false;
            folder = DropTarget(e);   // ResultsInteraction.cs
            return folder != null || (BookmarkUnder(under) == null && ArchiveDropTarget(PaneUnder(under) ?? Pane, under, out archive, out inArchive));
        }

        private async Task DropContents(DragEventArgs e)
        {
            bool taken = TakesContents(e, out string? folder, out string archive, out string inArchive);
            // Always a copy, because the program they come from deletes its own when it is told they moved.
            e.Effects = taken ? DragDropEffects.Copy : DragDropEffects.None;
            if (!taken) return;
            var pane = PaneUnder(e.OriginalSource as DependencyObject);

            if (SaveContents(e.Data) is not { } saved) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }
            try
            {
                await Dispatcher.Yield(DispatcherPriority.Background);   // lets go of the other program before anything asks a question
                if (pane != null && pane != Pane) FocusPane(pane);
                if (saved.Top.Length == 0) SetTabStatusKey(_active, "Str_Status_OpFailed");
                else if (folder != null) await DropOntoFolder(saved.Top, folder, DragDropEffects.Copy, ctrl: true, shift: false, saved.Failed);
                else await ArchiveAdd(saved.Top, archive, inArchive, saved.Failed);
            }
            finally { saved.Discard(); }
        }

        /// <summary>The dropped files in a folder of their own, or null when there is nowhere to put them.</summary>
        internal static DroppedContents.Saved? SaveContents(IDataObject data)
        {
            Mouse.OverrideCursor = Cursors.Wait;
            try { return DroppedContents.Save((System.Runtime.InteropServices.ComTypes.IDataObject)data, DroppedContents.NewFolder()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return null; }
            finally { Mouse.OverrideCursor = null; }
        }
    }
}
