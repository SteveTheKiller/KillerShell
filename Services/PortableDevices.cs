using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>Something on a phone or camera. <paramref name="Name"/> has no character a path can't hold.</summary>
    internal sealed record DeviceEntry(string Name, bool IsFolder, long Size, DateTime Modified);

    /// <summary>Phones and cameras, which have files but no drive letter.</summary>
    internal interface IPortableDevices
    {
        IReadOnlyList<string> Devices();

        /// <summary>What a folder holds, or null when it isn't there. A locked phone is there, and empty.</summary>
        IReadOnlyList<DeviceEntry>? List(string folder);

        /// <summary>Copies onto or off a device, and never over anything: a name taken on a disk gives the copy a number, and one
        /// taken on the device fails. With a window, Windows shows its own progress.</summary>
        FileOpResult Copy(IReadOnlyList<string> sources, string target, IntPtr window);

        /// <summary>For good: a device has no Recycle Bin.</summary>
        FileOpResult Delete(IReadOnlyList<string> paths);

        /// <summary>Null when it worked, or the error to show.</summary>
        string? Rename(string path, string name);

        bool NewFolder(string folder, string name);
    }

    /// <summary>
    /// Where something on a device is, as :Device:\phone\storage\folder\file. None of it exists on disk, so whatever checks the
    /// disk first leaves a device alone.
    /// </summary>
    internal static class DevicePath
    {
        internal const string Root = ":Device:\\";

        internal static bool Is(string? path) => path != null && path.StartsWith(Root, StringComparison.Ordinal);

        internal static string[] Parts(string path) => path.Substring(Root.Length).Split(['\\'], StringSplitOptions.RemoveEmptyEntries);

        internal static string Combine(string folder, string name) => folder.TrimEnd('\\') + "\\" + name;

        /// <summary>The path as a person reads it.</summary>
        internal static string Shown(string path) => path.Substring(Root.Length);

        /// <summary>The folder above, or null above the device itself.</summary>
        internal static string? ParentOf(string path) => Parts(path) is { Length: > 1 } parts ? Root + string.Join("\\", parts.Take(parts.Length - 1)) : null;

        /// <summary>An address typed in a folder of a device. It can be the whole path as shown, or start from the folder.</summary>
        internal static string Resolve(string typed, string folder)
        {
            typed = typed.Replace('/', '\\');
            string[] here = Parts(folder), names = typed.Split(['\\'], StringSplitOptions.RemoveEmptyEntries);
            bool whole = names.Length > 0 && string.Equals(names[0], here[0], StringComparison.OrdinalIgnoreCase);
            List<string> path = whole || typed.StartsWith("\\", StringComparison.Ordinal) ? [here[0]] : [.. here];
            foreach (string name in names.Skip(whole ? 1 : 0))
            {
                if (name == ".") continue;
                if (name != "..") path.Add(name);
                else if (path.Count == 1) return Shell.MainWindow.ThisPc;   // above the device
                else path.RemoveAt(path.Count - 1);
            }
            return Root + string.Join("\\", path);
        }

        /// <summary>A file or folder that can be renamed or deleted, and not the phone or one of its storages.</summary>
        internal static bool IsItem(string? path) => Is(path) && Parts(path!).Length > 2;

        /// <summary>A place files can be put in. The phone itself only holds its storages.</summary>
        internal static bool CanHold(string? path) => Is(path) && Parts(path!).Length > 1;

        private static readonly HashSet<char> Unusable = [.. Path.GetInvalidFileNameChars()];

        /// <summary>A phone allows names that a path here can't hold.</summary>
        internal static string Safe(string name) => new([.. name.Select(letter => Unusable.Contains(letter) ? '_' : letter)]);
    }

    /// <summary>
    /// Phones and cameras the way Windows' own folder for them does it, so every device Explorer can open works. They are found by
    /// walking the names, and a name two items share is refused, because acting on the wrong one can't be undone.
    /// </summary>
    internal sealed class PortableDevices : IPortableDevices
    {
        private const string PortableDevice = "{6ac27878-a6fa-4155-ba85-f98f491d4f33}";   // GUID_DEVINTERFACE_WPD, part of each device's address
        internal static readonly Guid InterfaceClass = new(PortableDevice);
        private const uint Folder = 0x20000000, Stream = 0x00400000, OnDisk = 0x40000000;
        private const uint Quiet = ShellOperation.Silent | ShellOperation.NoConfirmation | ShellOperation.NoConfirmMakeFolder | ShellOperation.NoErrorUi;

        private static ShellItems.PropertyKey FileName => new("41CF5AE0-F75A-4806-BD87-59C7D9248EB9", 100);
        private static ShellItems.PropertyKey OriginalName => new("EF6B490D-5CD8-437A-AFFC-DA8B60EE4A3C", 12);   // WPD_OBJECT_ORIGINAL_FILE_NAME
        private static ShellItems.PropertyKey Size => new("B725F130-47EF-101A-A5F1-02608C9EEBAC", 12);
        private static readonly ShellItems.PropertyKey[] Dates =
            [new("B725F130-47EF-101A-A5F1-02608C9EEBAC", 14), new("B725F130-47EF-101A-A5F1-02608C9EEBAC", 15), new("F7DB74B4-4287-4103-AFBA-F1B13DCD75CF", 100)];   // modified, created, the item's own

        private readonly Func<IEnumerable<ShellItems.IShellItem2>> _roots;

        internal PortableDevices() : this(InThisPc) { }

        /// <summary>For a test, with something else that is listed by Windows and is not on disk.</summary>
        internal PortableDevices(Func<IEnumerable<ShellItems.IShellItem2>> roots) => _roots = roots;

        internal static bool IsDevice(string parsingName) => parsingName.IndexOf(PortableDevice, StringComparison.OrdinalIgnoreCase) >= 0;

        private static IEnumerable<ShellItems.IShellItem2> InThisPc()
        {
            if (ShellItems.At("shell:MyComputerFolder") is not { } computer) yield break;
            try
            {
                foreach (var item in ShellItems.Children(computer))
                    if (IsDevice(item.Name(ShellItems.ParsingName))) yield return item;
                    else Marshal.ReleaseComObject(item);
            }
            finally { Marshal.ReleaseComObject(computer); }
        }

        /// <summary>Two phones of one model get a number each.</summary>
        internal static IReadOnlyList<string> Distinct(IEnumerable<string> names)
        {
            var taken = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            return [.. names.Select(name =>
            {
                string one = name;
                for (int number = 2; !taken.Add(one); number++) one = $"{name} ({number})";
                return one;
            })];
        }

        public IReadOnlyList<string> Devices() => ShellOperation.OnShellThread(() => Distinct([.. Released(_roots()).Select(NameOf)]));

        public IReadOnlyList<DeviceEntry>? List(string folder) => ShellOperation.OnShellThread<IReadOnlyList<DeviceEntry>?>(() =>
        {
            if (Find(folder) is not { } found) return null;
            try { return [.. Released(ShellItems.Children(found)).Select(Read)]; }
            finally { Marshal.ReleaseComObject(found); }
        });

        public FileOpResult Copy(IReadOnlyList<string> sources, string target, IntPtr window) => ShellOperation.OnShellThread(() =>
        {
            bool onto = DevicePath.Is(target);
            var into = (onto ? DevicePath.CanHold(target) ? Find(target) : null : ShellItems.At(target)) ?? throw new DirectoryNotFoundException(target);
            try
            {
                string[] there = onto ? [.. Released(ShellItems.Children(into)).Select(NameOf)] : [.. Directory.EnumerateFileSystemEntries(target).Select(Path.GetFileName)];
                var clash = sources.ToLookup(source => there.Any(name => CouldBe(Path.GetFileName(source.TrimEnd('\\')), name)));
                var result = CopyInto(into, [.. clash[false]], window);
                if (onto) result.Failed.AddRange(clash[true].Select(source => (source, "already exists")));
                else if (clash[true].Any() && !result.Canceled) CopyBeside(target, [.. clash[true]], window, result);
                return result;
            }
            finally { Marshal.ReleaseComObject(into); }
        });

        private FileOpResult CopyInto(ShellItems.IShellItem2 into, IReadOnlyList<string> sources, IntPtr window)
            => Act(sources, window == IntPtr.Zero ? Quiet : ShellOperation.NoConfirmMakeFolder, window, (operation, item, outcome) => operation.CopyItem(item, into, null, outcome));

        /// <summary>
        /// Copies whose names are taken. Told to number a copy, Windows still overwrites when the source isn't on a disk, so these
        /// land in an empty folder first and are moved from there under a name that is free.
        /// </summary>
        private void CopyBeside(string target, IReadOnlyList<string> sources, IntPtr window, FileOpResult result)
        {
            string landing = Directory.CreateDirectory(FileOps.UniqueName(Path.Combine(target, "KillerShell copy"))).FullName;
            try
            {
                if (ShellItems.At(landing) is not { } into) throw new DirectoryNotFoundException(landing);
                try
                {
                    var copied = CopyInto(into, sources, window);
                    result.Succeeded += copied.Succeeded;
                    result.Skipped += copied.Skipped;
                    result.Canceled |= copied.Canceled;
                    result.Failed.AddRange(copied.Failed);
                }
                finally { Marshal.ReleaseComObject(into); }
                foreach (string made in Directory.GetFileSystemEntries(landing))
                    Directory.Move(made, FileOps.UniqueName(Path.Combine(target, Path.GetFileName(made))));
            }
            finally
            {
                if (!Directory.EnumerateFileSystemEntries(landing).Any()) Directory.Delete(landing);
            }
        }

        /// <summary>Whether a copy could land on this name. An underscore can stand for a character that isn't allowed here (DevicePath.Safe).</summary>
        internal static bool CouldBe(string source, string name)
            => source.Length == name.Length && source.Zip(name, (a, b) => a == '_' || char.ToUpperInvariant(a) == char.ToUpperInvariant(b)).All(same => same);

        public FileOpResult Delete(IReadOnlyList<string> paths) => ShellOperation.OnShellThread(() =>
        {
            // Nothing on a disk is ever deleted from here: it would skip the Recycle Bin.
            if (!paths.All(DevicePath.IsItem)) throw new ArgumentException("not on a device", nameof(paths));
            return Act(paths, Quiet, IntPtr.Zero, (operation, item, outcome) => Has(item, OnDisk) ? -1 : operation.DeleteItem(item, outcome));
        });

        public string? Rename(string path, string name)
        {
            if (string.IsNullOrWhiteSpace(name)) return "empty name";
            if (DevicePath.Safe(name) != name) return "invalid characters";
            if (!DevicePath.IsItem(path)) return "not on a device";
            try
            {
                return ShellOperation.OnShellThread(() =>
                {
                    var parent = Find(DevicePath.ParentOf(path)!);
                    if (parent == null) return "not there any more";
                    try
                    {
                        bool taken = !string.Equals(DevicePath.Parts(path).Last(), name, StringComparison.OrdinalIgnoreCase)
                                     && Released(ShellItems.Children(parent)).Any(item => string.Equals(NameOf(item), name, StringComparison.OrdinalIgnoreCase));
                        if (taken) return "already exists";
                    }
                    finally { Marshal.ReleaseComObject(parent); }
                    var result = Act([path], Quiet, IntPtr.Zero, (operation, item, outcome) => operation.RenameItem(item, name, outcome));
                    return result.Failed.Count > 0 ? result.Failed[0].Error : null;
                });
            }
            catch (IOException ex) { return ex.Message; }
        }

        public bool NewFolder(string folder, string name) => DevicePath.CanHold(folder) && ShellOperation.OnShellThread(() =>
        {
            if (Find(folder) is not { } into) return false;
            try
            {
                var outcome = new ShellOperation.Outcome();
                return ShellOperation.Run(Quiet, IntPtr.Zero, operation =>
                    Marshal.ThrowExceptionForHR(operation.NewItem(into, (uint)FileAttributes.Directory, name, null, outcome))) && outcome.Done;
            }
            finally { Marshal.ReleaseComObject(into); }
        });

        // ── Finding ──────────────────────────────────────────────

        private static bool Has(ShellItems.IShellItem2 item, uint attribute) => item.GetAttributes(attribute, out uint found) >= 0 && (found & attribute) != 0;

        // A zip on a phone is a folder to Windows and a stream as well, and here it is a file.
        private static bool IsFolder(ShellItems.IShellItem2 item) => Has(item, Folder) && !Has(item, Stream);

        private static string NameOf(ShellItems.IShellItem2 item)
        {
            string name = item.Text(FileName);
            if (name.Length == 0 && !IsFolder(item)) name = item.Text(OriginalName);
            return DevicePath.Safe(name.Length > 0 ? name : item.Name(0));
        }

        private static DeviceEntry Read(ShellItems.IShellItem2 item)
        {
            bool folder = IsFolder(item);
            ShellItems.PropertyKey size = Size;
            long bytes = !folder && item.GetUInt64(ref size, out ulong found) == 0 ? (long)found : 0;
            return new(NameOf(item), folder, bytes, Dates.Select(key => item.GetFileTime(ref key, out long time) == 0 && time > 0 ? DateTime.FromFileTime(time) : default).FirstOrDefault(date => date != default));
        }

        private static IEnumerable<ShellItems.IShellItem2> Released(IEnumerable<ShellItems.IShellItem2> items)
        {
            foreach (var item in items)
                try { yield return item; }
                finally { Marshal.ReleaseComObject(item); }
        }

        /// <summary>The item at a path, which the caller releases, or null when it isn't there.</summary>
        private ShellItems.IShellItem2? Find(string path)
        {
            string[] parts = DevicePath.Parts(path);
            if (parts.Length == 0) return null;
            var roots = _roots().ToList();
            int root = Distinct([.. roots.Select(NameOf)]).ToList().FindIndex(name => string.Equals(name, parts[0], StringComparison.OrdinalIgnoreCase));
            var at = root < 0 ? null : roots[root];
            foreach (var other in roots.Where(item => !ReferenceEquals(item, at))) Marshal.ReleaseComObject(other);

            foreach (string part in parts.Skip(1))
            {
                if (at == null) return null;
                var parent = at;
                try { at = Pick(parent, [part]).TryGetValue(part, out var next) ? next ?? throw new IOException("two items have this name") : null; }
                finally { Marshal.ReleaseComObject(parent); }
            }
            return at;
        }

        /// <summary>The wanted items of one folder, read in one go. One whose name is there twice comes back as null.</summary>
        private static Dictionary<string, ShellItems.IShellItem2?> Pick(ShellItems.IShellItem2 folder, IEnumerable<string> names)
        {
            var wanted = new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
            var found = new Dictionary<string, ShellItems.IShellItem2?>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in ShellItems.Children(folder))
            {
                string name = NameOf(item);
                if (wanted.Contains(name) && !found.ContainsKey(name)) { found[name] = item; continue; }
                if (wanted.Contains(name) && found[name] is { } twin) { found[name] = null; Marshal.ReleaseComObject(twin); }
                Marshal.ReleaseComObject(item);
            }
            return found;
        }

        /// <summary>Does one thing to every item, as one operation, and reports on each.</summary>
        private FileOpResult Act(IReadOnlyList<string> paths, uint flags, IntPtr window, Func<ShellOperation.IFileOperation, ShellItems.IShellItem2, ShellOperation.Outcome, int> queue)
        {
            var result = new FileOpResult();
            var items = new List<(string Path, ShellItems.IShellItem2 Item, ShellOperation.Outcome Outcome)>();
            try
            {
                foreach (string path in paths.Where(path => !DevicePath.Is(path)))
                    if (ShellItems.At(path) is { } item) items.Add((path, item, new()));
                    else result.Failed.Add((path, "not there any more"));
                foreach (var group in paths.Where(DevicePath.Is).GroupBy(path => DevicePath.ParentOf(path) ?? string.Empty, StringComparer.OrdinalIgnoreCase))
                {
                    var folder = group.Key.Length == 0 ? null : Find(group.Key);
                    var found = folder == null ? [] : Pick(folder, group.Select(path => DevicePath.Parts(path).Last()));
                    if (folder != null) Marshal.ReleaseComObject(folder);
                    foreach (string path in group)
                        if (!found.TryGetValue(DevicePath.Parts(path).Last(), out var item)) result.Failed.Add((path, "not there any more"));
                        else if (item == null) result.Failed.Add((path, "two items have this name"));
                        else items.Add((path, item, new()));
                }
                if (items.Count == 0) return result;

                bool all = true;
                string error = "Windows stopped it";
                try
                {
                    all = ShellOperation.Run(flags, window, operation =>
                    {
                        foreach (var (_, item, outcome) in items) Marshal.ThrowExceptionForHR(queue(operation, item, outcome));
                    });
                }
                catch (COMException ex) { error = ex.Message; }

                foreach (var (path, _, outcome) in items)
                    if (outcome.Done) result.Succeeded++;
                    else if (outcome.Error < 0 && outcome.Error != UserCanceled) result.Failed.Add((path, Marshal.GetExceptionForHR(outcome.Error)?.Message ?? error));
                    else if (outcome.Skipped) result.Skipped++;
                    else if (!all) result.Canceled = true;
                    else result.Failed.Add((path, error));
                return result;
            }
            finally { foreach (var (_, item, _) in items) Marshal.ReleaseComObject(item); }
        }

        private const int UserCanceled = unchecked((int)0x80270000);
    }
}
