using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // Phones and cameras as listings. Partial of MainWindow.
    //
    // Nothing on a device is on disk, so every file command that checks the disk first leaves it alone. What does work goes
    // through the device service: open, copy either way, rename, new folder and delete. Anything else says to copy it first.
    public partial class MainWindow
    {
        /// <summary>The devices this window works with. Tests put made-up ones here.</summary>
        internal static IPortableDevices Devices { get; set; } = new PortableDevices();

        private static bool InDevice(FilePane pane) => pane.Active is { IsBrowsing: true } tab && DevicePath.Is(tab.CurrentFolder);

        private List<string> DeviceSelection() => [.. FilesForCommand(_menuSeed).Where(DevicePath.Is)];

        /// <summary>For a command that needs a file on disk. True when there is none here, and the footer has said what to do.</summary>
        private bool OnlyOnDevice()
        {
            if (!InDevice(Pane) && DeviceSelection().Count == 0) return false;
            SetTabStatusKey(_active, "Str_Device_CopyFirst");
            return true;
        }

        // Every other command on the file list is refused, so one added later can't act on a device by accident.
        private static readonly HashSet<string> DeviceCommands =
        [
            nameof(MenuOpen_Click), nameof(MenuOpenShift_Click), nameof(MenuOpenNewTab_Click),nameof(MenuCopy_Click), nameof(MenuPaste_Click), nameof(MenuRename_Click), nameof(MenuDelete_Click),
            nameof(MenuNewFolder_Click), nameof(MenuCopyPath_Click), nameof(MenuCopyName_Click), nameof(MenuCopyFolder_Click),
        ];

        internal static bool WorksOnDevice(string command) => DeviceCommands.Contains(command);

        private static List<SearchResult> DeviceRows(string folder, IEnumerable<DeviceEntry> entries)
            => [.. entries.Select((entry, order) => new SearchResult
            {
                FilePath    = DevicePath.Combine(folder, entry.Name),
                FileName    = entry.Name,
                Directory   = DevicePath.Shown(folder),
                IsDirectory = entry.IsFolder,
                SizeBytes   = entry.IsFolder ? 0 : entry.Size,
                Modified    = entry.Modified,
                Seq         = order,
            })];

        // ── The list of devices ──────────────────────────────────

        private static IReadOnlyList<string> _devices = [];   // the last ones Windows listed
        private bool _findingDevices, _findDevicesAgain;
        private DispatcherTimer? _devicesDebounce;

        /// <summary>The devices as rows of This PC, after its drives.</summary>
        private static List<SearchResult> DevicesInThisPc()
            => DemoMode ? [] : [.. _devices.Select((name, order) => new SearchResult { FilePath = DevicePath.Root + name, FileName = name, IsDirectory = true, Seq = 1000 + order })];

        private static IEnumerable<FolderNode> DeviceNodes()
            => DemoMode ? [] : _devices.Select(name => new FolderNode(DevicePath.Root + name, name, mayHaveChildren: false, isDrive: true));

        /// <summary>Has Windows tell this window when a phone or camera is plugged in or taken out (Drives.cs OnDeviceChange), and lists the ones already here.</summary>
        private void WatchForDevices()
        {
            if (DemoMode) return;
            var filter = new DeviceInterface { Size = Marshal.SizeOf<DeviceInterface>(), Type = DeviceTypeInterface, Class = PortableDevices.InterfaceClass };
            var notification = RegisterDeviceNotificationW(new WindowInteropHelper(this).Handle, ref filter, 0);
            if (notification != IntPtr.Zero) Closed += (_, _) => UnregisterDeviceNotification(notification);
            FindDevices();
        }

        private const int DeviceTypeInterface = 5;

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceInterface { public int Size, Type, Reserved; public Guid Class; public int Name; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr RegisterDeviceNotificationW(IntPtr window, ref DeviceInterface filter, uint flags);

        // A phone announces itself before Windows can list it, and more than once.
        private void DevicesChanged()
        {
            if (_devicesDebounce == null)
            {
                _devicesDebounce = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromSeconds(1) };
                _devicesDebounce.Tick += (_, _) => { _devicesDebounce!.Stop(); FindDevices(); };
            }
            _devicesDebounce.Stop();
            _devicesDebounce.Start();
        }

        /// <summary>Asks Windows what is plugged in. This PC shows the last answer meanwhile, because a device can take seconds.</summary>
        internal async void FindDevices()
        {
            if (DemoMode) return;
            _findDevicesAgain = true;
            if (_findingDevices) return;
            _findingDevices = true;
            IReadOnlyList<string>? found = null;
            try
            {
                while (_findDevicesAgain)
                {
                    _findDevicesAgain = false;
                    found = await AskDevices(Devices);
                }
            }
            finally { _findingDevices = false; }
            if (found == null || found.SequenceEqual(_devices, StringComparer.OrdinalIgnoreCase)) return;

            _devices = found;
            // This runs from a timer as a device comes and goes, so nothing it meets may reach the dispatcher.
            try
            {
                if (_treeOpen) LoadDriveRoots();   // FolderTree.cs
                foreach (var pane in LivePanes().ToList())
                {
                    if (pane.Active is not { IsBrowsing: true } tab) continue;
                    bool gone = DevicePath.Is(tab.CurrentFolder) && !found.Contains(DevicePath.Parts(tab.CurrentFolder)[0], StringComparer.OrdinalIgnoreCase);
                    if (gone || IsThisPc(tab.CurrentFolder)) await ListInPane(pane, ThisPc, keepSelection: !gone);   // Browse.cs
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException or InvalidOperationException) { }
        }

        /// <summary>What is plugged in, or null when the device layer fails: a phone pulled mid-question throws more than IOException.</summary>
        internal static async Task<IReadOnlyList<string>?> AskDevices(IPortableDevices devices)
        {
            try { return await Task.Run(() => devices.Devices()); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or COMException or InvalidOperationException) { return null; }
        }

        // ── The card ─────────────────────────────────────────────

        private void FillDeviceCard(ContextMenu card, List<SearchResult> rows)
        {
            bool items = rows.Count > 0 && rows.All(row => DevicePath.IsItem(row.FilePath));
            bool inside = InDevice(Pane), holds = inside && DevicePath.CanHold(_active.CurrentFolder);
            KillerFamily.Controls.CardTile Tile(string id, int glyph, string captionKey, string? shownKey, string keys, Action run, bool enabled = true)
                => CardMenus.Tile(id, glyph, captionKey, shownKey, keys, () => AfterMenuCloses(run), enabled);
            KillerFamily.Controls.CardTile[] create =
            [
                Tile("paste", 0xE77F, "Str_Menu_Paste", "Str_Card_Paste", "Ctrl+V", PasteIntoCurrentFolder, holds),
                Tile("newfolder", 0xE8F4, "Str_Menu_NewFolder", null, "Ctrl+Shift+N", NewFolderHere, holds),
            ];
            var header = ResultCardHeader(rows);
            if (rows.Count == 0)
            {
                card.Items.Add(CardMenus.HeaderSlot(card, header));
                card.Items.Add(CardMenus.Tiles(card, create));
                return;
            }
            card.Items.Add(CardMenus.HeaderSlot(card, header, Loc("Str_Menu_Delete"), "Delete", () => AfterMenuCloses(() => DeleteSelection(permanent: true)), deleteEnabled: items));
            var open = Tile("open", 0xE8E5, "Str_Btn_Open", null, "Enter", () => MenuOpen_Click(this, new RoutedEventArgs()));
            var path = Tile("copypath", 0xE8C8, "Str_Menu_CopyPath", "Str_Storage_CopyPath", "Ctrl+Shift+C", () => MenuCopyPath_Click(this, new RoutedEventArgs()));
            if (!inside) { card.Items.Add(CardMenus.Tiles(card, [open, path])); return; }   // the device itself, in This PC
            card.Items.Add(CardMenus.Tiles(card,
            [
                open,
                Tile("copy", 0xE8C8, "Str_Menu_Copy", "Str_Card_Copy", "Ctrl+C", CopySelection, rows.All(row => DevicePath.CanHold(row.FilePath))),
                Tile("rename", 0xE8AC, "Str_Menu_Rename", "Str_Card_Rename", "F2", RenameSelection, items),
            ], create, [path]));
        }

        /// <summary>The sidebar's card for a device. A terminal or a storage scan has nowhere to point.</summary>
        private void FillDeviceTreeCard(ContextMenu card, string path)
        {
            KillerFamily.Controls.CardTile Tile(string id, int glyph, string captionKey, string? shownKey, string keys, Action run)
                => CardMenus.Tile(id, glyph, captionKey, shownKey, keys, () => AfterMenuCloses(run));
            card.Items.Add(CardMenus.Tiles(card,
            [
                Tile("newtab", 0xE710, "Str_Menu_OpenInNewTab", null, "Ctrl+Enter", () => OpenFolderInNewTab(path)),
                Tile("copypath", 0xE8C8, "Str_Menu_CopyPath", "Str_Storage_CopyPath", "Ctrl+Shift+C", () => PutOnClipboard(DevicePath.Shown(path), "Str_Status_Copied", "1")),
            ]));
        }

        // ── Opening ──────────────────────────────────────────────

        /// <summary>Opens a copy, since no program can open a file that isn't on disk. Changes to the copy stay here.</summary>
        private async Task OpenFromDevice(SearchResult row)
        {
            var tab = _active;
            var window = new WindowInteropHelper(this).Handle;
            SetTabStatusKey(tab, "Str_Fo_Copying");
            try
            {
                string folder = Path.Combine(AppTemp.Root(), "KillerShell", "device", Guid.NewGuid().ToString("N")[..8]);
                Directory.CreateDirectory(folder);
                var result = await Task.Run(() => Devices.Copy([row.FilePath], folder, window));
                if (Directory.GetFiles(folder) is { Length: 1 } copies && result.Succeeded == 1)
                {
                    SetTabStatus(tab, string.Empty);
                    ReportShellOpen(tab, OpenAssociatedPath(copies[0]));   // ResultsMenu.cs
                    return;
                }
                Directory.Delete(folder, recursive: true);
                ReportResult(result, tab);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { SetTabStatusKey(tab, "Str_Status_OpFailed"); }
        }

        // ── Copying ──────────────────────────────────────────────

        // Plain text under a format of our own: other programs can't read these paths, and nothing is rebuilt from what one put there.
        private const string DeviceFormat = "KillerShell.DevicePaths";

        internal static DataObject DeviceData(IEnumerable<string> paths)
        {
            var data = new DataObject();
            data.SetData(DeviceFormat, new MemoryStream(Encoding.UTF8.GetBytes(string.Join("\n", paths) + "\0")));   // what arrives can be longer than what was sent
            return data;
        }

        internal static string[] DevicePathsIn(IDataObject? data)
            => data != null && data.GetDataPresent(DeviceFormat) && data.GetData(DeviceFormat) is MemoryStream stream
                ? [.. Encoding.UTF8.GetString(stream.ToArray()).Split('\0')[0].Split('\n').Where(DevicePath.CanHold)]
                : [];

        private void PutDevicesOnClipboard(List<string> paths)
        {
            if (!paths.All(DevicePath.CanHold)) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }   // a whole phone
            try
            {
                Clipboard.SetDataObject(DeviceData(paths), true);
                SetTabStatusKey(_active, "Str_Status_CopiedFiles", paths.Count.ToString("N0"));
            }
            catch (System.Runtime.InteropServices.ExternalException) { SetTabStatusKey(_active, "Str_Status_ClipboardBusy"); }
        }

        /// <summary>A paste that comes from a device or goes to one. False when it is neither. A cut is copied, so nothing is lost if the cable comes out.</summary>
        private bool PastedWithDevice()
        {
            string[] sources;
            try
            {
                sources = DevicePathsIn(Clipboard.GetDataObject());
                if (sources.Length == 0)
                {
                    if (!InDevice(Pane)) return false;
                    sources = [.. Clipboard.GetFileDropList().Cast<string>()];
                }
            }
            catch (System.Runtime.InteropServices.ExternalException) { SetTabStatusKey(_active, "Str_Status_ClipboardBusy"); return true; }

            string? target = InDevice(Pane) ? DevicePath.CanHold(_active.CurrentFolder) ? _active.CurrentFolder : null : TargetFolder();
            if (target == null) SetTabStatusKey(_active, InDevice(Pane) ? "Str_Status_OpFailed" : "Str_Status_PasteNeedsFolder");
            else if (sources.Length > 0) _ = CopyWithDevice(sources, target);
            return true;
        }

        private Task CopyWithDevice(string[] sources, string target)
        {
            if (sources.Any(source => (target + "\\").StartsWith(source + "\\", StringComparison.OrdinalIgnoreCase)))
            {
                SetTabStatusKey(_active, "Str_Status_DropIntoSelf");
                return Task.CompletedTask;
            }
            var window = new WindowInteropHelper(this).Handle;
            SetTabStatusKey(_active, "Str_Fo_Copying");
            return ChangeDevice(() => Devices.Copy(sources, target, window), target);
        }

        private async Task ChangeDevice(Func<FileOpResult> change, string folder)
        {
            var tab = _active;
            try
            {
                var result = await Task.Run(change);
                await ListAgain([folder]);   // RecycleBinView.cs
                if (!DevicePath.Is(folder)) _ = RefreshTreeAsync();   // FolderTree.cs
                ReportResult(result, tab);
            }
            catch (IOException) { SetTabStatusKey(tab, "Str_Status_OpFailed"); }
        }

        // ── Dragging ─────────────────────────────────────────────

        private void DragFromDevice(List<string> paths)
        {
            if (paths.All(DevicePath.CanHold)) DragDrop.DoDragDrop(Pane, DeviceData(paths), DragDropEffects.Copy);
        }

        /// <summary>A drag that comes from a device or is over one. Target is null where it can't land.</summary>
        private bool DragWithDevice(DragEventArgs e, out string[] sources, out string? target)
        {
            var under = e.OriginalSource as DependencyObject;
            sources = DevicePathsIn(e.Data);
            target = null;
            var pane = PaneUnder(under);
            var row = DataFor(ItemUnder(under));
            bool over = FolderNodeUnder(under) is { } node ? DevicePath.Is(node.Path) : DevicePath.Is(row?.FilePath) || (pane != null && InDevice(pane));
            if (sources.Length == 0 && !over) return false;

            if (over)
            {
                if (sources.Length == 0) sources = e.Data.GetData(DataFormats.FileDrop) as string[] ?? [];
                string? into = row is { IsDirectory: true } ? row.FilePath : pane?.Active.CurrentFolder;
                target = DevicePath.CanHold(into) ? into : null;
            }
            else if (!OverBin(under)) target = DropTarget(e);   // ResultsInteraction.cs

            string? place = target;
            if (sources.Length == 0 || sources.Any(source => DevicePath.Is(source) && string.Equals(DevicePath.ParentOf(source), place, StringComparison.OrdinalIgnoreCase))) target = null;
            return true;
        }

        // ── Changing ─────────────────────────────────────────────

        private void DeleteFromDevice(List<string> paths)
        {
            if (!paths.All(DevicePath.IsItem)) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }   // a phone or its storage
            var dialog = new ConfirmDialog(string.Format(Loc("Str_Dlg_DeleteMsg"), paths.Count.ToString("N0")),
                VisibleName.PathList(paths.Select(DevicePath.Shown), 8), Loc("Str_Btn_Delete")) { Owner = this };
            dialog.DefaultToCancel();   // there is no undo behind this one
            dialog.ShowDialog();
            if (dialog.Confirmed) _ = ChangeDevice(() => Devices.Delete(paths), DevicePath.ParentOf(paths[0])!);
        }

        private async Task RenameOnDevice(string path)
        {
            if (!DevicePath.IsItem(path)) { SetTabStatusKey(_active, "Str_Status_OpFailed"); return; }
            var tab = _active;
            string old = DevicePath.Parts(path).Last();
            var dialog = new RenameDialog(old) { Owner = this };
            dialog.ShowDialog();
            string name = dialog.NewName;
            if (!dialog.Confirmed || name == old) return;
            string? error = await Task.Run(() => Devices.Rename(path, name));
            if (error != null) { SetTabStatusKey(tab, "Str_Status_RenameFailed", LocReason(error)); return; }
            await ListAgain([DevicePath.ParentOf(path)!]);
        }

        private async Task RenameSeveralOnDevice(List<string> paths)
        {
            var tab = _active;
            if (!paths.All(DevicePath.IsItem)) { SetTabStatusKey(tab, "Str_Status_OpFailed"); return; }
            var items = Listed(paths);   // FileCommands.cs
            var there = new HashSet<string>(tab.Results.Select(row => row.FilePath), StringComparer.OrdinalIgnoreCase);
            if (RenameDialog.ForSeveral(this, items, there.Contains) is not { } names) return;
            var result = await Task.Run(() => BatchRename.Run(items, names, Devices.Rename));
            await ListAgain([DevicePath.ParentOf(paths[0])!]);
            ReportRenamed(result, tab);
        }

        private async Task NewFolderOnDevice()
        {
            var tab = _active;
            string folder = tab.CurrentFolder;
            if (!DevicePath.CanHold(folder)) { SetTabStatusKey(tab, "Str_Status_OpFailed"); return; }
            string name = PortableDevices.Distinct([.. tab.Results.Select(row => row.FileName), Loc("Str_Fo_NewFolderName")]).Last();
            try
            {
                if (!await Task.Run(() => Devices.NewFolder(folder, name))) { SetTabStatusKey(tab, "Str_Status_OpFailed"); return; }
            }
            catch (IOException) { SetTabStatusKey(tab, "Str_Status_OpFailed"); return; }
            await ListAgain([folder]);
            if (ReferenceEquals(tab, _active)) await RenameOnDevice(DevicePath.Combine(folder, name));   // straight into naming it, as on disk
        }
    }
}
