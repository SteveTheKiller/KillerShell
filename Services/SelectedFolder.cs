using System;
using System.Threading;
using KillerShell.Models;

namespace KillerShell.Services
{
    /// <summary>
    /// What the one folder selected in a pane holds, for its details strip. With folder sizes in the list it waits for the
    /// reading that goes on there. Without them it reads this folder alone, and leaves the row in the list as it is.
    /// </summary>
    /// <param name="row">The folder's row in the list.</param>
    /// <param name="measure">Reads one folder, as in FolderSizes.</param>
    /// <param name="show">Gets the size, or null when there is none, and whether it is being read right now.</param>
    internal sealed class SelectedFolder(SearchResult row, Func<string, CancellationToken, FolderSize?> measure, Action<FolderSize?, bool> show)
    {
        private FolderSizes? _from, _own;

        internal string Path { get; } = row.FilePath;

        /// <summary>The folder it is in.</summary>
        internal string Folder { get; } = row.Directory;

        /// <summary>Takes the size from the list's reading, or reads it here when that is null.</summary>
        internal void Use(FolderSizes? listing)
        {
            if (_from != null && _from == (listing ?? _own)) return;
            Leave();
            if (listing == null)
            {
                _own = new FolderSizes(Folder, measure, () => { });
                _own.Ask([Copy(row)], again: true);
            }
            else _own = null;
            _from = listing ?? _own!;
            _from.Answered += OnAnswered;
            Show();
        }

        /// <summary>Something in the folder changed. The list's own reading hears that by itself.</summary>
        internal void Changed(SearchResult now) => _own?.Touched(Copy(now));

        /// <summary>The same for a change further down, when it is among <paramref name="folders"/> (FolderSizes.Outdate).</summary>
        internal void Changed(System.Collections.Generic.HashSet<string> folders) => _own?.Touched(folders);

        /// <summary>Reads it again if another program changed something in it (FolderSizes.Look).</summary>
        internal void Look() => _own?.Look();

        /// <summary>Reads it once more, as F5 does.</summary>
        internal void Again()
        {
            _own?.Ask([Copy(row)], again: true);
        }

        /// <summary>Ends it, with the same wait as FolderSizes.Stop. The list's reading goes on.</summary>
        internal void Stop(int wait = 0)
        {
            Leave(wait);
            _from = _own = null;
        }

        private void Leave(int wait = 0)
        {
            if (_from != null) _from.Answered -= OnAnswered;
            _own?.Stop(wait);
        }

        private void OnAnswered(string path)
        {
            if (string.Equals(path, Path, StringComparison.OrdinalIgnoreCase)) Show();
        }

        private void Show() => show(_from!.SizeOf(Path), _from.IsReading(Path));

        private static SearchResult Copy(SearchResult of) => new() { FilePath = of.FilePath, Directory = of.Directory, IsDirectory = true, Modified = of.Modified };
    }
}
