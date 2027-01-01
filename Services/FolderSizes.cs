using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Models;

namespace KillerShell.Services
{
    /// <summary>What a folder holds, everything below it included.</summary>
    internal sealed class FolderSize(long bytes, int files, int folders)
    {
        internal long Bytes { get; } = bytes;
        internal int Files { get; } = files;
        internal int Folders { get; } = folders;
    }

    /// <summary>
    /// The sizes of the folders in one listing. The scanning happens in the background with the storage command's own
    /// walk (StorageScan.cs) and each size goes on its row as it comes in. Everything here except
    /// <paramref name="measure"/> runs on the thread that made it, so a listing that has moved on is never written to.
    /// </summary>
    /// <param name="folder">The folder being listed.</param>
    /// <param name="measure">Reads one folder, or answers null when it can't say. Runs in the background.</param>
    /// <param name="settled">Called when nothing is left to read and at least one size changed.</param>
    internal sealed class FolderSizes(string folder, Func<string, CancellationToken, FolderSize?> measure, Action settled)
    {
        // Two, so one huge folder doesn't hold up all the others, and no more, so the disk stays free for the rest of the app.
        private const int AtOnce = 2;

        private const int MostKnown = 20_000;

        /// <summary>Sizes already read, and the folder's date at the time: a file put in or taken out changes that date.</summary>
        private static readonly ConcurrentDictionary<string, (FolderSize Size, DateTime Modified)> Known = new(StringComparer.OrdinalIgnoreCase);

        private readonly CancellationTokenSource _stop = new();
        private readonly Dictionary<string, SearchResult> _rows = new(StringComparer.OrdinalIgnoreCase);
        private readonly Queue<string> _waiting = new();
        private readonly HashSet<string> _busy = new(StringComparer.OrdinalIgnoreCase);     // waiting or being read
        private readonly HashSet<string> _touched = new(StringComparer.OrdinalIgnoreCase);  // to be read again in a moment
        private readonly HashSet<string> _again = new(StringComparer.OrdinalIgnoreCase);    // changed while it was being read
        private readonly List<Task> _reading = [];
        private readonly ConcurrentDictionary<string, DateTime> _dates = new(StringComparer.OrdinalIgnoreCase);   // each folder's own, when it was read or looked at last
        private long _longest;
        private bool _changed, _looking;

        internal string Folder { get; } = folder;

        /// <summary>Told the path of each folder that was read, or couldn't be.</summary>
        internal event Action<string>? Answered;

        internal FolderSize? SizeOf(string path) => _rows.TryGetValue(path, out var row) ? row.FolderSize : null;

        /// <summary>True while the folder waits for its turn or is being read.</summary>
        internal bool IsReading(string path) => _busy.Contains(path);

