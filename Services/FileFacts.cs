using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using KillerShell.Models;

namespace KillerShell.Services
{
    /// <summary>
    /// What a picture, song or video says about itself, for the columns a folder listing can't fill on its own.
    /// Windows hands the file to whichever program reads that type, so it is done in the helper process
    /// (HelperQueue.cs), and only for rows that show one of those columns or are sorted by one.
    /// </summary>
    internal sealed class FileFacts
    {
        /// <summary>The answer for a file that has been looked at, or never needs to be, and has nothing to say.</summary>
        internal static readonly FileFacts None = new();

        internal static FileFactsQueue Shared { get; set; } = new();

        internal int Width { get; init; }
        internal int Height { get; init; }
        internal TimeSpan Duration { get; init; }
        internal string Artist { get; init; } = string.Empty;
        internal DateTime Taken { get; init; }

        private static readonly Dictionary<string, bool> Kinds = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Whether the row is a picture, song or video on a disk, that is here to be read.</summary>
        internal static bool Wanted(SearchResult row)
        {
            if (row.IsDirectory || row.IsOnlineOnly || row.Binned != null || DevicePath.Is(row.FilePath)) return false;
            string extension;
            try { extension = Path.GetExtension(row.FilePath); } catch (ArgumentException) { return false; }
            return extension.Length > 1 && IsMedia(extension)
                && !(ArchiveProvider.TrySplit(row.FilePath, out _, out string entry) && entry.Length > 0)
                && FileThumbnails.MayAsk;
        }

        private static bool IsMedia(string extension)
        {
            const int Image = 2, Audio = 3, Video = 4;
            lock (Kinds)
            {
                if (Kinds.TryGetValue(extension, out bool known)) return known;
                return Kinds[extension] = AssocGetPerceivedType(extension, out int kind, out _, IntPtr.Zero) >= 0
                    && kind is Image or Audio or Video;
            }
        }

