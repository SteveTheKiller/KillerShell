using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Diagnostics.Eventing.Reader;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using Microsoft.Win32.SafeHandles;

namespace KillerShell.Services
{
    /// <param name="Removable">Windows says this device can be unplugged.</param>
    /// <param name="StaysPut">Windows expects it never to leave: a built-in disk.</param>
    internal sealed record DeviceNode(string Id, bool Removable, bool StaysPut);

    /// <summary>A program Windows logged as the reason a device couldn't be removed.</summary>
    internal sealed record RemovalRefusal(int ProcessId, string Program, string Device);

    /// <param name="Holders">The programs that were in the way. Empty when Windows didn't say.</param>
    internal sealed record EjectResult(bool Done, IReadOnlyList<string> Holders);

    internal interface IDriveEjector
    {
        bool CanEject(string root);
        EjectResult Eject(string root);
    }

    /// <summary>
    /// Safely removes USB drives, and ejects discs, mounted disc images and cards. The system drive, and the one KillerShell itself runs from,
    /// are never offered: some controllers call the system disk removable.
    /// </summary>
    internal sealed class DriveEject : IDriveEjector
    {
        // ── Deciding ────────────────────────────────────────────────────────────────────────────

        /// <summary>The device to eject for a disk, given the disk and what it hangs off, nearest first. Null for a built-in disk.</summary>
        internal static DeviceNode? Target(IReadOnlyList<DeviceNode> chain)
            => chain.Count == 0 || chain[0].StaysPut ? null : chain.FirstOrDefault(device => device.Removable);

        /// <summary>The programs to close, by name. Windows lists itself beside the real one, and nobody can close that.</summary>
        internal static IReadOnlyList<string> Holders(IEnumerable<RemovalRefusal> log, ISet<string> devices, Func<int, string?> friendlyName)
            => [.. log.Where(refusal => refusal.ProcessId != SystemProcess && devices.Contains(refusal.Device))
                      .Select(refusal => friendlyName(refusal.ProcessId) ?? Path.GetFileNameWithoutExtension(refusal.Program))
                      .Distinct(StringComparer.OrdinalIgnoreCase)];

        private const int SystemProcess = 4;

        public bool CanEject(string root)
        {
            try
            {
                var type = new DriveInfo(root).DriveType;
                if (type == DriveType.CDRom) return true;
                if (type is not (DriveType.Removable or DriveType.Fixed) || DiskOf(root) is not { } disk || IsOurs(disk)) return false;
                return Target(Chain(disk)) != null || HoldsACard(type, root);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException) { return false; }
        }

        private static bool HoldsACard(DriveType type, string root) => type == DriveType.Removable && new DriveInfo(root).IsReady;

        private static bool IsOurs(uint disk)
            => new[] { Environment.SystemDirectory, AppDomain.CurrentDomain.BaseDirectory }.Any(path => Path.GetPathRoot(path) is { } root && DiskOf(root) == disk);

        // ── Ejecting ────────────────────────────────────────────────────────────────────────────

        /// <summary>Blocks while Windows asks every program to let go, so never call it on the UI thread: KillerShell is one of those programs.</summary>
        public EjectResult Eject(string root)
        {
            if (!CanEject(root)) return new(false, []);
            var type = new DriveInfo(root).DriveType;
            var chain = type == DriveType.CDRom ? [] : Chain(DiskOf(root)!.Value);
            return Target(chain) is { } device ? EjectDevice(device, chain) : new(EjectMedia(root, type), []);
        }

        private static EjectResult EjectDevice(DeviceNode device, IReadOnlyList<DeviceNode> chain)
        {
            var began = DateTime.UtcNow;
            // The first request can fail while Windows is still writing, so it gets a second one.
            for (int attempt = 0; attempt < 2; attempt++)
            {
                if (attempt > 0) Thread.Sleep(500);
                if (CM_Locate_DevNodeW(out uint node, device.Id, 0) != 0) return new(true, []);   // gone already
                if (CM_Request_Device_EjectW(node, out _, new StringBuilder(MaxId), MaxId, 0) == 0) return new(true, []);
            }
            var devices = new HashSet<string>(chain.TakeWhile(each => each != device).Append(device).Select(each => each.Id), StringComparer.OrdinalIgnoreCase);
            return new(false, Holders(Refusals(began), devices, FriendlyName));
        }

