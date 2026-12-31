using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;

namespace KillerShell.Models
{
    /// <summary>All matches found in a single file across all search terms.</summary>
    public class SearchResult : INotifyPropertyChanged
    {
        public string FilePath  { get; set; } = string.Empty;
        public string FileName  { get; set; } = string.Empty;
        public string Directory { get; set; } = string.Empty;

        /// <summary>What the listing draws for the name: "Nickname (name)" when the item has a
        /// nickname (Services/Nicknames.cs), otherwise just the name. Sorting, type-ahead and
        /// Copy name keep using FileName.</summary>
        public string NameLabel => Services.Nicknames.Label(FilePath, FileName);

        /// <summary>What this row is in the Recycle Bin, or null everywhere else (Shell/RecycleBinView.cs).</summary>
        internal Services.BinItem? Binned { get; set; }

        /// <summary>The path to show for the row: its own, the readable one on a phone, or where an item in the Recycle Bin came from.</summary>
        public string ShownPath => Binned?.OriginalPath ?? (Services.DevicePath.Is(FilePath) ? Services.DevicePath.Shown(FilePath) : FilePath);

        /// <summary>The file the row's picture is read from.</summary>
        public string ArtPath => Binned?.Id ?? FilePath;

        private Services.CloudState _cloud;

        /// <summary>Where the file is when its folder is synced (Services/CloudFiles.cs). It changes in
        /// place, because keeping a file or freeing its space alters nothing else about the row.</summary>
        public Services.CloudState Cloud
        {
            get => _cloud;
            set
            {
                if (_cloud == value) return;
                _cloud = value;
                foreach (string name in new[] { nameof(Cloud), nameof(CloudGlyph), nameof(CloudLabel), nameof(IsOnlineOnly) })
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
                Facts = null;   // an online-only file has nothing to read until it is downloaded
            }
        }

        public bool IsOnlineOnly => _cloud == Services.CloudState.OnlineOnly;

        public string CloudGlyph => Services.CloudFiles.GlyphOf(_cloud);

        /// <summary>The mark in words, for its tooltip, a screen reader and the details strip.</summary>
        public string CloudLabel => Services.CloudFiles.LabelOf(_cloud);

        /// <summary>The list item's accessible name, which UI Automation takes from the item.</summary>
        public override string ToString() => NameLabel;

