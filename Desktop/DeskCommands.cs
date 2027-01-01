using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;

namespace KillerShell.Desktop
{
    /// <summary>What can be done on the desktop, with the file list's keys and the file list's questions.</summary>
    internal static class DeskCommands
    {
        private static int _asking;

        /// <summary>True while a question from here waits for its answer.</summary>
        internal static bool Asking => _asking > 0;

        private static string Text(string key) => MainWindow.LocStatic(key);

        /// <summary>The same keys as a file list. False for one that means nothing here.</summary>
        internal static bool Run(DeskWindow desk, Key key, ModifierKeys keys)
        {
            const ModifierKeys Ctrl = ModifierKeys.Control, Shift = ModifierKeys.Shift, Alt = ModifierKeys.Alt;
            var icons = Desks.Picked;
            switch (key, keys)
            {
                case (Key.Enter, ModifierKeys.None): Open(desk, icons); break;
                case (Key.Enter, Ctrl | Shift): OpenAsAdministrator(desk, icons); break;
                case (Key.Enter, Alt): Properties(desk, icons); break;
                case (Key.F2, ModifierKeys.None): Rename(desk, icons); break;
                case (Key.F5, ModifierKeys.None): Desks.Ask(); break;
                case (Key.F7, ModifierKeys.None): Edit(icons); break;
                case (Key.F8, ModifierKeys.None): OpenTerminal(); break;
                case (Key.F10, Shift): WindowsMenu(desk, icons); break;
                case (Key.Delete, ModifierKeys.None): Delete(desk, Files(icons), forever: false); break;
                case (Key.Delete, Shift): Delete(desk, Files(icons), forever: true); break;
                case (Key.A, Ctrl): Desks.PickAll(); break;
                case (Key.C, Ctrl): Copy(desk, icons, cut: false); break;
                case (Key.X, Ctrl): Copy(desk, icons, cut: true); break;
                case (Key.V, Ctrl): Paste(desk, null); break;
                case (Key.Z, Ctrl): Undo(desk); break;
                case (Key.Y, Ctrl) or (Key.Z, Ctrl | Shift): Undo(desk, redo: true); break;
                case (Key.C, Ctrl | Shift): CopyPath(desk, icons); break;
                case (Key.N, Ctrl | Shift): NewFolder(desk, null); break;
                case (Key.O, Ctrl | Shift): OpenWith(desk, icons); break;
                case (Key.Escape, ModifierKeys.None): Desks.Unpick(); break;
                default: return false;
            }
            return true;
        }

        internal static string[] Files(IEnumerable<DeskIcon> icons) => [.. icons.Where(icon => icon.IsFile).Select(icon => icon.Item.Path)];

        /// <summary>The one file these commands work on, or null for a folder or a place.</summary>
        internal static string? OneFile(IReadOnlyList<DeskIcon> icons) => icons.Count > 0 && icons[0] is { IsFile: true, IsDirectory: false } icon ? icon.Item.Path : null;

        // Opening.

        internal static void Open(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            foreach (var icon in icons)
            {
                string path = icon.Item.Place == DeskPlace.ControlPanel ? SystemTools.ControlPanel : icon.Item.Path;
                void Ended() => icon.IsStarting = false;
                if (icon.IsDirectory && icon.Item.Place != DeskPlace.ControlPanel ? Starts.OpenOwn(FolderWindow(path), ended: Ended)
                    : Starts.OpenFile(path, () => ShellOpen.Open(path), () => Say(desk, "Str_Status_ShellFailed", path), ended: Ended)) icon.IsStarting = true;
            }
        }

        private static string FolderWindow(string path) => "--cwd " + Quoted(path);

        internal static void OpenFolder(string path) => BarMenu.Start("--new-window " + FolderWindow(path));

        internal static void OpenAsAdministrator(DeskWindow desk, IReadOnlyList<DeskIcon> icons) { if (OneFile(icons) is { } file) Start(desk, file, "runas"); }

        internal static void Edit(IReadOnlyList<DeskIcon> icons) { if (OneFile(icons) is { } file) BarMenu.Start("--new-window --edit " + Quoted(file)); }

        internal static void OpenWith(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            if (OneFile(icons) is not { } file) return;
            OffTheBeat(() =>
            {
                try { using (Process.Start(SystemTools.Rundll32, "shell32.dll,OpenAs_RunDLL " + file)) { } }   // the rest of the line is the path, without quotes
                catch (System.ComponentModel.Win32Exception) { desk.Dispatcher.BeginInvoke(new Action(() => Say(desk, "Str_Status_ShellFailed"))); }
            });
        }

