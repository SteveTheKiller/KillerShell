using System;
using System.Collections.Generic;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>
    /// The photos drawn in tiles, each at the pixel sizes it was read at, up to a limit in bytes. The one
    /// used longest ago goes first. A photo that can't be read is kept as null, so it is tried once.
    /// </summary>
    internal sealed class PhotoCache(long limit)
    {
        private sealed class Entry
        {
            internal string Path = string.Empty;
            internal int Pixels;
            internal long Written, Bytes;
            internal BitmapSource? Photo;
        }

        private readonly Dictionary<string, LinkedListNode<Entry>> _entries = new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<Entry> _oldestFirst = new();
        private long _bytes;

        /// <summary>False when the file, as it was last written, hasn't been read at this size.</summary>
        internal bool TryGet(string path, int pixels, long written, out BitmapSource? photo)
        {
            lock (_entries)
            {
                photo = null;
                if (!_entries.TryGetValue(Key(path, pixels, written), out var node)) return false;
                _oldestFirst.Remove(node);
                _oldestFirst.AddLast(node);
                photo = node.Value.Photo;
                return true;
            }
        }

        /// <summary>The largest one read of this file, or null.</summary>
        internal BitmapSource? Largest(string path, long written)
        {
            lock (_entries)
            {
                Entry? best = null;
                foreach (var entry in _oldestFirst)
                    if (entry.Photo != null && entry.Written == written && entry.Pixels > (best?.Pixels ?? 0)
                        && string.Equals(entry.Path, path, StringComparison.OrdinalIgnoreCase)) best = entry;
                return best?.Photo;
            }
        }

        internal void Add(string path, int pixels, long written, BitmapSource? photo)
        {
            // The entry itself costs something too, so unreadable files can't pile up for nothing.
            long bytes = 256 + (photo == null ? 0 : (long)photo.PixelWidth * photo.PixelHeight * 4);
            string key = Key(path, pixels, written);
            lock (_entries)
            {
                if (_entries.TryGetValue(key, out var old)) Remove(key, old);
                _entries[key] = _oldestFirst.AddLast(new Entry { Path = path, Pixels = pixels, Written = written, Bytes = bytes, Photo = photo });
                _bytes += bytes;
                while (_bytes > limit && _oldestFirst.First is { } first && first != _oldestFirst.Last)
                    Remove(Key(first.Value.Path, first.Value.Pixels, first.Value.Written), first);
            }
        }

        private void Remove(string key, LinkedListNode<Entry> node)
        {
            _entries.Remove(key);
            _oldestFirst.Remove(node);
            _bytes -= node.Value.Bytes;
        }

        private static string Key(string path, int pixels, long written) => path + "|" + pixels + "|" + written;
    }
}