        /// <summary>Redraws the name after its nickname was set or removed.</summary>
        public void NotifyNickname()
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameLabel)));

        // Stat'd once by the engine when the file becomes a result (not per scanned
        // file), so the results view can sort by size / date like the HTML report.
        public long     SizeBytes { get; set; }
        public System.DateTime Modified { get; set; }

        // Discovery order, so "as found" can be reversed like any other sort key.
        public int Seq { get; set; }

        /// <summary>
        /// True when this entry is a folder rather than a file. Always false for a search
        /// result - the engine only ever produces files - and set when browsing a folder
        /// (Browse.cs), which lists directories and files into this same collection so that
        /// searching inside the folder you are looking at can put its hits in place rather
        /// than in a separate list.
        /// </summary>
        public bool IsDirectory { get; set; }

        private Services.FolderSize? _folderSize;

        /// <summary>What a folder holds, once it has been read (Services/FolderSizes.cs), and null until then. Apart from
        /// SizeBytes, which stays what the listing itself was told.</summary>
        internal Services.FolderSize? FolderSize
        {
            get => _folderSize;
            set
            {
                if (_folderSize == value) return;
                _folderSize = value;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeLabel)));
            }
        }

        /// <summary>What a sort by size goes by. A folder nobody has read yet counts as empty.</summary>
        public long SizeOrder => _folderSize?.Bytes ?? SizeBytes;

        public string SizeLabel
        {
            get
            {
                long b = SizeOrder;
                // An empty folder says so, or it would look like one that hasn't been read.
                if (b <= 0) return _folderSize != null ? "0 B" : string.Empty;
                if (b < 1024) return b + " B";
                double kb = b / 1024.0;
                if (kb < 1024) return kb.ToString("0") + " KB";
                double mb = kb / 1024.0;
                if (mb < 1024) return mb.ToString("0.0") + " MB";
                double gb = mb / 1024.0;
                if (gb < 1024) return gb.ToString("0.00") + " GB";
                return (gb / 1024.0).ToString("0.00") + " TB";
            }
        }

        // ── Drive rows (This PC, Browse.cs ListDrives) ─────────────
        // A drive's capacity and free space, read once when This PC is listed. Zero total means
        // the volume did not answer (an empty card reader, a dead share), and the tile then
        // shows the name alone with no bar.
        public long DriveTotalBytes { get; set; }
        public long DriveFreeBytes  { get; set; }

        public bool HasDriveSpace => DriveTotalBytes > 0;

        /// <summary>The used share of the drive, 0 to 1, for the tile's bar.</summary>
        public double DriveUsedFraction => DriveTotalBytes <= 0 ? 0
            : System.Math.Min(1, System.Math.Max(0, (DriveTotalBytes - DriveFreeBytes) / (double)DriveTotalBytes));

        /// <summary>The bar's color band: 0 green, 1 yellow once the drive is 80% full,
        /// 2 red only when it is 95% full and genuinely close to running out.</summary>
        public int DriveSpaceLevel => !HasDriveSpace ? 0
            : DriveUsedFraction >= 0.95 ? 2
            : DriveUsedFraction >= 0.80 ? 1 : 0;

        /// <summary>"212 GB free of 476 GB" in the current language.</summary>
        public string DriveFreeLabel => !HasDriveSpace ? string.Empty
            : string.Format(Shell.MainWindow.LocStatic("Str_Drive_FreeOf"),
                            DriveSize(DriveFreeBytes), DriveSize(DriveTotalBytes));

        /// <summary>Three significant digits, the way Explorer writes drive sizes: 476 GB,
        /// 31.9 GB, 1.81 TB.</summary>
        internal static string DriveSize(long bytes)
        {
            string[] units = ["B", "KB", "MB", "GB", "TB", "PB"];
            double v = System.Math.Max(0, bytes);
            int u = 0;
            while (v >= 1000 && u < units.Length - 1) { v /= 1024; u++; }
            string format = u == 0 || v >= 100 ? "0" : v >= 10 ? "0.#" : "0.##";
            return v.ToString(format, System.Globalization.CultureInfo.CurrentCulture) + " " + units[u];
        }

        // The culture's short date and short time ("9/14/2026 10:09 PM" under en-US), which is
        // what Explorer's date columns show. One format for every date the listing draws.
        internal static string DateLabel(System.DateTime d) =>
            d == default ? string.Empty : d.ToString("g", System.Globalization.CultureInfo.CurrentCulture);

        /// <summary>The same without the time, for a column with no room for it (Shell/ColumnFit.cs).</summary>
        internal static string DayLabel(System.DateTime d) =>
            d == default ? string.Empty : d.ToString("d", System.Globalization.CultureInfo.CurrentCulture);

        public string ModifiedLabel => DateLabel(Modified);

        // Stat'd alongside Modified wherever the listing already holds the file's info, so the
        // Created column and its sort never go back to the disk per row.
        public System.DateTime Created { get; set; }

        public string CreatedLabel => DateLabel(Created);

        /// <summary>The shell's name for this kind of file ("PDF Document", "File folder"),
        /// cached per extension (Services/ShellTypeNames.cs). A phone or camera itself has none.</summary>
        public string TypeName => Services.DevicePath.Is(FilePath) && !Services.DevicePath.CanHold(FilePath) ? string.Empty
            : Services.ShellTypeNames.For(FilePath, IsDirectory);

        // Explorer's date buckets, as the key the details view groups on (DateGroups.cs).
        public int ModifiedGroup => Services.DateGroups.KeyFor(Modified);
        public int CreatedGroup  => Services.DateGroups.KeyFor(Created);
        public int SizeGroup     => IsDirectory ? Services.GroupKeys.Unspecified : Services.SizeGroups.KeyFor(SizeBytes);

        // ── What the file says about itself (Services/FileFacts.cs) ─
        private Services.FileFacts? _facts;

        /// <summary>Null until the file has been read, which happens only when a column or a sort needs it.</summary>
        internal Services.FileFacts? Facts
        {
            get => _facts;
            set
            {
                if (_facts == value) return;
                _facts = value;
                foreach (string name in new[] { nameof(DimensionsLabel), nameof(DurationLabel), nameof(Artist), nameof(DateTaken), nameof(DateTakenLabel), nameof(FactsUnread) })
                    PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(name));
            }
        }

        /// <summary>What a row on screen watches to know it should ask (Controls/RowFacts.cs).</summary>
        public bool FactsUnread => _facts == null;

        public string DimensionsLabel => _facts is { Width: > 0 } f ? f.Width + " × " + f.Height : string.Empty;
        public long   PixelCount      => _facts is { } f ? (long)f.Width * f.Height : 0;
        public System.TimeSpan Duration => _facts?.Duration ?? System.TimeSpan.Zero;
        public string DurationLabel   => Duration <= System.TimeSpan.Zero ? string.Empty
            : ((long)Duration.TotalHours).ToString("00") + Duration.ToString(@"\:mm\:ss");
        public string Artist          => _facts?.Artist ?? string.Empty;
        public System.DateTime DateTaken => _facts?.Taken ?? default;
        public string DateTakenLabel  => DateLabel(DateTaken);
        public int    DateTakenGroup  => DateTaken == default ? Services.GroupKeys.Unspecified : Services.DateGroups.KeyFor(DateTaken);

        /// <summary>Directory with zero-width break opportunities after each backslash,
        /// so wrapped paths break cleanly at separators instead of mid-name.</summary>
        public string DirectoryWrapped => Directory.Replace("\\", "\\" + (char)0x200B);

        // Collapsed by default: the list shows just the filename row; clicking a
        // result (or Expand all) reveals the folder + content matches beneath it.
        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set { _isExpanded = value; PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(IsExpanded))); }
        }

        public event PropertyChangedEventHandler? PropertyChanged;

        public List<TermMatch> Matches { get; set; } = [];

        public int TotalMatchCount => Matches.Sum(m => m.Lines.Count > 0 ? m.Lines.Count : 1);

        /// <summary>Real shell icon for this file type (cached per extension; resolved lazily
        /// when the virtualized row is realized, so only visible rows pay for it).</summary>
        public System.Windows.Media.ImageSource? Icon => Services.IconCache.For(ArtPath, 32, IsDirectory);

        /// <summary>
        /// Applied after an on-disk rename so the SAME object updates in place instead of being
        /// removed-and-replaced (BrowseWatcher.ApplyWatchChanges). Keeping the object identity is
        /// the point: it is what selection and the details-pane preview are keyed on, and a
        /// remove-then-add briefly let a recycled virtualized row show another item's already-
        /// decoded thumbnail after a rename (2026-08-03).
        /// </summary>
        public void ApplyRename(string newPath, string newName)
        {
            // A download is called .part or .crdownload until it is complete, so it has only now become a picture or a song.
            bool sameKind = string.Equals(System.IO.Path.GetExtension(FileName), System.IO.Path.GetExtension(newName), System.StringComparison.OrdinalIgnoreCase);
            FilePath = newPath;
            FileName = newName;
            if (!sameKind) Facts = null;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FileName)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(NameLabel)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FilePath)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TypeName)));
        }

        /// <summary>Only matches with line hits - filename-term matches carry no useful
        /// detail rows (the query summary in the header already says what was searched).</summary>
        public IEnumerable<TermMatch> ContentMatches => Matches.Where(m => m.Lines.Count > 0);

        /// <summary>"(n)" when there is more than one hit; empty otherwise.</summary>
        public string CountBadge => TotalMatchCount > 1 ? $"({TotalMatchCount:N0})" : string.Empty;
    }

    /// <summary>Matches for one SearchTerm within a file.</summary>
    public class TermMatch
    {
        public SearchTerm Term { get; set; } = null!;

        /// <summary>
        /// Populated for Content terms.
        /// Empty for FileName terms (the filename itself is the match).
        /// </summary>
        public List<LineMatch> Lines { get; set; } = [];
    }

    /// <summary>A single matched line - WPF-bindable (properties, not ValueTuple fields).</summary>
    public class LineMatch
    {
        public int    LineNumber { get; set; }
        public string LineText   { get; set; } = string.Empty;
    }
}
