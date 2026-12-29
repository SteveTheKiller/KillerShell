using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Shell
{
    // Drives coming and going. Partial of MainWindow.
    //
    // Watching a folder keeps its drive open, so a window that only had a USB stick on screen would be the program that
    // stops it from being ejected, here or from the Windows tray. Windows will ask first, but only a program that has
    // registered an open handle on the drive. So one handle is kept on each drive being watched, and when Windows asks,
    // it and the watchers are closed. They come back if the drive ends up staying.
    public partial class MainWindow
    {
        internal static IDriveEjector Ejector { get; set; } = new DriveEject();

        // ── Eject ────────────────────────────────────────────────

        /// <summary>The drive this path is the top of, when it's one that can be ejected.</summary>
        private static string? EjectableDrive(string? path)
            => path is { Length: 3 } && path[1] == ':' && !DemoMode && Ejector.CanEject(path) ? path : null;

        internal async Task EjectDrive(string root)
        {
            var tab = _active;
            string name;
            try { name = FolderNode.DriveLabel(new DriveInfo(root)); }
            catch (ArgumentException) { return; }

            while (true)
            {
                SetTabStatusKey(tab, "Str_Status_Ejecting", name);
                var result = await Task.Run(() => Ejector.Eject(root));
                if (result.Done) { SetTabStatusKey(tab, "Str_Status_Ejected", name); return; }

                SetTabStatusKey(tab, "Str_Status_EjectBusy", name);
                string detail = result.Holders.Count > 0 ? string.Format(Loc("Str_Eject_HeldBy"), string.Join(", ", result.Holders)) : Loc("Str_Eject_HeldByUnknown");
                var dialog = new ConfirmDialog(string.Format(Loc("Str_Status_EjectBusy"), name), detail, Loc("Str_Btn_TryAgain")) { Owner = this };
                dialog.ShowDialog();
                if (!dialog.Confirmed) return;
            }
        }

        // ── Letting go when Windows asks ─────────────────────────

        private sealed class HeldDrive(string root, SafeFileHandle handle)
        {
            internal string Root { get; } = root;
            internal SafeFileHandle Handle { get; } = handle;
        }

        private readonly Dictionary<IntPtr, HeldDrive> _heldDrives = [];   // by the notification Windows answers with
        private DispatcherTimer? _drivesDebounce;

        /// <summary>Keeps one registered handle on each local drive that something here is watching.</summary>
        private void HoldWatchedDrives()
        {
            var window = new WindowInteropHelper(this).Handle;
            if (window == IntPtr.Zero) return;
            var wanted = new HashSet<string>(_treeWatchers.Keys.Append(_watcher?.Path).Concat(LivePanes().Select(pane => pane.Sizing?.Folder ?? pane.SelectedFolder?.Folder)).Select(DriveThatCanLeave).OfType<string>(), StringComparer.OrdinalIgnoreCase);

            foreach (var held in _heldDrives.Where(each => each.Value.Handle.IsClosed || !wanted.Contains(each.Value.Root)).ToList()) Forget(held.Key);
            foreach (string root in wanted.Where(root => _heldDrives.Values.All(held => !string.Equals(held.Root, root, StringComparison.OrdinalIgnoreCase))))
            {
                SafeFileHandle? handle = CreateFileW(root, FileReadAttributes, 7, IntPtr.Zero, 3, FileFlagBackupSemantics, IntPtr.Zero);
                try
                {
                    if (handle.IsInvalid) continue;
                    var filter = new DeviceHandle { Size = Marshal.SizeOf<DeviceHandle>(), Type = DeviceTypeHandle, Handle = handle.DangerousGetHandle() };
                    var notification = RegisterDeviceNotificationW(window, ref filter, 0);
                    if (notification == IntPtr.Zero) continue;
                    _heldDrives[notification] = new(root, handle);
                    handle = null;   // kept
                }
                finally { handle?.Dispose(); }
            }
        }

        private static string? DriveThatCanLeave(string? folder)
        {
            if (folder is not { Length: >= 3 } || folder[1] != ':') return null;
            string root = folder.Substring(0, 2) + "\\";
            if (string.Equals(root, Path.GetPathRoot(Environment.SystemDirectory), StringComparison.OrdinalIgnoreCase)) return null;
            return new DriveInfo(root).DriveType is DriveType.Removable or DriveType.Fixed ? root : null;
        }

        private void Forget(IntPtr notification)
        {
            UnregisterDeviceNotification(notification);
            _heldDrives[notification].Handle.Dispose();
            _heldDrives.Remove(notification);
        }

        /// <summary>WM_DEVICECHANGE, from ExtrasWndProc (Chrome.Extras.cs).</summary>
        private void OnDeviceChange(int change, IntPtr data)
        {
            if (data == IntPtr.Zero) return;
            int type = Marshal.ReadInt32(data, 4);
            if (type == DeviceTypeVolume)
            {
                if (change is DeviceArrival or DeviceRemoveComplete) DrivesChanged();
                return;
            }
            if (type == DeviceTypeInterface)
            {
                if (change is DeviceArrival or DeviceRemoveComplete) DevicesChanged();   // DeviceView.cs
                return;
            }
            if (type != DeviceTypeHandle) return;

            var news = Marshal.PtrToStructure<DeviceHandle>(data);
            if (!_heldDrives.TryGetValue(news.Notification, out var held)) return;
            if (change == DeviceQueryRemove || (change == DeviceCustomEvent && news.Event == VolumeLock)) LetGo(held);
            else if (change == DeviceRemoveComplete) Forget(news.Notification);
            else if (change == DeviceQueryRemoveFailed || (change == DeviceCustomEvent && (news.Event == VolumeLockFailed || news.Event == VolumeUnlock))) TakeBack(news.Notification, held);
        }

        private void LetGo(HeldDrive drive)
        {
            StopWatchingDrive(drive.Root);
            drive.Handle.Dispose();
        }

        private void StopWatchingDrive(string root)
        {
            if (_watcher is { } watcher && IsOn(root, watcher.Path)) StopWatching();   // BrowseWatcher.cs
            foreach (var pane in LivePanes().Where(pane => pane.Sizing is { } sizing && IsOn(root, sizing.Folder)))
            {
                pane.Sizing!.Stop(wait: 500);   // FolderSizing.cs: a scan has folders of the drive open
                pane.Sizing = null;
            }
            foreach (var pane in LivePanes().Where(pane => pane.SelectedFolder is { } selected && IsOn(root, selected.Folder))) DropSelectedFolder(pane, wait: 500);
            foreach (string folder in _treeWatchers.Keys.Where(folder => IsOn(root, folder)).ToList())
            {
                DisposeTreeWatcher(_treeWatchers[folder]);                             // TreeWatcher.cs
                _treeWatchers.Remove(folder);
            }
        }

        private void WatchDriveAgain(string root)
        {
            if (_watcher == null && _active is { IsBrowsing: true } tab && IsOn(root, tab.CurrentFolder)) StartWatching(tab.CurrentFolder);
            foreach (var pane in LivePanes().ToList())
            {
                SyncFolderSizes(pane);   // FolderSizing.cs
                if (pane.SelectedFolder == null && pane.ResultsList.SelectedItem is Models.SearchResult { IsDirectory: true }) UpdateDetailsPaneForSelection(pane, animate: false);
            }
            SyncTreeWatchers();
        }

        private void TakeBack(IntPtr notification, HeldDrive drive)
        {
            if (!drive.Handle.IsClosed) return;
            Forget(notification);
            WatchDriveAgain(drive.Root);
        }

        private static bool IsOn(string root, string folder) => folder.StartsWith(root, StringComparison.OrdinalIgnoreCase);

        // ── The list of drives ───────────────────────────────────

        // One stick can bring several volumes, each announced on its own.
        private void DrivesChanged()
        {
            if (DemoMode) return;
            if (_drivesDebounce == null)
            {
                _drivesDebounce = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(300) };
                _drivesDebounce.Tick += async (_, _) => { _drivesDebounce!.Stop(); await ShowDrivesAgain(); };
            }
            _drivesDebounce.Stop();
            _drivesDebounce.Start();
        }

        private async Task ShowDrivesAgain()
        {
            if (_treeOpen) { LoadDriveRoots(); SyncTreeWatchers(); }
            var drives = new HashSet<string>(Environment.GetLogicalDrives(), StringComparer.OrdinalIgnoreCase);
            foreach (var pane in LivePanes().ToList())
            {
                if (pane.Active is not { IsBrowsing: true } tab) continue;
                string folder = tab.CurrentFolder;
                bool gone = folder.Length >= 3 && folder[1] == ':' && !drives.Contains(folder.Substring(0, 2) + "\\");
                if (gone || IsThisPc(folder)) await ListInPane(pane, ThisPc, keepSelection: !gone);   // Browse.cs
            }
        }

        // ── Windows ──────────────────────────────────────────────

        private const int DeviceArrival = 0x8000, DeviceQueryRemove = 0x8001, DeviceQueryRemoveFailed = 0x8002, DeviceRemoveComplete = 0x8004, DeviceCustomEvent = 0x8006;
        private const int DeviceTypeVolume = 2, DeviceTypeHandle = 6;
        private const uint FileReadAttributes = 0x80, FileFlagBackupSemantics = 0x02000000;

        // A card is ejected by locking its volume instead, and Windows announces that the same way.
        private static readonly Guid VolumeLock = new("50708874-c9af-11d1-8fef-00a0c9a06d32");
        private static readonly Guid VolumeLockFailed = new("ae2eed10-0ba8-11d2-8ffb-00a0c9a06d32");
        private static readonly Guid VolumeUnlock = new("9a8c3d68-d0cb-11d1-8fef-00a0c9a06d32");

        [StructLayout(LayoutKind.Sequential)]
        private struct DeviceHandle { public int Size, Type, Reserved; public IntPtr Handle, Notification; public Guid Event; public int NameOffset; public byte Data; }

        [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern IntPtr RegisterDeviceNotificationW(IntPtr window, ref DeviceHandle filter, uint flags);

        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool UnregisterDeviceNotification(IntPtr notification);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);
    }
}