        /// <summary>
        /// Reads one folder, or null when there is no total to give: it can't be opened, it holds more than the scanner's
        /// limit, or the scan was stopped halfway. A link to another folder has no size of its own, as in the scanner.
        /// </summary>
        internal static FolderSize? Measure(string path, CancellationToken token)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0) return null;
            var scan = StorageScan.Scan(path, 1, buildTree: false, token);
            return scan.Truncated || scan.RootUnreadable ? null : new FolderSize(scan.TotalBytes, scan.Files, scan.Directories);
        }

        /// <summary>
        /// Until this is disposed no folder is being read, in any pane. Windows refuses to rename, move or delete a folder
        /// while a folder below it is open. A scan ended by this starts over afterwards.
        /// </summary>
        internal static IDisposable Hold()
        {
            lock (Gate)
            {
                if (++_holds == 1) _pause.Cancel();
                // Moments, but a share that doesn't answer must not keep the file operation waiting.
                var time = Stopwatch.StartNew();
                while (_inside > 0 && time.ElapsedMilliseconds < 500) Monitor.Wait(Gate, 50);
            }
            return new Held();
        }

        private static readonly object Gate = new();
        private static CancellationTokenSource _pause = new();
        private static int _holds, _inside;

        private sealed class Held : IDisposable
        {
            private int _done;
            public void Dispose()
            {
                if (Interlocked.Exchange(ref _done, 1) != 0) return;
                lock (Gate)
                {
                    if (--_holds > 0) return;
                    _pause = new CancellationTokenSource();
                    Monitor.PulseAll(Gate);
                }
            }
        }

        // In the background. Null when it was stopped or can't be read.
        private FolderSize? ReadUnlessHeld(string path)
        {
            while (true)
            {
                CancellationToken pause;
                lock (Gate)
                {
                    while (_holds > 0 && !_stop.IsCancellationRequested) Monitor.Wait(Gate, 100);
                    if (_stop.IsCancellationRequested) return null;
                    _inside++;
                    pause = _pause.Token;
                }
                try
                {
                    using var either = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, pause);
                    _dates[path] = Directory.GetLastWriteTime(path);
                    var size = measure(path, either.Token);
                    if (!pause.IsCancellationRequested) return size;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
                {
                    if (!pause.IsCancellationRequested) return null;
                }
                finally
                {
                    lock (Gate) { _inside--; Monitor.PulseAll(Gate); }
                }
            }
        }

        /// <summary>Puts the known sizes on these rows and reads the others. <paramref name="again"/> reads the known ones
        /// too, which keep their size until the new one is there.</summary>
        internal void Ask(IEnumerable<SearchResult> rows, bool again = false)
        {
            if (_stop.IsCancellationRequested) return;
            foreach (var row in rows)
            {
                if (!row.IsDirectory) continue;
                _rows[row.FilePath] = row;
                if (Known.TryGetValue(row.FilePath, out var known))
                {
                    row.FolderSize = known.Size;
                    if (!again && known.Modified == row.Modified) continue;
                }
                if (_busy.Add(row.FilePath)) _waiting.Enqueue(row.FilePath);
            }
            ReadNext();
        }

        /// <summary>Something in this folder changed. It is read again after a while, longer when its scans take long, so a
        /// folder that is written to all the time isn't read all the time.</summary>
        internal async void Touched(SearchResult row)
        {
            string path = row.FilePath;
            _rows[path] = row;
            if (_stop.IsCancellationRequested || !_touched.Add(path)) return;
            try { await Task.Delay((int)Math.Min(60_000, Math.Max(1000, _longest * 10)), _stop.Token); }
            catch (OperationCanceledException) { return; }
            _touched.Remove(path);
            if (_busy.Add(path)) _waiting.Enqueue(path);
            else _again.Add(path);
            ReadNext();
        }

        /// <summary>The folders of this listing that are among <paramref name="folders"/> changed, as in <see cref="Outdate"/>.</summary>
        internal void Touched(HashSet<string> folders)
        {
            foreach (var row in _rows.Values.Where(row => folders.Contains(row.FilePath)).ToList()) Touched(row);
        }

        /// <summary>
        /// Looks at each folder's date and reads those again that another program put something in or took something out of.
        /// Windows can keep such a change to itself until somebody looks, and neither a watcher nor a listing counts as that.
        /// A change further down has no date here, and finding it takes a scan (F5).
        /// </summary>
        internal async void Look()
        {
            if (_looking || _stop.IsCancellationRequested) return;
            _looking = true;
            var paths = _rows.Keys.ToList();
            var changed = await Task.Run(() => paths.Where(Differs).ToList());
            _looking = false;
            foreach (string path in changed)
                if (_rows.TryGetValue(path, out var row)) Touched(row);

            bool Differs(string path)
            {
                if (_stop.IsCancellationRequested || Volatile.Read(ref _holds) > 0) return false;
                DateTime now;
                try { now = Directory.GetLastWriteTime(path); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return false; }
                if (now.Year < 1602) return false;   // it's gone, or its drive is
                // One whose size was known already has no date of its own yet.
                bool known = _dates.TryGetValue(path, out var before);
                _dates[path] = now;
                return !known || before != now;
            }
        }

        /// <summary>
        /// The app changed these files or folders itself. Every folder above them holds something else now, which only the
        /// date of the nearest one shows, so the others are read again the next time they are listed.
        /// </summary>
        /// <returns>All of the folders above them.</returns>
        internal static HashSet<string> Outdate(IEnumerable<string> paths)
        {
            var above = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string path in paths)
            {
                string folder = path.TrimEnd('\\');
                for (int end = folder.LastIndexOf('\\'); end > 0; end = folder.LastIndexOf('\\'))
                {
                    folder = folder[..end];
                    if (!above.Add(folder)) break;
                    if (Known.TryGetValue(folder, out var known)) Known[folder] = (known.Size, DateTime.MaxValue);
                }
            }
            return above;
        }

        /// <summary>Ends it. With <paramref name="wait"/>, for that many milliseconds at most, the scans have let go of the
        /// drive when this returns.</summary>
        internal void Stop(int wait = 0)
        {
            _stop.Cancel();
            _waiting.Clear();
            if (wait > 0) Task.WaitAll([.. _reading], wait);
        }

        private void ReadNext()
        {
            while (_reading.Count < AtOnce && _waiting.Count > 0) Read(_waiting.Dequeue());
            if (_reading.Count > 0 || !_changed) return;
            _changed = false;
            settled();
        }

        private async void Read(string path)
        {
            var modified = _rows[path].Modified;
            var time = Stopwatch.StartNew();
            var task = Task.Run(() => ReadUnlessHeld(path));
            _reading.Add(task);
            var size = await task;
            _reading.Remove(task);
            if (_stop.IsCancellationRequested) return;

            _longest = Math.Max(_longest, time.ElapsedMilliseconds);
            _busy.Remove(path);
            if (Known.Count >= MostKnown) Known.Clear();
            if (size != null) Known[path] = (size, modified);
            else Known.TryRemove(path, out _);

            var row = _rows[path];
            _changed |= row.FolderSize?.Bytes != size?.Bytes;
            row.FolderSize = size;
            if (_again.Remove(path) && _busy.Add(path)) _waiting.Enqueue(path);
            Answered?.Invoke(path);
            ReadNext();
        }
    }
}
