using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Services
{
    /// <summary>Something in the Recycle Bin. <paramref name="Id"/> is where Windows keeps it, and only the bin itself may touch that.</summary>
    internal sealed record BinItem(string Id, string Name, string Folder, DateTime DeletedUtc, long Size, bool IsDirectory)
    {
        internal string OriginalPath => Path.Combine(Folder, Name);
    }

    /// <summary>The Recycle Bin, behind an interface so undo can be tested without one.</summary>
    internal interface IRecycleBin
    {
        IReadOnlyList<BinItem> List();
        FileOpResult Restore(IReadOnlyList<BinItem> items);
        FileOpResult Delete(IReadOnlyList<BinItem> items);
        bool Empty();
    }

    /// <summary>
    /// Windows' own bin, through the calls it documents. Its files are never read or renamed directly, because how it stores
    /// them is its own business. Restoring moves an item out with IFileOperation: the bin's own Restore command stops to ask when
    /// the name is taken, even when told not to show anything.
    /// </summary>
    internal sealed class RecycleBin : IRecycleBin
    {
        private static ShellItems.PropertyKey DeletedFrom => new("9B174B33-40FF-11D2-A27E-00C04FC30871", 2);
        private static ShellItems.PropertyKey DateDeleted => new("9B174B33-40FF-11D2-A27E-00C04FC30871", 3);
        private static ShellItems.PropertyKey FileName => new("41CF5AE0-F75A-4806-BD87-59C7D9248EB9", 100);   // the display name can come without its extension
        private static ShellItems.PropertyKey Size => new("B725F130-47EF-101A-A5F1-02608C9EEBAC", 12);

        private const uint Silent = 0x4, RenameOnCollision = 0x8, NoConfirmation = 0x10, NoConfirmMakeFolder = 0x200, NoErrorUi = 0x400;

        /// <summary>Where an item goes back to: its old place, or a numbered name beside whatever has that place now.</summary>
        internal static string PlaceFor(BinItem item)
        {
            string place = item.OriginalPath;
            return File.Exists(place) || Directory.Exists(place) ? FileOps.UniqueName(place) : place;
        }

        /// <summary>The item a delete of <paramref name="path"/> put in the bin, when that delete began at <paramref name="sinceUtc"/>.</summary>
        internal static BinItem? Find(IEnumerable<BinItem> bin, string path, DateTime sinceUtc)
            => bin.Where(item => string.Equals(item.OriginalPath, path, StringComparison.OrdinalIgnoreCase) && item.DeletedUtc >= sinceUtc.AddSeconds(-1))
                  .OrderByDescending(item => item.DeletedUtc).FirstOrDefault();

        public IReadOnlyList<BinItem> List() => OnShellThread(() =>
        {
            var items = new List<BinItem>();
            foreach (var item in ShellItems.In("shell:RecycleBinFolder"))
                if (Read(item) is { } found) items.Add(found);
            return items;
        });

        public FileOpResult Restore(IReadOnlyList<BinItem> items) => Act(items, (item, found, result) =>
        {
            Directory.CreateDirectory(item.Folder);   // it may have gone since
            string place = PlaceFor(item);
            var folder = ShellItems.At(item.Folder) ?? throw new DirectoryNotFoundException(item.Folder);
            try { Run(operation => operation.MoveItem(found, folder, Path.GetFileName(place), IntPtr.Zero)); }
            finally { Marshal.ReleaseComObject(folder); }
            result.SucceededTargets.Add(place);
        });

        public FileOpResult Delete(IReadOnlyList<BinItem> items) => Act(items, (_, found, _) => Run(operation => operation.DeleteItem(found, IntPtr.Zero)));

        public bool Empty() => OnShellThread(() => SHEmptyRecycleBin(IntPtr.Zero, null, 0x1 | 0x2 | 0x4) == 0);   // no question, progress or sound: the caller asked

        private static BinItem? Read(ShellItems.IShellItem2 item)
        {
            string id = item.Name(ShellItems.FileSystemPath), folder = item.Text(DeletedFrom), name = item.Text(FileName);
            if (id.Length == 0 || folder.Length == 0 || name.Length == 0) return null;
            ShellItems.PropertyKey date = DateDeleted, size = Size;
            DateTime deleted = item.GetFileTime(ref date, out long time) == 0 && time > 0 ? DateTime.FromFileTimeUtc(time) : default;
            return new BinItem(id, name, folder, deleted, item.GetUInt64(ref size, out ulong bytes) == 0 ? (long)bytes : 0, Directory.Exists(id));
        }

        /// <summary>Does something to each wanted item that is still in the bin. One that isn't there any more counts as failed.</summary>
        private static FileOpResult Act(IReadOnlyList<BinItem> items, Action<BinItem, ShellItems.IShellItem2, FileOpResult> act) => OnShellThread(() =>
        {
            var result = new FileOpResult();
            var wanted = items.ToDictionary(item => item.Id, StringComparer.OrdinalIgnoreCase);
            foreach (var found in ShellItems.In("shell:RecycleBinFolder"))
            {
                if (!wanted.TryGetValue(found.Name(ShellItems.FileSystemPath), out var item)) continue;
                wanted.Remove(item.Id);
                try
                {
                    act(item, found, result);
                    result.Succeeded++;
                }
                catch (Exception ex) when (ex is COMException or IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    result.Failed.Add((item.OriginalPath, ex.Message));
                }
                if (wanted.Count == 0) break;
            }
            result.Failed.AddRange(wanted.Values.Select(item => (item.OriginalPath, "not in the Recycle Bin")));
            return result;
        });

        private static void Run(Func<IFileOperation, int> queue)
        {
            var operation = (IFileOperation)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("3AD05575-8857-4850-9277-11B85BDB8E09"))!)!;
            try
            {
                // Renaming on a clash is the net under PlaceFor: something can take the name in between.
                Marshal.ThrowExceptionForHR(operation.SetOperationFlags(Silent | RenameOnCollision | NoConfirmation | NoConfirmMakeFolder | NoErrorUi));
                Marshal.ThrowExceptionForHR(queue(operation));
                Marshal.ThrowExceptionForHR(operation.PerformOperations());
                if (operation.GetAnyOperationsAborted(out bool aborted) == 0 && aborted) throw new IOException("Windows stopped it");
            }
            finally { Marshal.ReleaseComObject(operation); }
        }

        /// <summary>The shell's folders expect an STA thread, and the callers are on background threads that aren't.</summary>
        internal static T OnShellThread<T>(Func<T> work)
        {
            T result = default!;
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try { result = work(); }
                catch (Exception ex) { failure = ex; }
            }) { IsBackground = true, Name = "Recycle Bin" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            thread.Join();
            return failure == null ? result : throw new IOException(failure.Message, failure);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHEmptyRecycleBin(IntPtr owner, string? root, uint flags);

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("947AAB5F-0A5C-4C13-B4D6-4BF7836FC9F8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IFileOperation
        {
            [PreserveSig] int Advise();
            [PreserveSig] int Unadvise();
            [PreserveSig] int SetOperationFlags(uint flags);
            [PreserveSig] int SetProgressMessage();
            [PreserveSig] int SetProgressDialog();
            [PreserveSig] int SetProperties();
            [PreserveSig] int SetOwnerWindow();
            [PreserveSig] int ApplyPropertiesToItem();
            [PreserveSig] int ApplyPropertiesToItems();
            [PreserveSig] int RenameItem();
            [PreserveSig] int RenameItems();
            [PreserveSig] int MoveItem(ShellItems.IShellItem2 item, ShellItems.IShellItem2 folder, [MarshalAs(UnmanagedType.LPWStr)] string? name, IntPtr sink);
            [PreserveSig] int MoveItems();
            [PreserveSig] int CopyItem();
            [PreserveSig] int CopyItems();
            [PreserveSig] int DeleteItem(ShellItems.IShellItem2 item, IntPtr sink);
            [PreserveSig] int DeleteItems();
            [PreserveSig] int NewItem();
            [PreserveSig] int PerformOperations();
            [PreserveSig] int GetAnyOperationsAborted([MarshalAs(UnmanagedType.Bool)] out bool aborted);
        }
    }
}