        /// <summary>Fills the row in, now when the answer is known and later when the file has to be read.
        /// Null means now.</summary>
        internal static HelperTicket<FileFacts>? Fill(SearchResult row, Dispatcher dispatcher, Action? later = null)
        {
            if (Shared.Known(row) is { } known) { row.Facts = known; return null; }
            return Shared.Load(row.FilePath, 0, facts => dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                row.Facts = facts ?? None;
                later?.Invoke();
            })));
        }

        internal static FileFacts ForDemo(string path)
        {
            var details = FileDetailsMetadata.ForDemo(path);
            return new FileFacts { Width = details.PixelWidth, Height = details.PixelHeight, Duration = details.Duration ?? TimeSpan.Zero };
        }

        // ── In the helper process ────────────────────────────────

        internal static FileFacts Read(string path)
        {
            const uint BestEffort = 0x40;
            IPropertyStore? store = null;
            try
            {
                Guid iid = typeof(IPropertyStore).GUID;
                if (SHGetPropertyStoreFromParsingName(path, IntPtr.Zero, BestEffort, ref iid, out store) < 0 || store == null) return None;
                // Windows has already turned the size of a photo taken with the camera on its side.
                int width = Number("System.Image.HorizontalSize"), height = Number("System.Image.VerticalSize");
                if (width <= 0 || height <= 0) (width, height) = (Number("System.Video.FrameWidth"), Number("System.Video.FrameHeight"));
                if (width <= 0 || height <= 0) (width, height) = (0, 0);
                return new FileFacts
                {
                    Width = width,
                    Height = height,
                    Duration = Get("System.Media.Duration", (ref PropVariant value) =>
                        PropVariantToUInt64(ref value, out ulong ticks) >= 0 && ticks <= long.MaxValue ? new TimeSpan((long)ticks) : TimeSpan.Zero),
                    Artist = Get("System.Music.Artist", (ref PropVariant value) =>
                    {
                        if (PropVariantToStringAlloc(ref value, out IntPtr text) < 0) return null;
                        try { return Marshal.PtrToStringUni(text); } finally { Marshal.FreeCoTaskMem(text); }
                    })?.Trim() ?? string.Empty,
                    Taken = Get("System.Photo.DateTaken", (ref PropVariant value) =>
                        PropVariantToFileTime(ref value, 0, out long time) >= 0 && time > 0 ? DateTime.FromFileTime(time) : default),
                };

                int Number(string name) => Get(name, (ref PropVariant value) => PropVariantToInt32(ref value, out int number) >= 0 ? number : 0);

                T? Get<T>(string name, Reader<T> read)
                {
                    if (PSGetPropertyKeyFromName(name, out var key) < 0) return default;
                    var value = new PropVariant();
                    try { return store!.GetValue(ref key, out value) >= 0 && value.Type != 0 ? read(ref value) : default; }
                    finally { PropVariantClear(ref value); }
                }
            }
            catch (Exception) { return None; }   // whatever a reader throws, this file has nothing to say
            finally { if (store != null) Marshal.ReleaseComObject(store); }
        }

        // ── Between the two ──────────────────────────────────────

        internal void Write(BinaryWriter to)
        {
            to.Write(Width);
            to.Write(Height);
            to.Write(Duration.Ticks);
            to.Write(Artist);
            to.Write(Taken.Ticks);
        }

        internal static bool TryRead(BinaryReader from, out FileFacts? facts)
        {
            int width = from.ReadInt32(), height = from.ReadInt32();
            long duration = from.ReadInt64();
            string artist = from.ReadString();
            long taken = from.ReadInt64();
            facts = null;
            if (width < 0 || height < 0 || duration < 0 || taken < 0 || taken > DateTime.MaxValue.Ticks) return false;
            facts = new FileFacts { Width = width, Height = height, Duration = new TimeSpan(duration), Artist = artist, Taken = new DateTime(taken) };
            return true;
        }

        private delegate T? Reader<T>(ref PropVariant value);

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey { public Guid FormatId; public uint PropertyId; }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant { [FieldOffset(0)] public ushort Type; }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        }

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
        private static extern int AssocGetPerceivedType(string extension, out int kind, out int source, IntPtr name);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHGetPropertyStoreFromParsingName(string path, IntPtr context, uint flags, ref Guid kind,
            [MarshalAs(UnmanagedType.Interface)] out IPropertyStore? store);
        [DllImport("propsys.dll", CharSet = CharSet.Unicode)] private static extern int PSGetPropertyKeyFromName(string name, out PropertyKey key);
        [DllImport("propsys.dll")] private static extern int PropVariantToInt32(ref PropVariant value, out int number);
        [DllImport("propsys.dll")] private static extern int PropVariantToUInt64(ref PropVariant value, out ulong number);
        [DllImport("propsys.dll")] private static extern int PropVariantToStringAlloc(ref PropVariant value, out IntPtr text);
        [DllImport("propsys.dll")] private static extern int PropVariantToFileTime(ref PropVariant value, int kind, out long time);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    }

    /// <summary>The rows waiting to be read, and what the last twenty thousand files said.</summary>
    internal sealed class FileFactsQueue(Func<string, ProcessStartInfo>? start = null)
        : HelperQueue<FileFacts>(start, TimeSpan.FromSeconds(8), remembered: 20000)
    {
        /// <summary>The row's answer without looking at the disk, or null when its file has to be read.</summary>
        internal FileFacts? Known(SearchResult row)
            => Shell.MainWindow.DemoMode ? FileFacts.ForDemo(row.FilePath)
                : !FileFacts.Wanted(row) ? FileFacts.None
                : Cached(row.FilePath, 0, Stamp(row.Modified.ToUniversalTime(), row.SizeBytes));

        private protected override bool TryRead(BinaryReader from, out FileFacts? answer) => FileFacts.TryRead(from, out answer);
    }
}
