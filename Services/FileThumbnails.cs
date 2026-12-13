using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>One request for a picture. Cancelled when the tile that asked has moved on to another file.</summary>
    internal sealed class ThumbnailTicket(string path, int px, Action<BitmapSource?> done)
    {
        private volatile bool _cancelled;
        internal string Path { get; } = path;
        internal int Px { get; } = px;
        internal Action<BitmapSource?> Done { get; } = done;
        internal bool Cancelled => _cancelled;
        internal void Cancel() => _cancelled = true;
    }

    /// <summary>
    /// Pictures of files this app can't draw itself: a video's frame, a PDF's first page, a document's saved
    /// preview. They are drawn by code other programs install, so none of it runs here. Another copy of this exe
    /// with no window does it (FileThumbnailHelper.cs), and one that hangs or dies is replaced while the window
    /// keeps its ordinary icon.
    /// </summary>
    internal sealed class FileThumbnails : IDisposable
    {
        internal const int SmallestUseful = 48;
        private const int LargestSide = 1024, Remembered = 200, StrikesAllowed = 2;
        private const string ThumbnailHandler = "{e357fccd-a995-4576-b01f-234630154e96}";
        private const string OlderHandler = "{BB2E617C-0920-11d1-9A0B-00C04FC2D6C1}";

        // A handler can keep the last file it drew open, which would stop that file being deleted.
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(5), StartLimit = TimeSpan.FromSeconds(20);

        internal static FileThumbnails Shared { get; set; } = new(null, TimeSpan.FromSeconds(8));

        private static readonly Dictionary<string, bool> Handled = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lazy<bool> AdministratorHalf = new(Desktop.DesktopSession.IsAdministratorHalf);

        private readonly Func<string, ProcessStartInfo> _start;
        private readonly TimeSpan _limit;
        private readonly object _gate = new();
        private readonly LinkedList<ThumbnailTicket> _waiting = new();
        private readonly Dictionary<string, (string Stamp, BitmapSource? Picture, LinkedListNode<string> Node)> _known = new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _order = new();
        private readonly Dictionary<string, int> _strikes = new(StringComparer.OrdinalIgnoreCase);
        private bool _working, _disposed;
        private int _failedStarts;

        internal FileThumbnails(Func<string, ProcessStartInfo>? start, TimeSpan limit)
        {
            _start = start ?? (arguments => new ProcessStartInfo(typeof(FileThumbnails).Assembly.Location, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            });
            _limit = limit;
        }

        /// <summary>Whether this file could have such a picture. Reads nothing but the registry, once for each type.
        /// An administrator window asks for none, so that no other program's code runs as administrator.</summary>
        internal static bool Wanted(string path, bool directory, int px)
        {
            if (directory || px < SmallestUseful || Shell.MainWindow.DemoMode || DevicePath.Is(path) || IconCache.IsPhoto(path, directory)) return false;
            string extension;
            try { extension = Path.GetExtension(path); } catch (ArgumentException) { return false; }
            return extension.Length > 1 && HasHandler(extension) && !AdministratorHalf.Value;
        }

        private static bool HasHandler(string extension)
        {
            lock (Handled)
            {
                if (Handled.TryGetValue(extension, out bool known)) return known;
                // Windows ships no handler for a PDF, and the helper draws those without one. A shortcut's only
                // passes on its target's picture, and the shortcut's own icon says more.
                bool handled = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    || (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        && !extension.Equals(".url", StringComparison.OrdinalIgnoreCase)
                        && (Registered(extension, ThumbnailHandler) || Registered(extension, OlderHandler)));
                return Handled[extension] = handled;
            }
        }

        private static bool Registered(string extension, string kind)
        {
            const int ShellExtension = 16;
            var name = new StringBuilder(64);
            int length = name.Capacity;
            return AssocQueryString(0, ShellExtension, extension, kind, name, ref length) == 0 && name.Length > 0;
        }

        /// <summary>The size asked for. There are three, so zooming through the tile sizes doesn't draw a file again at each.</summary>
        internal static int Bucket(int px, double scale) => px * scale <= 96 ? 96 : px * scale <= 256 ? 256 : 512;

        /// <summary>The picture from the last time, at once and without looking at the disk.</summary>
        internal BitmapSource? Cached(string path, int px)
        {
            lock (_gate) return _known.TryGetValue(Key(path, px), out var hit) ? hit.Picture : null;
        }

        /// <summary>Answers on another thread, with null when there is no picture. The newest request goes first,
        /// because that is what has just scrolled into view.</summary>
        internal ThumbnailTicket Load(string path, int px, Action<BitmapSource?> done)
        {
            var ticket = new ThumbnailTicket(path, px, done);
            lock (_gate)
            {
                if (_disposed) return ticket;
                _waiting.AddFirst(ticket);
                if (_working) { Monitor.Pulse(_gate); return ticket; }
                _working = true;
            }
            new Thread(Work) { IsBackground = true, Name = "Thumbnails" }.Start();
            return ticket;
        }

        private void Work()
        {
            Helper? helper = null;
            try
            {
                while (true)
                {
                    ThumbnailTicket ticket;
                    lock (_gate)
                    {
                        while (_waiting.Count == 0)
                        {
                            if (!_disposed && Monitor.Wait(_gate, IdleLimit)) continue;
                            if (_waiting.Count > 0) break;
                            _working = false;
                            return;
                        }
                        if (_disposed) { _working = false; return; }
                        ticket = _waiting.First!.Value;
                        _waiting.RemoveFirst();
                    }
                    if (ticket.Cancelled) continue;
                    BitmapSource? picture = Find(ticket, ref helper);
                    if (!ticket.Cancelled) ticket.Done(picture);
                }
            }
            finally { helper?.Dispose(); }
        }

        private BitmapSource? Find(ThumbnailTicket ticket, ref Helper? helper)
        {
            string stamp;
            try
            {
                var file = new FileInfo(ticket.Path);
                // A file kept online would have to be downloaded to be drawn.
                if (!file.Exists || IsOnlineOnly(file.Attributes)) return null;
                stamp = file.LastWriteTimeUtc.Ticks + "|" + file.Length;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }

            string key = Key(ticket.Path, ticket.Px), extension = Path.GetExtension(ticket.Path);
            lock (_gate)
                if (_known.TryGetValue(key, out var hit) && hit.Stamp == stamp) return hit.Picture;
            if (_strikes.TryGetValue(extension, out int strikes) && strikes >= StrikesAllowed) return null;

            if (helper == null)
            {
                if (_failedStarts > StrikesAllowed) return null;
                helper = Helper.Start(_start, StartLimit);
                if (helper == null) { _failedStarts++; return null; }
                _failedStarts = 0;
            }
            BitmapSource? picture = null;
            if (!helper.TryAsk(ticket.Path, ticket.Px, _limit, out picture))
            {
                helper.Dispose();
                helper = null;
                _strikes[extension] = strikes + 1;
            }
            Remember(key, stamp, picture);
            return picture;
        }

        internal static bool IsOnlineOnly(FileAttributes attributes)
        {
            const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;
            return (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;
        }

        private void Remember(string key, string stamp, BitmapSource? picture)
        {
            lock (_gate)
            {
                if (_known.TryGetValue(key, out var old)) _order.Remove(old.Node);
                _known[key] = (stamp, picture, _order.AddLast(key));
                while (_order.Count > Remembered)
                {
                    _known.Remove(_order.First!.Value);
                    _order.RemoveFirst();
                }
            }
        }

        private static string Key(string path, int px) => px + "|" + path;

        /// <summary>Four bytes a pixel, blue first, top row first. Some handlers leave the transparency byte at zero
        /// all the way through, which means solid, not invisible.</summary>
        internal static BitmapSource? Picture(int width, int height, byte[] pixels)
        {
            if (width is < 1 or > LargestSide || height is < 1 or > LargestSide || pixels.Length != width * height * 4) return null;
            bool anyAlpha = false, straight = false;
            for (int at = 0; at < pixels.Length; at += 4)
            {
                byte alpha = pixels[at + 3];
                anyAlpha |= alpha != 0;
                straight |= pixels[at] > alpha || pixels[at + 1] > alpha || pixels[at + 2] > alpha;
            }
            var picture = BitmapSource.Create(width, height, 96, 96,
                !anyAlpha ? PixelFormats.Bgr32 : straight ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, pixels, width * 4);
            picture.Freeze();
            return picture;
        }

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _waiting.Clear();
                Monitor.PulseAll(_gate);
            }
        }

        /// <summary>The other process and the two pipes to it.</summary>
        private sealed class Helper : IDisposable
        {
            private static readonly IntPtr Job = KillWithThisProcess();

            private readonly Process _process;
            private readonly BinaryWriter _to;
            private readonly BinaryReader _from;

            private Helper(Process process, Stream to, Stream from)
            {
                _process = process;
                _to = new BinaryWriter(to);
                _from = new BinaryReader(from);
            }

            internal static Helper? Start(Func<string, ProcessStartInfo> start, TimeSpan limit)
            {
                var to = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
                var from = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
                Process? process = null;
                try
                {
                    process = Process.Start(start($"{FileThumbnailHelper.Argument} {to.GetClientHandleAsString()} {from.GetClientHandleAsString()}"));
                }
                catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException) { }
                to.DisposeLocalCopyOfClientHandle();
                from.DisposeLocalCopyOfClientHandle();
                if (process == null) { to.Dispose(); from.Dispose(); return null; }

                var helper = new Helper(process, to, from);
                try
                {
                    if (Job != IntPtr.Zero) AssignProcessToJobObject(Job, process.Handle);
                    process.PriorityClass = ProcessPriorityClass.BelowNormal;
                }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
                if (helper.Within(limit, () => helper._from.ReadByte() == 1)) return helper;
                helper.Dispose();
                return null;
            }

            /// <summary>False when the process hung or died, which is the end of it. No picture is an ordinary answer.</summary>
            internal bool TryAsk(string path, int px, TimeSpan limit, out BitmapSource? picture)
            {
                BitmapSource? found = null;
                bool answered = Within(limit, () =>
                {
                    _to.Write(px);
                    _to.Write(path);
                    _to.Flush();
                    int width = _from.ReadInt32();
                    if (width == 0) return true;
                    int height = _from.ReadInt32();
                    if (width is < 1 or > LargestSide || height is < 1 or > LargestSide) return false;
                    byte[] pixels = _from.ReadBytes(width * height * 4);
                    found = Picture(width, height, pixels);
                    return found != null;
                });
                picture = answered ? found : null;
                return answered;
            }

            private bool Within(TimeSpan limit, Func<bool> exchange)
            {
                var work = Task.Run(() =>
                {
                    try { return exchange(); }
                    catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException or ArgumentException) { return false; }
                });
                return work.Wait(limit) && work.Result;
            }

            public void Dispose()
            {
                // The process first: that breaks the pipes, so a read still waiting on them returns.
                try { if (!_process.HasExited) _process.Kill(); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
                _process.Dispose();
                foreach (IDisposable pipe in new IDisposable[] { _to, _from })
                    try { pipe.Dispose(); } catch (IOException) { }
            }

            /// <summary>Windows ends whatever is in here when this process goes, however it goes.</summary>
            private static IntPtr KillWithThisProcess()
            {
                const int ExtendedLimits = 9;
                const uint KillOnClose = 0x2000;
                IntPtr job = CreateJobObject(IntPtr.Zero, null);
                if (job == IntPtr.Zero) return job;
                var limits = new JobLimits { Flags = KillOnClose };
                SetInformationJobObject(job, ExtendedLimits, ref limits, Marshal.SizeOf<JobLimits>());
                return job;
            }
        }

        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        [StructLayout(LayoutKind.Sequential)]
        private struct JobLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr LeastMemory, MostMemory;
            public uint ProcessLimit;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
            public ulong Read, Written, Other, ReadBytes, WrittenBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(int flags, int what, string association, string? extra, StringBuilder result, ref int length);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
        [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
        [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    }
}
