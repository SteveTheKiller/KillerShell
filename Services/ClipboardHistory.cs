using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace KillerShell.Services
{
    internal enum ClipKind : byte { Text, Files, Picture }

    /// <summary>What one copy put on the clipboard.</summary>
    /// <param name="Text">Its text. For files their paths, one on each line, and for a picture that came with its file the path of that.</param>
    /// <param name="Rich">The same text as "Rich Text Format" has it.</param>
    /// <param name="Html">The same text as "HTML Format" has it.</param>
    /// <param name="Picture">As PNG.</param>
    internal sealed record ClipContent(string Text, byte[]? Rich = null, byte[]? Html = null, ClipKind Kind = ClipKind.Text, byte[]? Picture = null)
    {
        internal long Bytes => 2L * Text.Length + (Rich?.Length ?? 0) + (Html?.Length ?? 0) + (Picture?.Length ?? 0);
        internal IReadOnlyList<string> Files => FilesIn(Kind, Text);

        internal static IReadOnlyList<string> FilesIn(ClipKind kind, string text) => kind == ClipKind.Text || text.Length == 0 ? [] : text.Split('\n');
    }

    /// <summary>One entry of the history as a list shows it. Its content is read when it is needed.</summary>
    /// <param name="Time">When it was copied last, in UTC.</param>
    /// <param name="Start">Its first letters, which are all of them for most entries. Paths are never cut.</param>
    /// <param name="Length">How many letters all of it has.</param>
    /// <param name="Look">For a picture.</param>
    internal sealed record ClipEntry(string Id, DateTime Time, bool Pinned, string Start, int Length, long Bytes, bool Formatted, ClipKind Kind = ClipKind.Text, ClipLook? Look = null)
    {
        internal const int StartLength = 2000;
        internal bool Whole => Start.Length == Length;

        /// <summary>The first of its files, which are all of them unless there are very many.</summary>
        internal IReadOnlyList<string> Files => ClipContent.FilesIn(Kind, Start);
    }

    /// <summary>How much is kept: entries, bytes of all of them, of one, and of those that are only in memory.</summary>
    internal sealed record ClipLimits(int Most, long MostBytes, long MostOne, long MostInMemory)
    {
        internal static ClipLimits Usual { get; } = new(1000, 200L << 20, 20L << 20, 64L << 20);

        // Pins leave room for what is copied next, or nothing new would get in.
        internal int MostPinned => Most - Most / 10;
        internal long MostPinnedBytes => MostBytes - MostOne;
    }

    /// <summary>
    /// What was copied lately. The taskbar has the only one that takes copies in. The other processes open one to delete what is
    /// too old, and only for that.
    /// </summary>
    /// <param name="later">Runs what writes and deletes on the disk, one after the other. Encrypting a long text takes a second.</param>
    internal sealed class ClipboardHistory(string folder, ClipSettings settings, Func<DateTime> now, ClipLimits? limits = null, Action<Action>? later = null)
    {
        private sealed class Held(ClipEntry entry, byte[] print)
        {
            internal ClipEntry Entry = entry;
            internal readonly byte[] Print = print;
            internal ClipContent? Content;   // null once it is on disk
            internal bool Refused;           // the disk didn't take it
        }

        private readonly object _gate = new();
        private readonly ClipLimits _limits = limits ?? ClipLimits.Usual;
        private readonly Action<Action> _later = later ?? (work => work());
        private readonly ClipFiles _files = new(folder);
        private readonly HashSet<string> _unwanted = [];   // to be deleted, and still on the disk
        private List<Held> _held = [];                     // the newest first

        internal static string AccountFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), AppInfo.DisplayName, "clipboard");

        /// <summary>Something came, went or moved. Raised on the thread that did it.</summary>
        internal event Action? Changed;

        /// <summary>The newest first, without what is too old and only waits to be deleted.</summary>
        internal IReadOnlyList<ClipEntry> Entries
        {
            get
            {
                if (!settings.On) return [];
                var (time, span) = (now(), ClipSettings.Span(settings.Keep));
                lock (_gate) return [.. _held.Select(held => held.Entry).Where(entry => !IsOld(entry, time, span))];
            }
        }

        private static bool IsOld(ClipEntry entry, DateTime time, TimeSpan? span) => !entry.Pinned && time - entry.Time >= span;

        /// <summary>Whether an entry belongs on the disk.</summary>
        private bool Stays(ClipEntry entry) => entry.Pinned || settings.Keep != ClipKeep.Restart;

        private Held? Find(string id) => _held.Find(held => held.Entry.Id == id);

        /// <summary>Takes in a copy. The same text, files or picture again is the same entry, which goes to the top as it was copied last.</summary>
        /// <returns>The entry's number, or null when it stays out.</returns>
        internal string? Add(ClipContent content)
        {
            if (!settings.On) return null;
            var look = content.Bytes <= _limits.MostOne && content.Picture is { } picture ? ClipPicture.Look(picture) : null;
            // Without what doesn't fit or can't be read there may still be the words, or the file of a picture.
            if (content.Bytes > _limits.MostOne || content.Kind == ClipKind.Picture && look == null)
                content = new ClipContent(content.Text, Kind: content.Kind == ClipKind.Text ? ClipKind.Text : ClipKind.Files);
            if (content.Bytes > _limits.MostOne || content.Kind != ClipKind.Picture && content.Text.Length == 0) return null;
            byte[] print = PrintOf(content);
            string id;
            lock (_gate)
            {
                var known = _held.Find(held => held.Print.SequenceEqual(print));
                if (known != null) _held.Remove(known);
                id = known?.Entry.Id ?? Guid.NewGuid().ToString("N");
                var entry = new ClipEntry(id, now(), known?.Entry.Pinned == true, StartOf(content), content.Text.Length, content.Bytes + (look?.Preview.Length ?? 0),
                    content.Rich != null || content.Html != null, content.Kind, look);
                _held.Insert(0, new Held(entry, print) { Content = content });
            }
            Tidy([id]);
            Changed?.Invoke();
            return id;
        }

        /// <summary>Puts an entry on top, as if it had just been copied.</summary>
        internal void Touch(string id)
        {
            lock (_gate)
            {
                if (Find(id) is not { } held) return;
                _held.Remove(held);
                _held.Insert(0, held);
                held.Entry = held.Entry with { Time = now() };
            }
            Tidy([id]);
            Changed?.Invoke();
        }

        /// <returns>False when the pins have all the room they get.</returns>
        internal bool Pin(string id, bool on)
        {
            // Unpinned until restart, it may no longer be on the disk.
            var content = !on && settings.Keep == ClipKeep.Restart ? Read(id) : null;
            lock (_gate)
            {
                if (Find(id) is not { } held || held.Entry.Pinned == on) return true;
                var pins = _held.Where(one => one.Entry.Pinned).ToList();
                if (on && (pins.Count >= _limits.MostPinned || pins.Sum(pin => pin.Entry.Bytes) + held.Entry.Bytes > _limits.MostPinnedBytes)) return false;
                var entry = held.Entry with { Pinned = on };
                // Its time starts over, or one pinned for weeks would be gone the moment it is unpinned by mistake.
                if (IsOld(entry, now(), ClipSettings.Span(settings.Keep)))
                {
                    entry = entry with { Time = now() };
                    _held.Remove(held);
                    _held.Insert(0, held);
                }
                held.Entry = entry;
                held.Content ??= content;
            }
            Tidy([id]);
            Changed?.Invoke();
            return true;
        }

        /// <summary>The most bytes one entry can have.</summary>
        internal long MostOne => _limits.MostOne;

        internal void Remove(string id, bool unlessPinned = false)
        {
            lock (_gate)
                if (Find(id) is not { } held || held.Entry.Pinned && unlessPinned || !_held.Remove(held)) return;
            Delete([id]);
            Changed?.Invoke();
        }

        internal void Clear(bool pins)
        {
            if (pins)
            {
                lock (_gate) _held.Clear();
                Erase();
            }
            else
            {
                List<string> gone;
                lock (_gate)
                {
                    gone = [.. _held.Where(held => !held.Entry.Pinned).Select(held => held.Entry.Id)];
                    _held.RemoveAll(held => !held.Entry.Pinned);
                }
                Delete(gone);
            }
            Changed?.Invoke();
        }

        /// <summary>Deletes everything there is on the disk. For the process that turned the history off, and for an uninstall.</summary>
        internal static void Erase(string folder) => new ClipFiles(folder).Erase();

        /// <summary>The content of an entry, or null when it can't be had. One that is gone or damaged leaves the list.</summary>
        internal ClipContent? Read(string id)
        {
            lock (_gate)
            {
                if (Find(id) is not { } held) return null;
                if (held.Content != null) return held.Content;
            }
            try
            {
                if (_files.Read(id) is { } content) return content;
                if (_files.Exists(id)) return null;   // in use right now
            }
            catch (Exception error) when (ClipFiles.IsDamage(error)) { }
            catch (CryptographicException) { return null; }   // without its key right now
            Remove(id);
            return null;
        }

        /// <summary>
        /// Brings the list and the disk in line with the time, the settings and each other: reads what it doesn't have yet, and
        /// deletes what is too old, too much or no longer wanted. For the start, for every hour, and after a change in Settings.
        /// </summary>
        internal void Sweep()
        {
            if (!settings.On)
            {
                bool any;
                lock (_gate) { any = _held.Count > 0; _held.Clear(); }
                Erase();
                if (any) Changed?.Invoke();
                return;
            }
            HashSet<string> known, onDisk;
            string[] unwanted;
            List<ClipEntry> before, after;
            lock (_gate)
            {
                before = [.. _held.Select(held => held.Entry)];
                known = [.. _held.Select(held => held.Entry.Id)];
                onDisk = [.. _held.Where(held => held.Content == null).Select(held => held.Entry.Id)];
                unwanted = [.. _unwanted];
            }
            var (found, there) = _files.Look(known, unwanted);
            var doubles = new List<string>();
            var changed = new HashSet<string>();
            lock (_gate)
            {
                _unwanted.IntersectWith(there);
                // Another process deleted them.
                _held.RemoveAll(held => held.Content == null && onDisk.Contains(held.Entry.Id) && !there.Contains(held.Entry.Id));
                List<Held> read = [.. found.Where(head => Stays(head.Entry) && !_unwanted.Contains(head.Entry.Id)).OrderByDescending(head => head.Entry.Time).Select(head => new Held(head.Entry, head.Print))];
                doubles.AddRange(found.Select(head => head.Entry.Id).Except(read.Select(held => held.Entry.Id)));
                SetRight(_held, changed);
                SetRight(read, changed);
                var all = new List<Held>();
                foreach (var held in _held.Concat(read).OrderByDescending(held => held.Entry.Time))
                {
                    if (all.Find(one => one.Print.SequenceEqual(held.Print)) is not { } newer) { all.Add(held); continue; }
                    doubles.Add(held.Entry.Id);
                    if (!held.Entry.Pinned || newer.Entry.Pinned) continue;
                    newer.Entry = newer.Entry with { Pinned = true };   // copied again before its pin was read
                    changed.Add(newer.Entry.Id);
                }
                _held = all;
            }
            Delete(doubles);
            Tidy(changed);
            lock (_gate) after = [.. _held.Select(held => held.Entry)];
            if (!after.SequenceEqual(before)) Changed?.Invoke();
        }

        /// <summary>After somebody set the clock back, no entry is from the future, or it would stay that much longer. The order stays.</summary>
        private void SetRight(List<Held> ordered, HashSet<string> changed)
        {
            var latest = now();
            foreach (var held in ordered)
            {
                if (held.Entry.Time > latest)
                {
                    held.Entry = held.Entry with { Time = latest };
                    changed.Add(held.Entry.Id);
                }
                latest = held.Entry.Time.AddTicks(-1);
            }
        }

        /// <summary>Lets go of what is too much or too old, and sees that each entry is where it belongs: on the disk, or only in memory.</summary>
        private void Tidy(IReadOnlyCollection<string> changed)
        {
            var (time, span) = (now(), ClipSettings.Span(settings.Keep));
            List<string> gone, save, bring;
            lock (_gate)
            {
                gone = [.. _held.Where(held => IsOld(held.Entry, time, span)).Select(held => held.Entry.Id)];
                _held.RemoveAll(held => gone.Contains(held.Entry.Id));
                long bytes = _held.Sum(held => held.Entry.Bytes), inMemory = _held.Where(OnlyHere).Sum(held => held.Entry.Bytes);
                for (int i = _held.Count - 1; i >= 0; i--)
                {
                    var held = _held[i];
                    bool here = OnlyHere(held);
                    if (held.Entry.Pinned || _held.Count <= _limits.Most && bytes <= _limits.MostBytes && !(here && inMemory > _limits.MostInMemory)) continue;
                    bytes -= held.Entry.Bytes;
                    if (here) inMemory -= held.Entry.Bytes;
                    gone.Add(held.Entry.Id);
                    _held.RemoveAt(i);
                }
                save = [.. _held.Where(held => Stays(held.Entry) && (held.Content != null || changed.Contains(held.Entry.Id))).Select(held => held.Entry.Id)];
                bring = [.. _held.Where(held => !Stays(held.Entry) && held.Content == null).Select(held => held.Entry.Id)];
            }
            foreach (string id in bring)
            {
                var content = Read(id);
                lock (_gate) if (Find(id) is { } held) held.Content ??= content;
            }
            List<string> leave;
            lock (_gate) leave = [.. _held.Where(held => !Stays(held.Entry) && held.Content != null && (bring.Contains(held.Entry.Id) || changed.Contains(held.Entry.Id))).Select(held => held.Entry.Id)];
            Delete([.. gone, .. leave]);
            foreach (string id in save) _later(() => Save(id));
        }

        private bool OnlyHere(Held held) => held.Refused || !Stays(held.Entry);

        private void Save(string id)
        {
            ClipFiles.Head head;
            ClipContent? content;
            lock (_gate)
            {
                if (Find(id) is not { } held) return;
                (head, content) = (new ClipFiles.Head(held.Entry, held.Print), held.Content);
            }
            bool Wanted()
            {
                if (!settings.On || !Stays(head.Entry)) return false;
                lock (_gate) return Find(id)?.Entry == head.Entry;
            }
            if (!Wanted()) return;
            bool taken = _files.Write(head, content, Wanted);
            lock (_gate)
            {
                if (Find(id) is not { } held || held.Entry != head.Entry || !Stays(held.Entry)) return;
                held.Refused = !taken && content != null;
                if (!taken) return;
                held.Content = null;
                _unwanted.Remove(id);   // it was to be deleted once, and is wanted again
            }
        }

        private void Delete(IReadOnlyCollection<string> ids)
        {
            if (ids.Count == 0) return;
            lock (_gate) _unwanted.UnionWith(ids);
            _later(() =>
            {
                var left = _files.Delete(ids);
                lock (_gate) _unwanted.ExceptWith(ids.Except(left));
            });
        }

        private void Erase()
        {
            var left = _files.Erase();
            lock (_gate) _unwanted.UnionWith(left);
        }

        /// <summary>What tells two entries apart. A path copied as text isn't the file.</summary>
        private static byte[] PrintOf(ClipContent content)
        {
            using var sha = SHA256.Create();
            return [(byte)content.Kind, .. sha.ComputeHash(content.Picture ?? ClipFiles.Raw(content.Text))];
        }

        private static string StartOf(ClipContent content)
        {
            string text = content.Text;
            if (text.Length <= ClipEntry.StartLength) return text;
            int end = ClipEntry.StartLength;
            if (content.Kind != ClipKind.Text)
            {
                // Whole paths, and the first one however long it is.
                int line = text.LastIndexOf('\n', end);
                if (line < 0) line = text.IndexOf('\n');
                return line < 0 ? text : text.Substring(0, line);
            }
            return text.Substring(0, char.IsHighSurrogate(text[end - 1]) ? end - 1 : end);
        }
    }
}
