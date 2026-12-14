using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // Undo for file operations. Partial of MainWindow.
    //
    // Every command that changes files pushes what it did (Services/FileUndo.cs). The folder's right-click card and the tool
    // search offer to take the newest one back, and say which it is.
    public partial class MainWindow
    {
        /// <summary>What this window did to files and can still take back.</summary>
        internal static UndoStack Undoable { get; } = new();

        internal static string UndoLabelKey(UndoKind kind) => kind switch
        {
            UndoKind.Copy => "Str_Undo_Copy",
            UndoKind.Move => "Str_Undo_Move",
            UndoKind.Rename => "Str_Undo_Rename",
            UndoKind.NewFolder => "Str_Undo_NewFolder",
            UndoKind.NewFile => "Str_Undo_NewFile",
            _ => "Str_Undo_Delete",
        };

        internal async Task UndoFiles()
        {
            if (Undoable.Take() is not { } step) return;
            var tab = _active;
            var result = FileOpDialog.Undo(this, step, Bin);

            // Stopped partway: what is left can still be undone.
            if (result.Canceled && result.Changes.Count > 0) Undoable.Push(step.Kind, result.Changes);

            // A nickname followed its item to the new name, and follows it back.
            if (step.Kind == UndoKind.Rename)
                foreach (var change in FileUndo.WentBack(step, result)) Nicknames.Move(change.To, change.From);

            _ = RefreshTreeAsync();       // FolderTree.cs
            var places = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { RecycleBin };
            foreach (string path in step.Changes.SelectMany(change => new[] { change.From, change.To }))
                if (path.Length > 0 && Path.GetDirectoryName(path) is { } folder) places.Add(folder);
            await ListAgain(places);      // RecycleBinView.cs

            if (result.Failed.Count > 0)
                SetTabStatusKey(tab, "Str_Status_UndoPartly", result.Succeeded.ToString("N0"), result.Failed.Count.ToString("N0"));
            else ReportResult(result, tab);
        }
    }
}