        private static bool EjectMedia(string root, DriveType type)
        {
            using var volume = Open(Device(root), type == DriveType.CDRom ? GenericRead : GenericRead | GenericWrite);
            if (volume.IsInvalid) return false;
            if (type == DriveType.CDRom && ImageBehind(volume) is { } image) return Detach(image);
            bool locked = false;
            for (int attempt = 0; attempt < 10 && !locked; attempt++)
            {
                if (attempt > 0) Thread.Sleep(200);
                locked = Control(volume, FsctlLockVolume);
            }
            // An unlocked card may still be written to. A disc can't be.
            if (!locked && type != DriveType.CDRom) return false;
            Control(volume, FsctlDismountVolume);
            return Control(volume, IoctlStorageEjectMedia);
        }

        // A mounted disc image has no tray. It answers an eject with success and stays, so it has to be detached from its file.

        /// <summary>The file a disc drive is really showing, or null when there's a disc in it.</summary>
        private static string? ImageBehind(SafeFileHandle volume)
        {
            const int size = 4096;
            var buffer = Marshal.AllocHGlobal(size);
            try
            {
                Marshal.WriteInt32(buffer, 0, 2);   // STORAGE_DEPENDENCY_INFO, version 2: then a count, then the entries
                if (GetStorageDependencyInformation(volume, HostVolumes, size, buffer, out _) != 0 || Marshal.ReadInt32(buffer, 4) < 1) return null;
                string? host = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, 8 + 32 + IntPtr.Size));
                string? path = Marshal.PtrToStringUni(Marshal.ReadIntPtr(buffer, 8 + 32 + 3 * IntPtr.Size));
                return host is { Length: > 0 } && path is { Length: > 0 } ? host.TrimEnd('\\') + "\\" + path.TrimStart('\\') : null;
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }

        private static bool Detach(string image)
        {
            var type = new VirtualStorageType { Device = DiscImage, Vendor = new Guid("ec984aec-a0f9-47e9-901f-71415a66345b") };   // Microsoft
            int error = OpenVirtualDisk(ref type, image, AccessRead, 0, IntPtr.Zero, out var disk);
            using (disk) return error == 0 && DetachVirtualDisk(disk, 0, 0) == 0;
        }

        // ── Who was in the way ──────────────────────────────────────────────────────────────────

        // Kernel-PnP writes one of these for each program that kept a device from leaving. Anyone signed in at the PC may read them.
        private static List<RemovalRefusal> Refusals(DateTime sinceUtc)
        {
            string query = "*[System[Provider[@Name='Microsoft-Windows-Kernel-PnP'] and EventID=225 and TimeCreated[@SystemTime>='"
                + sinceUtc.ToString("yyyy-MM-ddTHH:mm:ss.fffZ", System.Globalization.CultureInfo.InvariantCulture) + "']]]";
            var found = new List<RemovalRefusal>();
            for (int attempt = 0; attempt < 5 && found.Count == 0; attempt++)
            {
                Thread.Sleep(200);   // the log is written a moment after the refusal
                try
                {
                    using var reader = new EventLogReader(new EventLogQuery("System", PathType.LogName, query));
                    while (reader.ReadEvent() is { } entry)
                        using (entry)
                            if (entry.Properties.Count > 4)
                                found.Add(new(Convert.ToInt32(entry.Properties[0].Value), entry.Properties[2].Value as string ?? "", entry.Properties[4].Value as string ?? ""));
                }
                catch (Exception ex) when (ex is EventLogException or UnauthorizedAccessException) { return found; }
            }
            return found;
        }

