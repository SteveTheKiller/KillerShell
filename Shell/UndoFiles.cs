using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // Undo and redo for file operations. Partial of MainWindow.
    //
    // Every command that changes files pushes what it did (Services/FileUndo.cs). The folder's right-click card and the tool
    // search offer to take the newest one back, and say which it is. After that they offer to do it again.
    public partial class MainWindow
    {
        /// <summary>What this window did to files and can still take back.</summary>
        internal static UndoStack Undoable { get; } = new();

        internal static string UndoLabelKey(UndoKind kind, bool redo = false) => kind switch
        {
            UndoKind.Copy => redo ? "Str_Redo_Copy" : "Str_Undo_Copy",
            UndoKind.Move => redo ? "Str_Redo_Move" : "Str_Undo_Move",
            UndoKind.Rename => redo ? "Str_Redo_Rename" : "Str_Undo_Rename",
            UndoKind.NewFolder => redo ? "Str_Redo_NewFolder" : "Str_Undo_NewFolder",
            UndoKind.NewFile => redo ? "Str_Redo_NewFile" : "Str_Undo_NewFile",
            _ => redo ? "Str_Redo_Delete" : "Str_Undo_Delete",
        };

        /// <summary>Takes the newest change back, or with <paramref name="redo"/> does the last one taken back again.</summary>
        internal async Task UndoFiles(bool redo = false)
        {
            if (Undoable.Take(redo) is not { } step) return;
            var tab = _active;
            var result = FileOpDialog.Undo(this, step, Bin, redo);
            Undoable.Settle(step, result, redo);

            // A nickname followed its item to the new name, and follows it back.
            if (step.Kind == UndoKind.Rename)
                foreach (var change in FileUndo.WentBack(step, result)) Nicknames.Move(change.To, change.From);

            _ = RefreshTreeAsync();       // FolderTree.cs
            var places = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RecycleBin };
            foreach (string path in step.Changes.SelectMany(change => new[] { change.From, change.To }))
                if (path.Length > 0 && Path.GetDirectoryName(path) is { } folder) places.Add(folder);
            await ListAgain(places);      // RecycleBinView.cs

            if (result.Failed.Count > 0)
            {
                SetTabStatusKey(tab, redo ? "Str_Status_RedoPartly" : "Str_Status_UndoPartly", result.Succeeded.ToString("N0"), result.Failed.Count.ToString("N0"));
                ShowPartialMoves(result);
            }
            else ReportResult(result, tab);
        }
    }
}