        /// <summary>A launch can sit for a long time on Windows' permission prompt or a share that is away. The keeper
        /// ends a bar whose own thread goes quiet, so launches happen on another.</summary>
        internal static void OffTheBeat(Action launch)
        {
            var thread = new Thread(() => launch()) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        private static int _working;

        private static IDisposable Working()
        {
            var busy = DesktopSession.Busy();
            _working++;
            busy.Set();
            return new Done(() =>
            {
                if (--_working == 0) busy.Reset();
                busy.Dispose();
            });
        }

        private sealed class Done(Action done) : IDisposable
        {
            public void Dispose() => done();
        }

        internal static void OpenTerminal()
            => BarMenu.Start("--new-window --terminal-profile " + TerminalProfileStore.ForFolder(Desks.Folders().Mine).HandoffToken() + " --cwd " + Quoted(Desks.Folders().Mine));

        private static void Start(DeskWindow desk, string path, string? verb = null)
        {
            OffTheBeat(() =>
            {
                if (ShellOpen.Open(path, verb) == ShellOpenResult.Failed) desk.Dispatcher.BeginInvoke(new Action(() => Say(desk, "Str_Status_ShellFailed", path)));
            });
        }

        private static string Quoted(string path) => MainWindow.QuoteToken(MainWindow.TrimForArg(path));

        internal static void Properties(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            if (icons.FirstOrDefault(icon => icon.IsFile) is { } icon && !ShellContextMenu.ShowProperties(icon.Item.Path)) Say(desk, "Str_Status_ShellFailed");
        }

        internal static void WindowsMenu(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            string[] files = Files(icons);
            if (files.Length == 0) return;
            // Windows has one menu for things in one folder, and the desktop is two.
            if (!ShellContextMenu.SupportsSelection(files)) Say(desk, "Str_Status_ShellSelectionNeedsOneFolder");
            else if (!ShellContextMenu.Show(desk, files)) Say(desk, "Str_Status_ShellFailed");
            Desks.Ask();
        }

        // The clipboard.

        internal static void Copy(DeskWindow desk, IReadOnlyList<DeskIcon> icons, bool cut)
        {
            string[] files = Files(icons);
            if (files.Length > 0 && !FileClipboard.Put(files, cut)) Say(desk, "Str_Status_ClipboardBusy");
        }

        internal static void CopyPath(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            string[] files = Files(icons);
            if (files.Length == 0) return;
            try { Clipboard.SetDataObject(string.Join(Environment.NewLine, files), true); }
            catch (System.Runtime.InteropServices.ExternalException) { Say(desk, "Str_Status_ClipboardBusy"); }
        }

        internal static void Paste(DeskWindow desk, DeskSpot? spot)
        {
            if (FileClipboard.Read(out bool cut) is not { } files) Say(desk, "Str_Status_ClipboardBusy");
            else if (files.Length > 0) Copy(desk, files, Desks.Folders().Mine, cut, spot);
        }

        // Files.

        /// <summary>Files dropped on the desktop or on one of its folders.</summary>
        internal static void Bring(DeskWindow desk, string[] files, string target, bool move, DeskSpot? spot)
        {
            // What is here already only moves over.
            var (here, coming) = (files.Where(IsHere).ToArray(), files.Where(file => !IsHere(file)).ToArray());
            if (here.Length > 0 && spot != null) Desks.Land(here, spot, desk.Area(Desks.IconSize));
            if (coming.Length > 0) Copy(desk, coming, target, move, spot);
            bool IsHere(string file) => DeskFiles.SameFolder(Path.GetDirectoryName(file) ?? "", target);
        }

        /// <summary>Files another program dropped without a place on disk (Services/DroppedContents.cs).</summary>
        internal static void BringContents(DeskWindow desk, DroppedContents.Saved? saved, string target, DeskSpot? spot)
        {
            if (saved == null) { Say(desk, "Str_Status_OpFailed"); return; }
            try
            {
                if (saved.Top.Length == 0) Say(desk, "Str_Status_OpFailed", VisibleName.PathList(saved.Failed, 8));
                else Copy(desk, saved.Top, target, move: false, spot, saved.Failed);
            }
            finally { saved.Discard(); }
        }

        private static void Copy(DeskWindow desk, string[] files, string target, bool move, DeskSpot? spot, string[]? missing = null)
        {
            if (files.Any(file => Directory.Exists(file) && FileDrag.IsInside(target, file))) { Say(desk, "Str_Status_DropIntoSelf"); return; }
            FileOpResult result;
            using (Working()) result = FileOpDialog.CopyOrMove(desk, files, target, move);
            MainWindow.Undoable.Push(move ? UndoKind.Move : UndoKind.Copy, result.Changes);
            if (DeskFiles.SameFolder(target, Desks.Folders().Mine))
            {
                if (spot != null) Desks.Land(result.SucceededTargets, spot, desk.Area(Desks.IconSize));
                Desks.Pick(result.SucceededTargets.FirstOrDefault());
            }
            Desks.Ask();
            foreach (string name in missing ?? []) result.Failed.Add((name, ""));
            Report(desk, result);
        }

        internal static async void Delete(DeskWindow desk, string[] files, bool forever)
        {
            if (files.Length == 0) return;
            if (files.Any(FileOps.IsWhole)) { Say(desk, "Str_Status_OpFailed"); return; }
            if (forever)
            {
                if (!Agreed(desk, Text("Str_Dlg_DeleteMsg"), files, out _, careful: true)) return;
                FileOpResult deleted;
                using (Working()) deleted = FileOpDialog.Delete(desk, files);
                Report(desk, deleted);
                Desks.Ask();
                return;
            }
            if (MainWindow.ConfirmFolderDelete && files.Any(Directory.Exists))
            {
                if (!Agreed(desk, Text("Str_Dlg_RecycleFolderMsg"), files, out bool never, Text("Str_Chk_DontAskAgain"))) return;
                if (never) App.SetSetting("ConfirmFolderDelete", "0");   // this process's own settings are read only (Bars.LoadLook)
            }
            var since = DateTime.UtcNow;
            FileOpResult result;
            using (Working()) result = await Task.Run(() => { using (FileJob.Begin()) return ShellOperation.OnShellThread(() => FileOps.Recycle(files)); });
            MainWindow.Undoable.Push(UndoKind.Delete, [.. files.Where(p => !File.Exists(p) && !Directory.Exists(p)).Select(p => FileChange.Recycled(p.TrimEnd('\\'), since))]);
            Desks.Ask();
            if (!result.AccessDenied) { Report(desk, result); return; }
            if (Agreed(desk, Text("Str_Dlg_DeleteDeniedMsg"), files, out _, confirm: "Str_Btn_RetryAdmin"))
                MainWindow.RecycleElevated(files, (key, args) => desk.Dispatcher.BeginInvoke(new Action(() => Say(desk, string.Format(Text(key), args), ""))));
        }

        internal static void Rename(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            if (icons.Count(icon => icon.IsFile) > 1) { RenameSeveral(desk, icons); return; }
            if (icons.FirstOrDefault(icon => icon.IsFile)?.Item.Path is not { } path) return;
            AskForName(desk, path, out var changes);
            MainWindow.Undoable.Push(UndoKind.Rename, changes);
        }

        private static void RenameSeveral(DeskWindow desk, IReadOnlyList<DeskIcon> icons)
        {
            List<BatchItem> items = [.. icons.Where(icon => icon.IsFile).Select(icon => new BatchItem(icon.Item.Path, icon.IsDirectory))];
            IReadOnlyList<string>? names = null;
            Ask(() => names = RenameDialog.ForSeveral(desk, items, path => File.Exists(path) || Directory.Exists(path)));
            if (names == null) return;
            FileOpResult result;
            using (Working()) using (FileJob.Begin()) result = BatchRename.Run(items, names, FileOps.Rename);
            foreach (var change in result.Changes) { Nicknames.Move(change.From, change.To); Desks.Renamed(change.From, change.To); }
            MainWindow.Undoable.Push(UndoKind.Rename, result.Changes);
            Desks.Ask();
            if (result.Succeeded == 0 && result.Failed.Count > 0) Say(desk, string.Format(Text("Str_Status_RenameFailed"), MainWindow.LocReason(result.Failed[0].Error)), "");
            else Report(desk, result);
        }

        private static string? AskForName(DeskWindow desk, string path, out IReadOnlyList<FileChange> changes)
        {
            changes = [];
            var dialog = new RenameDialog(Path.GetFileName(path)) { Owner = desk };
            Ask(() => dialog.ShowDialog());
            if (!dialog.Confirmed) return null;
            var done = RenameOver.Give(path, dialog.NewName, (file, forGood) =>
            {
                bool agreed = false;
                Ask(() => agreed = MainWindow.MayReplace(desk, file, forGood));
                return agreed;
            }, MainWindow.Bin, MainWindow.RecycleQuietly);
            changes = done.Changes;
            if (done.Reason != null) Say(desk, string.Format(Text("Str_Status_RenameFailed"), MainWindow.LocReason(done.Reason)), "");
            if (done.Renamed is not { } renamed) return null;
            Nicknames.Move(path, renamed);
            Desks.Renamed(path, renamed);
            Desks.Pick(renamed);
            Desks.Ask();
            return renamed;
        }

        internal static void NewFolder(DeskWindow desk, DeskSpot? spot)
        {
            if (FileOps.NewFolder(Desks.Folders().Mine, Text("Str_Fo_NewFolderName")) is not { } made) { Say(desk, "Str_Status_OpFailed"); return; }
            if (spot != null) Desks.Land([made], spot, desk.Area(Desks.IconSize));
            Desks.Pick(made);
            Desks.Ask();
            MainWindow.Undoable.Push(UndoKind.NewFolder, [FileChange.Made("", AskForName(desk, made, out _) ?? made)]);   // making and naming it is one thing to undo
        }

        internal static void NewFile(DeskWindow desk, NewFileType type, DeskSpot? spot)
        {
            (string? Path, string? Problem, string About) made = default;
            Ask(() => made = MainWindow.AskForNewFile(desk, Desks.Folders().Mine, type));
            if (made.Problem != null) Say(desk, string.Format(Text(made.Problem), made.About), "");
            else if (made.Path != null) Show(desk, made.Path, spot);
        }

        internal static void NewShortcut(DeskWindow desk, DeskSpot? spot)
        {
            string folder = Desks.Folders().Mine;
            ShortcutAim? aim = null;
            Ask(() => aim = RenameDialog.ForShortcut(desk, folder));
            if (aim == null) return;
            string path = Path.Combine(folder, NewFiles.FreeName(folder, aim.Name));
            if (NewFiles.MakeShortcut(aim, path) != null) Say(desk, "Str_Status_OpFailed");
            else Show(desk, path, spot);
        }

        /// <summary>Puts a new file's icon where the menu was opened, and makes it the one thing to undo.</summary>
        private static void Show(DeskWindow desk, string path, DeskSpot? spot)
        {
            MainWindow.PushNewFile(path);
            if (spot != null) Desks.Land([path], spot, desk.Area(Desks.IconSize));
            Desks.Pick(path);
            Desks.Ask();
        }

        internal static void Undo(DeskWindow desk, bool redo = false)
        {
            if (MainWindow.Undoable.Take(redo) is not { } step) return;
            FileOpResult result;
            using (Working()) result = FileOpDialog.Undo(desk, step, MainWindow.Bin, redo);
            MainWindow.Undoable.Settle(step, result, redo);
            if (step.Kind == UndoKind.Rename)
                foreach (var change in FileUndo.WentBack(step, result)) {Nicknames.Move(change.To, change.From); Desks.Renamed(change.To, change.From); }
            Desks.Ask();
            if (result.Failed.Count > 0) Say(desk, string.Format(Text(redo ? "Str_Status_RedoPartly" : "Str_Status_UndoPartly"), result.Succeeded.ToString("N0"), result.Failed.Count.ToString("N0")), "");
        }

        internal static async void EmptyBin(DeskWindow desk)
        {
            try
            {
                var items = await Task.Run(MainWindow.Bin.List);
                if (items.Count == 0 || !Agreed(desk, Text("Str_Dlg_BinEmptyMsg"), [.. items.Select(item => item.OriginalPath)], out _, careful: true)) return;
                if (!await Task.Run(MainWindow.Bin.Empty)) Say(desk, "Str_Status_OpFailed");
            }
            catch (IOException) { Say(desk, "Str_Status_OpFailed"); }
        }

        // Asking and telling. There is no status line here, so only what went wrong is said.

        private static void Report(DeskWindow desk, FileOpResult result)
        {
            if (result.IntoItself) Say(desk, "Str_Status_DropIntoSelf");
            else if (result.Failed.Count > 0)
                Say(desk, string.Format(Text("Str_Status_OpPartial"), result.Succeeded.ToString("N0"), result.Failed.Count.ToString("N0")), VisibleName.PathList(result.Failed.Select(failed => failed.Path), 8));
        }

        private static bool Agreed(DeskWindow desk, string question, string[] files, out bool box, string? boxText = null, string confirm = "Str_Btn_Delete", bool careful = false)
        {
            var dialog = new ConfirmDialog(string.Format(question, files.Length.ToString("N0")), VisibleName.PathList(files, 8), Text(confirm), check1Label: boxText) { Owner = desk };
            if (careful) dialog.DefaultToCancel();   // there is no undo behind this one
            else if (confirm == "Str_Btn_Delete") dialog.Destructive();
            Ask(() => dialog.ShowDialog());
            box = dialog.Check1Checked;
            return dialog.Confirmed;
        }

        private static void Say(DeskWindow desk, string key) => Say(desk, Text(key), "");

        private static void Say(DeskWindow desk, string what, string about)
            => Ask(() => new ConfirmDialog(Text(what), about, Text("Str_Btn_OK"), notice: true) { Owner = desk }.ShowDialog());

        private static void Ask(Action show)
        {
            _asking++;
            try { show(); }
            finally { _asking--; }
        }
    }
}
