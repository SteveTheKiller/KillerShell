using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using System.Text;
using System.Windows;
using ComDataObject = System.Runtime.InteropServices.ComTypes.IDataObject;

namespace KillerShell.Services
{
    /// <summary>
    /// Files another program drags over that aren't on disk yet: a mail attachment, or something inside Explorer's zip view. They come
    /// as a list of names and the contents of each. They are saved to a folder of their own first, so that the copy into place, with
    /// its questions and its undo, is the same one every other drop gets.
    /// </summary>
    internal static class DroppedContents
    {
        private const string Names = "FileGroupDescriptorW", Contents = "FileContents", ShellItemList = "Shell IDList Array", Zone = "ZoneIdentifier";

        /// <param name="Top">The files and folders that were dropped, without what is inside the folders.</param>
        /// <param name="Failed">The names of the files that could not be had.</param>
        internal sealed record Saved(string Folder, string[] Top, string[] Failed)
        {
            internal void Discard()
            {
                try { Directory.Delete(Folder, recursive: true); }
                catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }   // it's in the temporary folder
            }
        }

        /// <summary>True when the files come as contents only. A program that also names files on disk means those.</summary>
        internal static bool In(System.Windows.IDataObject? data)
            => data != null && !data.GetDataPresent(DataFormats.FileDrop) && data.GetDataPresent(Names) && data is ComDataObject;

        /// <summary>A new place to save them in. Discard deletes it.</summary>
        internal static string NewFolder() => Path.Combine(AppTemp.Root(), "KillerShell", "drop", Guid.NewGuid().ToString("N").Substring(0, 8));

