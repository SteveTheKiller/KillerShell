using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace KillerShell.Services
{
    internal enum ChangeKind { Made, Copied, Moved, Recycled }

    /// <summary>One thing a file operation did to the disk, with what it takes to undo it safely.</summary>
    /// <param name="From">Where it came from. For a made folder that is the folder a move emptied, or nothing.</param>
    /// <param name="Replaced">Something else was there and is gone, so this can't be undone.</param>
    internal sealed record FileChange(ChangeKind Kind, string From, string To, bool IsFolder, bool Replaced = false, long Size = 0, DateTime TimeUtc = default)
    {
        internal static FileChange Made(string from, string folder) => new(ChangeKind.Made, from, folder, true);
        internal static FileChange Moved(string from, string to, bool folder, bool replaced = false) => new(ChangeKind.Moved, from, to, folder, replaced);
        internal static FileChange Recycled(string path, DateTime sinceUtc) => new(ChangeKind.Recycled, path, "", false, TimeUtc: sinceUtc);

        /// <summary>Remembers the copy's size and date, which is how undo tells whether it was touched afterwards.</summary>
        internal static FileChange Copied(string from, string to, bool replaced)
        {
            var copy = new FileInfo(to);
            return new(ChangeKind.Copied, from, to, false, replaced, copy.Exists ? copy.Length : -1, copy.LastWriteTimeUtc);
        }

        internal bool IsUntouched()
        {
            var now = new FileInfo(To);
            return now.Exists && now.Length == Size && now.LastWriteTimeUtc == TimeUtc;
        }
    }

    internal enum UndoKind { Copy, Move, Rename, NewFolder, NewFile, Delete }

    internal sealed record UndoStep(UndoKind Kind, IReadOnlyList<FileChange> Changes);

    /// <summary>What can still be undone, newest first.</summary>
    internal sealed class UndoStack
    {
        internal const int Most = 20;

        private readonly List<UndoStep> _steps = [];

        internal UndoKind? Next => _steps.Count == 0 ? null : _steps[^1].Kind;

        internal void Push(UndoKind kind, IReadOnlyList<FileChange> changes)
        {
            if (changes.All(change => change.Replaced)) return;
            _steps.Add(new UndoStep(kind, changes));
            if (_steps.Count > Most) _steps.RemoveAt(0);
        }

        internal UndoStep? Take()
        {
            if (_steps.Count == 0) return null;
            var step = _steps[^1];
            _steps.RemoveAt(_steps.Count - 1);
            return step;
        }
    }

    /// <summary>
    /// Takes a file operation back. It never overwrites anything, and it never removes a file that changed since: those stay, and
    /// come back in <see cref="FileOpResult.Failed"/>. Copies go to the Recycle Bin, so even an undo can be taken back.
    /// </summary>
    internal static class FileUndo
    {
        /// <returns>When it was stopped, <see cref="FileOpResult.Changes"/> holds what is still left to undo.</returns>
        internal static FileOpResult Run(UndoStep step, IRecycleBin bin, Func<IReadOnlyList<string>, FileOpResult> recycle,
            Action<FileOpProgress> onProgress, CancellationToken ct)
        {
            var result = new FileOpResult();
            var made = step.Changes.Where(change => change.Kind == ChangeKind.Made).ToList();
            RecycleCopies([.. step.Changes.Where(change => change.Kind == ChangeKind.Copied)], made, recycle, result);
            MoveBack([.. step.Changes.Where(change => change.Kind == ChangeKind.Moved)], made, onProgress, result, ct);
            if (result.Canceled) return result;
            RemoveEmptied(made, countThem: made.Count == step.Changes.Count, result);
            Restore([.. step.Changes.Where(change => change.Kind == ChangeKind.Recycled)], bin, result);
            return result;
        }

        /// <summary>The moves an undo took back, in the order it did, for what has to follow a name back.</summary>
        internal static IEnumerable<FileChange> WentBack(UndoStep step, FileOpResult undone)
        {
            var back = new HashSet<string>(undone.SucceededTargets, StringComparer.OrdinalIgnoreCase);
            return step.Changes.Where(change => change.Kind == ChangeKind.Moved && back.Contains(change.From)).Reverse();
        }

        private static void RecycleCopies(List<FileChange> copies, List<FileChange> made, Func<IReadOnlyList<string>, FileOpResult> recycle, FileOpResult result)
        {
            if (copies.Count == 0) return;
            var ours = new HashSet<string>(copies.Where(copy => !copy.Replaced && copy.IsUntouched()).Select(copy => copy.To), StringComparer.OrdinalIgnoreCase);
            var folders = new HashSet<string>(made.Select(folder => folder.To), StringComparer.OrdinalIgnoreCase);

            // A copied folder goes in one piece when there is nothing in it but what the copy put there.
            var whole = new List<string>();
            foreach (string folder in folders.OrderBy(path => path.Length))
                if (!whole.Any(outer => IsInside(folder, outer)) && HoldsOnly(folder, ours, folders)) whole.Add(folder);

            var going = whole.Concat(ours.Where(file => !whole.Any(folder => IsInside(file, folder)))).ToList();
            string? error = going.Count > 0 ? recycle(going).Failed.Select(failure => failure.Error).FirstOrDefault() : null;
            foreach (var copy in copies)
                if (ours.Contains(copy.To) && !File.Exists(copy.To)) result.Succeeded++;
                else result.Failed.Add((copy.To, error ?? "changed since, or gone"));
        }

        private static bool HoldsOnly(string folder, HashSet<string> files, HashSet<string> folders)
        {
            try
            {
                return Directory.Exists(folder) && !DirectoryLink.IsLink(folder) && Directory.EnumerateFiles(folder).All(files.Contains)
                    && Directory.EnumerateDirectories(folder).All(inner => folders.Contains(inner) && HoldsOnly(inner, files, folders));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { return false; }
        }

        private static void MoveBack(List<FileChange> moves, List<FileChange> made, Action<FileOpProgress> onProgress, FileOpResult result, CancellationToken ct)
        {
            // The folders a move emptied first, so the ones that had no files in them come back too.
            foreach (var folder in made)
                if (folder.From.Length > 0 && Directory.Exists(folder.To)) Try(folder.From, () => Directory.CreateDirectory(folder.From), result);

            var progress = new FileOpProgress { ItemsTotal = moves.Count };
            for (int i = moves.Count - 1; i >= 0; i--)
            {
                var move = moves[i];
                progress.CurrentFile = move.To;
                try
                {
                    ct.ThrowIfCancellationRequested();
                    bool there = move.IsFolder ? Directory.Exists(move.To) : File.Exists(move.To);
                    bool sameName = string.Equals(move.From, move.To, StringComparison.OrdinalIgnoreCase);   // only its capitals changed
                    if (move.Replaced || !there || (!sameName && (File.Exists(move.From) || Directory.Exists(move.From))))
                        result.Failed.Add((move.To, "changed since, or its old place is taken"));
                    else
                    {
                        Directory.CreateDirectory(Path.GetDirectoryName(move.From)!);
                        FileOps.MoveBack(move.To, move.From, move.IsFolder, ref progress, onProgress, ct);
                        result.Succeeded++;
                        result.SucceededTargets.Add(move.From);
                    }
                }
                catch (OperationCanceledException)
                {
                    result.Canceled = true;
                    result.Changes.AddRange(made);
                    result.Changes.AddRange(moves.Take(i + 1));
                    return;
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { result.Failed.Add((move.To, ex.Message)); }
                progress.ItemsDone++;
                onProgress(progress);
            }
        }

        /// <summary>Takes away the folders the operation made, innermost first. One with anything in it stays.</summary>
        private static void RemoveEmptied(List<FileChange> made, bool countThem, FileOpResult result)
        {
            foreach (var folder in made.OrderByDescending(change => change.To.Length))
            {
                if (!Directory.Exists(folder.To)) continue;
                bool gone = false;
                try
                {
                    if (!DirectoryLink.IsLink(folder.To) && !Directory.EnumerateFileSystemEntries(folder.To).Any())
                    {
                        Directory.Delete(folder.To);
                        gone = true;
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }   // it stays, and is reported below
                if (!countThem) continue;
                if (gone) result.Succeeded++;
                else result.Failed.Add((folder.To, "not empty"));
            }
        }

        private static void Restore(List<FileChange> recycled, IRecycleBin bin, FileOpResult result)
        {
            if (recycled.Count == 0) return;
            var items = bin.List();
            var found = new List<BinItem>();
            foreach (var change in recycled)
                if (RecycleBin.Find(items, change.From, change.TimeUtc) is { } item) found.Add(item);
                else result.Failed.Add((change.From, "not in the Recycle Bin"));
            if (found.Count == 0) return;
            var restored = bin.Restore(found);
            result.Succeeded += restored.Succeeded;
            result.Failed.AddRange(restored.Failed);
            result.SucceededTargets.AddRange(restored.SucceededTargets);
        }

        private static void Try(string path, Action act, FileOpResult result)
        {
            try { act(); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { result.Failed.Add((path, ex.Message)); }
        }

        private static bool IsInside(string path, string folder) => path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase);
    }
}
