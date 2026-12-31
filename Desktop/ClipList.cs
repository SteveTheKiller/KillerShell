using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>A row of the clipboard card: an entry, or the heading of a day.</summary>
    internal sealed class ClipRow : IPopupRow
    {
        internal ClipRow(string heading) => Name = heading;

        /// <param name="text">The words for a text's key.</param>
        /// <param name="gone">The files that aren't where they were.</param>
        internal ClipRow(ClipEntry entry, string when, Func<string, string> text, ICollection<string>? gone = null)
        {
            Entry = entry;
            _isGone = entry.Kind == ClipKind.Files && ClipList.Missing(entry, gone).Count > 0;
            (Lines, Detail) = entry.Kind switch
            {
                ClipKind.Files => (ClipList.Names(entry), _isGone ? ClipList.Gone(entry, gone, text) : ClipList.Folder(entry)),
                ClipKind.Picture => (entry.Files.Count > 0 ? ClipList.Names(entry) : text("Str_Pc_Picture"), ClipList.Size(entry)),
                _ => (ClipList.Preview(entry.Start), ""),
            };
            string[] parts =
            [
                entry.Kind == ClipKind.Picture && entry.Files.Count > 0 ? text("Str_Pc_Picture") : "",
                string.Join(" ", Lines.Split(['\n', ' '], StringSplitOptions.RemoveEmptyEntries)), Detail, entry.Pinned ? text("Str_Launcher_Pinned") : "",
            ];
            Name = string.Join(", ", parts.Where(part => part.Length > 0));
            When = BidiText.Date(when) ?? when;
        }

        private readonly bool _isGone;
        private bool _looked;
        private ImageSource? _look;

        internal ClipEntry? Entry { get; }

        /// <summary>What a screen reader says.</summary>
        public string Name { get; }
        public bool Heading => Entry == null;
        public bool Worded => Heading;
        public string Lines { get; } = "";

        /// <summary>One long line may take three rows. Text that has lines of its own keeps them, each cut at the edge.</summary>
        public TextWrapping Wrapping => Lines.Contains("\n") ? TextWrapping.NoWrap : TextWrapping.Wrap;

        /// <summary>By its own first letter, so a sentence in Hebrew reads right in an English window.</summary>
        public FlowDirection Reads => BidiText.ReadsRightToLeft(Lines) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public string When { get; } = "";

        /// <summary>Under the lines: the folder of files or what is missing of them, and how big a picture is.</summary>
        public string Detail { get; } = "";
        public FlowDirection DetailReads => BidiText.ReadsRightToLeft(Detail) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;

        /// <summary>The small picture, made when the row comes into view.</summary>
        public ImageSource? Look
        {
            get
            {
                if (!_looked) (_looked, _look) = (true, Entry?.Look is { } look ? ClipPicture.Open(look.Preview) : null);
                return _look;
            }
        }

        public string Glyph => char.ConvertFromUtf32(Entry switch
        {
            { Pinned: true } => 0xE840,
            { Kind: ClipKind.Files } => _isGone ? 0xE7BA : 0xE8A5,
            { Kind: ClipKind.Picture } => 0xEB9F,
            _ => 0xE8E4,
        });

        /// <summary>The Killer icon, where that code means something else.</summary>
        public string? GlyphName => Glyph switch { "\uE8A5" => "document", "\uE8E4" => "text-short", _ => null };
    }

    /// <summary>What the clipboard card lists and how it finds things. Free of Windows calls.</summary>
    internal static class ClipList
    {
        internal const int LongestLine = 300;
        private const int MostLines = 3, MostMarks = 20, MostNamed = 10;

        /// <param name="now">The time here.</param>
        /// <param name="text">The words for a text's key.</param>
        /// <param name="further">The entries that have what was typed further on than their start.</param>
        /// <param name="gone">The files that aren't where they were.</param>
        internal static IReadOnlyList<ClipRow> Rows(IEnumerable<ClipEntry> entries, DateTime now, CultureInfo culture, Func<string, string> text, string typed, bool pinsOnly,
            ICollection<string>? further = null, ICollection<string>? gone = null)
        {
            string[] words = Words(typed);
            var rows = new List<ClipRow>();
            int day = -1;
            // A picture is found by that word and by its size, as it says them itself.
            string Said(ClipEntry entry) => entry.Kind == ClipKind.Picture ? text("Str_Pc_Picture") + " " + Size(entry) + " " + entry.Start : entry.Start;
            foreach (var entry in entries.Where(entry => (entry.Pinned || !pinsOnly) && (Has(Said(entry), words) || further?.Contains(entry.Id) == true)))
            {
                var copied = entry.Time.ToLocalTime();
                int own = DateGroups.KeyFor(copied, now.Date, culture.DateTimeFormat.FirstDayOfWeek);
                if (own != day) rows.Add(new ClipRow(text(DateGroups.ResourceKey(day = own))));
                rows.Add(new ClipRow(entry, When(copied, now, culture), text, gone));
            }
            return rows;
        }

        // ── Files and pictures ──────────────────────────────────────────────────────────────────

        /// <summary>One name on each line, and how many more there are when they don't all fit.</summary>
        internal static string Names(ClipEntry entry)
        {
            var names = entry.Files.Select(NameOf).ToList();
            if (names.Count <= MostLines && entry.Whole) return string.Join("\n", names);
            return string.Join("\n", names.Take(MostLines - 1).Append(entry.Whole ? BidiText.LeftToRight("+" + (names.Count - MostLines + 1)) ?? "" : "\u2026"));
        }

        /// <summary>A file's name in its own direction, or all of it for a drive or a share, which has none.</summary>
        private static string NameOf(string path) => BidiText.Isolate(Parted(path).Name) ?? path;

        /// <summary>The folder that all of them are in, or nothing.</summary>
        internal static string Folder(ClipEntry entry)
        {
            var folders = entry.Files.Select(file => Parted(file).Folder).Distinct(StringComparer.OrdinalIgnoreCase).Take(2).ToList();
            return folders.Count == 1 ? BidiText.LeftToRight(folders[0]) ?? "" : "";
        }

        // By hand, because any program can put anything on the clipboard as a path, and .NET's own Path fails at much of it.
        private static (string Folder, string Name) Parted(string path)
        {
            int end = path.TrimEnd('\\').Length, at = end > 0 ? path.LastIndexOf('\\', end - 1) : -1;
            string folder = at < 0 ? "" : path.Substring(0, at);
            bool share = path.StartsWith(@"\\", StringComparison.Ordinal) && folder.LastIndexOf('\\') < 2;
            if (folder.Length == 0 || share) return ("", path);
            return (folder.EndsWith(":", StringComparison.Ordinal) ? folder + "\\" : folder, path.Substring(at + 1, end - at - 1));
        }

        /// <summary>The drive or the share a file is on, or nothing when the path doesn't say.</summary>
        internal static string RootOf(string path)
        {
            if (path.Length > 3 && path[1] == ':' && path[2] == '\\') return path.Substring(0, 3);
            if (!path.StartsWith(@"\\", StringComparison.Ordinal) || path.Length < 3 || path[2] is '?' or '.') return "";
            int share = path.IndexOf('\\', 2), end = share < 0 ? -1 : path.IndexOf('\\', share + 1);
            return end > share + 1 ? path.Substring(0, end) : "";
        }

        internal static IReadOnlyList<string> Missing(ClipEntry entry, ICollection<string>? gone)
            => gone is not { Count: > 0 } ? [] : [.. entry.Files.Where(gone.Contains)];

        /// <summary>Which files aren't there any more, with the whole path when it was only one.</summary>
        internal static string Gone(ClipEntry entry, ICollection<string>? gone, Func<string, string> text)
            => string.Format(CultureInfo.CurrentCulture, text("Str_Clip_Gone"),
                entry.Files.Count == 1 ? BidiText.LeftToRight(entry.Files[0]) : string.Join(", ", Missing(entry, gone).Take(MostNamed).Select(NameOf)));

        internal static string Size(ClipEntry entry) => entry.Look is { } look ? look.Width + " \u00D7 " + look.Height : "";

        /// <summary>The entries whose start doesn't have what was typed, but whose rest might. That has to be read from the disk.</summary>
        internal static IReadOnlyList<ClipEntry> LookFurther(IEnumerable<ClipEntry> entries, string typed)
        {
            string[] words = Words(typed);
            return words.Length == 0 ? [] : [.. entries.Where(entry => !entry.Whole && !Has(entry.Start, words))];
        }

        internal static bool Has(string text, string typed) => Has(text, Words(typed));

        private static bool Has(string text, string[] words) => words.All(word => text.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0);

        private static string[] Words(string typed) => typed.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

        /// <summary>The time of day, with the weekday when it was longer ago than yesterday, and then only the date.</summary>
        internal static string When(DateTime copied, DateTime now, CultureInfo culture)
        {
            int days = (now.Date - copied.Date).Days;
            return days > 6 ? copied.ToString("d", culture) : (days > 1 ? copied.ToString("ddd", culture) + " " : "") + copied.ToString("t", culture);
        }

        /// <summary>The first lines that have something in them, without the indent they share.</summary>
        internal static string Preview(string text)
        {
            var lines = text.Split('\r', '\n').Select(Plain).Where(line => line.Trim().Length > 0).Take(MostLines).ToList();
            if (lines.Count == 0) return Marks(text);
            int indent = lines.Min(line => line.Length - line.TrimStart().Length);
            return string.Join("\n", lines.Select(line => line.Substring(indent, Math.Min(line.Length - indent, LongestLine)).TrimEnd()));
        }

        private static string Plain(string line)
        {
            // Only at the start of a line does a tab stand for more than a space.
            int tabs = line.Length - line.TrimStart('\t').Length;
            return new string(' ', 4 * tabs) + string.Concat(line.Skip(tabs).Select(letter => char.IsControl(letter) ? ' ' : letter));
        }

        /// <summary>Only spaces were copied. They show as a text editor shows them.</summary>
        private static string Marks(string text)
            => string.Concat(text.Replace("\r\n", "\n").Take(MostMarks).Select(letter => letter is '\n' or '\r' ? '\u21B5' : letter == '\t' ? '\u2192' : '\u00B7'));
    }
}