        /// <summary>Saves them all. It has to finish before the drop does, because the program they come from takes them back then.</summary>
        internal static Saved Save(ComDataObject data, string into)
        {
            Directory.CreateDirectory(into);
            List<string> top = [], failed = [];
            byte[]? mark = DownloadMark(data);
            var files = Read(Block(data, Names));
            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];
                if (PlaceFor(file.Name, into) is not { } path) { failed.Add(file.Name); continue; }
                try
                {
                    if (file.IsFolder) Directory.CreateDirectory(path);
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                        if (File.Exists(path) || Directory.Exists(path)) path = FileOps.UniqueName(path);   // two attachments can have one name
                        try { Write(data, i, file.Size, path); }
                        catch { try { File.Delete(path); } catch (IOException) { } throw; }
                        if (mark != null) ArchiveProvider.WriteDownloadMark(path, mark);
                        if (file.ChangedUtc is { } changed) File.SetLastWriteTimeUtc(path, changed);
                    }
                }
                catch (Exception error) when (error is ExternalException or IOException or UnauthorizedAccessException or InvalidCastException or ArgumentException or NotImplementedException or NotSupportedException)
                {
                    failed.Add(file.Name);
                    continue;
                }
                string first = Path.Combine(into, path.Substring(into.Length + 1).Split('\\')[0]);
                if (!top.Contains(first, StringComparer.OrdinalIgnoreCase)) top.Add(first);
            }
            return new(into, [.. top], [.. failed]);
        }

        /// <summary>
        /// Where a file goes, or null when its name is refused. The name comes from another program, and one with ".." or a drive in it
        /// would otherwise be written outside the folder.
        /// </summary>
        private static string? PlaceFor(string name, string into)
        {
            string[] parts = name.TrimEnd('\\').Split('\\');
            if (!parts.All(ArchiveWriter.IsLegalLeafName)) return null;
            string path = Path.GetFullPath(Path.Combine(into, string.Join("\\", parts)));
            return path.StartsWith(into + "\\", StringComparison.OrdinalIgnoreCase) ? path : null;
        }

        // ── The list of names ────────────────────────────────────

        private sealed record Named(string Name, bool IsFolder, long? Size, DateTime? ChangedUtc);

        private const int EntrySize = 592, NameAt = 72, HasAttributes = 0x4, HasChanged = 0x20, HasSize = 0x40;   // FILEDESCRIPTORW

        private static List<Named> Read(byte[]? list)
        {
            var files = new List<Named>();
            if (list == null || list.Length < 4) return files;
            long count = Math.Min(BitConverter.ToUInt32(list, 0), (uint)((list.Length - 4) / EntrySize));
            for (int i = 0, at = 4; i < count; i++, at += EntrySize)
            {
                uint flags = BitConverter.ToUInt32(list, at);
                string name = Encoding.Unicode.GetString(list, at + NameAt, EntrySize - NameAt);
                int end = name.IndexOf('\0');
                long changed = BitConverter.ToInt64(list, at + 56);
                files.Add(new(end < 0 ? name : name.Substring(0, end),
                    (flags & HasAttributes) != 0 && (BitConverter.ToUInt32(list, at + 36) & (uint)FileAttributes.Directory) != 0,
                    (flags & HasSize) != 0 ? ((long)BitConverter.ToUInt32(list, at + 64) << 32) | BitConverter.ToUInt32(list, at + 68) : null,
                    (flags & HasChanged) != 0 && changed > 0 && changed < DateTime.MaxValue.ToFileTimeUtc() ? DateTime.FromFileTimeUtc(changed) : null));
            }
            return files;
        }

        // ── The contents ─────────────────────────────────────────

        private static FORMATETC Format(string name, int index, TYMED how) => new()
        {
            cfFormat = unchecked((short)DataFormats.GetDataFormat(name).Id), dwAspect = DVASPECT.DVASPECT_CONTENT, lindex = index, tymed = how,
        };

        private static byte[]? Block(ComDataObject data, string name)
        {
            var format = Format(name, -1, TYMED.TYMED_HGLOBAL);
            try
            {
                if (data.QueryGetData(ref format) != 0) return null;
                data.GetData(ref format, out var medium);
                try { return medium.tymed == TYMED.TYMED_HGLOBAL ? Bytes(medium.unionmember, null) : null; }
                finally { ReleaseStgMedium(ref medium); }
            }
            catch (Exception error) when (error is ExternalException or NotImplementedException) { return null; }
        }

        private static byte[]? Bytes(IntPtr block, long? size)
        {
            long length = (long)GlobalSize(block);
            if (size is { } said && said < length) length = said;   // the block can be bigger than what is in it
            if (length == 0) return [];
            IntPtr start = GlobalLock(block);
            if (start == IntPtr.Zero) return null;
            try
            {
                var bytes = new byte[length];
                Marshal.Copy(start, bytes, 0, bytes.Length);
                return bytes;
            }
            finally { GlobalUnlock(block); }
        }

        private static void Write(ComDataObject data, int index, long? size, string path)
        {
            var format = Format(Contents, index, TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL | TYMED.TYMED_ISTORAGE);
            data.GetData(ref format, out var medium);
            try
            {
                if (medium.unionmember == IntPtr.Zero) throw new IOException("The program sent nothing.");
                switch (medium.tymed)
                {
                    case TYMED.TYMED_HGLOBAL: WriteBlock(medium.unionmember, size, path); break;
                    case TYMED.TYMED_ISTREAM: WriteStream((IStream)Marshal.GetObjectForIUnknown(medium.unionmember), path); break;
                    case TYMED.TYMED_ISTORAGE: WriteStorage((IStorage)Marshal.GetObjectForIUnknown(medium.unionmember), path); break;   // a whole mail message
                    default: throw new IOException("The program sent it in a way that can't be read.");
                }
            }
            finally { ReleaseStgMedium(ref medium); }
        }

        private static void WriteBlock(IntPtr block, long? size, string path)
        {
            byte[] bytes = Bytes(block, size) ?? throw new IOException("The memory couldn't be read.");
            using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
            file.Write(bytes, 0, bytes.Length);
        }

        private static void WriteStream(IStream stream, string path)
        {
            IntPtr count = Marshal.AllocCoTaskMem(4);
            try
            {
                // It may have been left at its end. One that can't go back is at its start.
                try { stream.Seek(0, 0, IntPtr.Zero); } catch (Exception error) when (error is ExternalException or NotImplementedException) { }
                using var file = new FileStream(path, FileMode.CreateNew, FileAccess.Write);
                var buffer = new byte[256 * 1024];
                while (true)
                {
                    stream.Read(buffer, buffer.Length, count);
                    int read = Marshal.ReadInt32(count);
                    if (read <= 0) break;
                    file.Write(buffer, 0, read);
                }
            }
            finally
            {
                Marshal.FreeCoTaskMem(count);
                Marshal.ReleaseComObject(stream);
            }
        }

        private static void WriteStorage(IStorage storage, string path)
        {
            const uint CreateNew = 0x1012;   // STGM_CREATE is left out, so it never replaces a file
            IStorage? file = null;
            try
            {
                Marshal.ThrowExceptionForHR(StgCreateDocfile(path, CreateNew, 0, out file));
                storage.CopyTo(0, IntPtr.Zero, IntPtr.Zero, file!);
                file!.Commit(0);
            }
            finally
            {
                if (file != null) Marshal.ReleaseComObject(file);
                Marshal.ReleaseComObject(storage);
            }
        }

        // ── Where they came from ─────────────────────────────────

        /// <summary>
        /// What marks these files as downloaded, so Windows still warns about a program among them. Explorer's zip view doesn't send the
        /// zip's mark along, so it is read from the zip. Other programs can say which zone a file is from.
        /// </summary>
        private static byte[]? DownloadMark(ComDataObject data)
        {
            if (Block(data, Zone) is { Length: >= 4 } zone && BitConverter.ToInt32(zone, 0) is var number and >= 3 and <= 4)
                return Encoding.ASCII.GetBytes("[ZoneTransfer]\r\nZoneId=" + number + "\r\n");
            for (string? at = FolderOf(Block(data, ShellItemList)); !string.IsNullOrEmpty(at); at = Path.GetDirectoryName(at))
                if (File.Exists(at)) return ArchiveProvider.DownloadMark(at!);
            return null;
        }

        /// <summary>The folder a shell selection is in. Inside a zip that is a path that goes through the zip.</summary>
        private static string? FolderOf(byte[]? items)
        {
            if (items == null || items.Length < 8) return null;
            uint at = BitConverter.ToUInt32(items, 4);   // the first place listed is the folder
            if (at >= items.Length - 2 || !IdListFits(items, (int)at)) return null;
            var held = GCHandle.Alloc(items, GCHandleType.Pinned);
            try
            {
                var path = new StringBuilder(260);
                return SHGetPathFromIDListW(held.AddrOfPinnedObject() + (int)at, path) ? path.ToString() : null;
            }
            finally { held.Free(); }
        }

        /// <summary>Whether the ID list at <paramref name="at"/> ends inside the bytes, as Windows walks it to its empty last item
        /// without knowing where the bytes stop. The program dragging from can send anything.</summary>
        internal static bool IdListFits(byte[] items, int at)
        {
            for (int place = at; place >= 0 && place <= items.Length - 2;)
            {
                int size = BitConverter.ToUInt16(items, place);
                if (size == 0) return true;
                if (size < 2) return false;
                place += size;
            }
            return false;
        }

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("0000000b-0000-0000-C000-000000000046"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IStorage
        {
            void CreateStream();
            void OpenStream();
            void CreateStorage();
            void OpenStorage();
            void CopyTo(uint excluded, IntPtr excludedIds, IntPtr excludedNames, IStorage target);
            void MoveElementTo();
            void Commit(uint flags);
        }

        [DllImport("kernel32.dll")] private static extern IntPtr GlobalSize(IntPtr block);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr block);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr block);
        [DllImport("ole32.dll")] private static extern void ReleaseStgMedium(ref STGMEDIUM medium);
        [DllImport("ole32.dll", CharSet = CharSet.Unicode)] private static extern int StgCreateDocfile(string name, uint mode, uint reserved, out IStorage? storage);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)] private static extern bool SHGetPathFromIDListW(IntPtr items, StringBuilder path);
    }
}