        private static string? FriendlyName(int processId)
        {
            try
            {
                using var process = Process.GetProcessById(processId);
                return process.MainModule?.FileVersionInfo.FileDescription is { Length: > 0 } name ? name : null;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { return null; }
        }

        // ── The device tree ─────────────────────────────────────────────────────────────────────

        private static string Device(string root) => @"\\.\" + root.TrimEnd('\\');

        private static uint? DiskOf(string root) => root.Length >= 2 && root[1] == ':' ? DiskNumber(Device(root.Substring(0, 2))) : null;

        private static uint? DiskNumber(string path)
        {
            using var device = Open(path, 0);
            if (device.IsInvalid) return null;
            var number = new StorageDeviceNumber();
            return DeviceIoControl(device, IoctlStorageGetDeviceNumber, IntPtr.Zero, 0, ref number, Marshal.SizeOf(number), out _, IntPtr.Zero)
                && number.DeviceType == FileDeviceDisk ? number.DeviceNumber : null;
        }

        private static List<DeviceNode> Chain(uint disk)
        {
            var chain = new List<DeviceNode>();
            if (DiskInterfaces().FirstOrDefault(path => DiskNumber(path) == disk) is not { } found || InstanceId(found) is not { } id
                || CM_Locate_DevNodeW(out uint node, id, 0) != 0) return chain;
            do
            {
                var name = new StringBuilder(MaxId);
                if (CM_Get_Device_IDW(node, name, MaxId, 0) != 0) break;
                chain.Add(new(name.ToString(), (Property(node, Capabilities) & CapabilityRemovable) != 0, Property(node, RemovalPolicy) == ExpectNoRemoval));
            }
            while (chain.Count < 6 && CM_Get_Parent(out node, node, 0) == 0);
            return chain;
        }

        private static IEnumerable<string> DiskInterfaces()
        {
            var kind = new Guid("53f56307-b6bf-11d0-94f2-00a0c91efb8b");   // GUID_DEVINTERFACE_DISK
            if (CM_Get_Device_Interface_List_SizeW(out int length, ref kind, null, 0) != 0 || length < 2) return [];
            var names = new char[length];
            return CM_Get_Device_Interface_ListW(ref kind, null, names, length, 0) != 0 ? [] : new string(names).Split(['\0'], StringSplitOptions.RemoveEmptyEntries);
        }

        private static string? InstanceId(string path)
        {
            var key = new PropertyKey { Category = new Guid("78c34fc8-104a-4aca-9ea4-524d52996e57"), Id = 256 };   // DEVPKEY_Device_InstanceId
            var id = new StringBuilder(MaxId);
            int size = MaxId * 2;
            return CM_Get_Device_Interface_PropertyW(path, ref key, out _, id, ref size, 0) == 0 ? id.ToString() : null;
        }

        private static uint Property(uint node, uint property)
        {
            int size = 4;
            return CM_Get_DevNode_Registry_PropertyW(node, property, out _, out uint value, ref size, 0) == 0 ? value : 0;
        }

        // ── Windows ─────────────────────────────────────────────────────────────────────────────

        private const int MaxId = 260;
        private const uint Capabilities = 0x10, RemovalPolicy = 0x20, CapabilityRemovable = 4, ExpectNoRemoval = 1;
        private const uint GenericRead = 0x80000000, GenericWrite = 0x40000000, FileDeviceDisk = 7;
        private const uint IoctlStorageGetDeviceNumber = 0x2D1080, IoctlStorageEjectMedia = 0x2D4808, FsctlLockVolume = 0x90018, FsctlDismountVolume = 0x90020;

        private static SafeFileHandle Open(string path, uint access) => CreateFileW(path, access, 3, IntPtr.Zero, 3, 0, IntPtr.Zero);

        private static bool Control(SafeFileHandle device, uint code) => DeviceIoControl(device, code, IntPtr.Zero, 0, IntPtr.Zero, 0, out _, IntPtr.Zero);

        [StructLayout(LayoutKind.Sequential)]
        private struct StorageDeviceNumber { public uint DeviceType, DeviceNumber, PartitionNumber; }

        private const int HostVolumes = 1, DiscImage = 1, AccessRead = 0xD0000;   // which includes detaching

        [StructLayout(LayoutKind.Sequential)]
        private struct VirtualStorageType { public int Device; public Guid Vendor; }

        [DllImport("virtdisk.dll")]
        private static extern int GetStorageDependencyInformation(SafeFileHandle volume, int flags, int size, IntPtr info, out int used);

        [DllImport("virtdisk.dll", CharSet = CharSet.Unicode)]
        private static extern int OpenVirtualDisk(ref VirtualStorageType type, string path, int access, int flags, IntPtr parameters, out SafeFileHandle disk);

        [DllImport("virtdisk.dll")]
        private static extern int DetachVirtualDisk(SafeFileHandle disk, int flags, int providerFlags);

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid Category; public uint Id; }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern SafeFileHandle CreateFileW(string name, uint access, uint share, IntPtr security, uint creation, uint flags, IntPtr template);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr input, int inputSize, IntPtr output, int outputSize, out int returned, IntPtr overlapped);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool DeviceIoControl(SafeFileHandle device, uint code, IntPtr input, int inputSize, ref StorageDeviceNumber output, int outputSize, out int returned, IntPtr overlapped);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Locate_DevNodeW(out uint node, string id, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_Parent(out uint parent, uint node, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_IDW(uint node, StringBuilder id, int length, uint flags);

        [DllImport("cfgmgr32.dll")]
        private static extern int CM_Get_DevNode_Registry_PropertyW(uint node, uint property, out uint type, out uint value, ref int size, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Request_Device_EjectW(uint node, out int vetoType, StringBuilder vetoName, int length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_List_SizeW(out int length, ref Guid kind, string? device, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_ListW(ref Guid kind, string? device, [Out] char[] buffer, int length, uint flags);

        [DllImport("cfgmgr32.dll", CharSet = CharSet.Unicode)]
        private static extern int CM_Get_Device_Interface_PropertyW(string path, ref PropertyKey key, out uint type, StringBuilder buffer, ref int size, uint flags);
    }
}
