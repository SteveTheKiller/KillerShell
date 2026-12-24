using System;
using System.Collections.Generic;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // New, on the folder's right-click card: a text document, a shortcut, a zip, and the kinds of file other programs
    // add (Services/NewFiles.cs). Partial of MainWindow. The desktop's card uses the same rows (Desktop/DeskMenu.cs).
    public partial class MainWindow
    {
        /// <summary>The New tile and its rows. A kind of file runs <paramref name="make"/>, and the text document can have its own way.</summary>
        internal static CardTile NewTile(Action<NewFileType> make, Action shortcut, Action? text = null, bool enabled = true)
        {
            NewFiles.Refresh();   // for the next opening, when a program was installed since
            var document = NewFiles.Text(LocStatic("Str_New_Text"));
            var zip = NewFiles.Zip(LocStatic("Str_New_Zip"));
            var rows = new List<object> { Row(document, text ?? (() => make(document))), Row(new(".lnk", LocStatic("Str_New_Shortcut"), []), shortcut), Row(zip, () => make(zip)) };
            if (NewFiles.Registered.Count > 0) rows.Add(new Separator());
            foreach (var type in NewFiles.Registered) rows.Add(Row(type, () => make(type)));
            return CardMenus.Flyout("new", ((char)0xE710).ToString(), LocStatic("Str_Menu_New"), null, rows, enabled);

            static MenuItem Row(NewFileType type, Action run)
            {
                // The header is escaped because a type's name can hold an underscore, which a menu takes for its access key.
                var row = CardMenus.FlyoutRow(type.Name.Replace("_", "__"), null, null, (_, _) => run(), type.Extension);
                // The icon fills the menu's whole icon column, so it moves into the row's left padding to stay off the name.
                row.Icon = new Controls.PixelImage { Width = 16, Height = 16, Margin = new Thickness(-5, 0, 5, 0), Source = IconCache.For("file" + type.Extension, 16) };
                return row;
            }
        }

        private void NewFileOfType(NewFileType type)
        {
            if (TargetFolder() is not { } folder) { SetTabStatusKey(_active, "Str_Status_PasteNeedsFolder"); return; }
            var (path, problem, about) = AskForNewFile(this, folder, type);
            if (problem != null) SetTabStatusKey(_active, problem, about);
            else if (path != null) Made(path);
        }

        private void NewShortcutHere()
        {
            if (TargetFolder() is not { } folder) { SetTabStatusKey(_active, "Str_Status_PasteNeedsFolder"); return; }
            if (RenameDialog.ForShortcut(this, folder) is not { } aim) return;
            string path = Path.Combine(folder, NewFiles.FreeName(folder, aim.Name));
            if (NewFiles.MakeShortcut(aim, path) != null) SetTabStatusKey(_active, "Str_Status_OpFailed");
            else Made(path);
        }

        private void Made(string path)
        {
            PushNewFile(path);
            _ = RefreshAfterFileOp();
        }

        /// <summary>Undoing a new file puts it in the Recycle Bin, unless something has been written in it since.</summary>
        internal static void PushNewFile(string path)
        {
            if (File.Exists(path)) Undoable.Push(UndoKind.NewFile, [FileChange.Copied("", path, false)]);
        }

        /// <summary>
        /// Asks for a name, starting from the kind of file it is, and makes the file. Nothing comes back when it was canceled, and
        /// the status message and what it names when it couldn't be done.
        /// </summary>
        internal static (string? Path, string? Problem, string About) AskForNewFile(Window owner, string folder, NewFileType type)
        {
            string start = string.Concat(type.Name.Split(Path.GetInvalidFileNameChars())) + type.Extension;
            var dialog = RenameDialog.ForNewFile(NewFiles.FreeName(folder, start));
            dialog.Owner = owner;
            dialog.ShowDialog();
            string name = dialog.NewName;
            if (!dialog.Confirmed || name.Length == 0) return (null, null, "");
            if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0) return (null, "Str_Status_NewFileBadName", "");
            string path = Path.Combine(folder, name);
            if (File.Exists(path) || Directory.Exists(path)) return (null, "Str_Status_NewFileExists", name);
            return NewFiles.Make(type, path) == null ? (path, null, "") : (null, "Str_Status_OpFailed", "");
        }
    }
}
