using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>A row of the clipboard card: an entry, or the heading of a day.</summary>
    internal sealed class ClipRow : IPopupRow
    {
        internal ClipRow(string heading) => Name = heading;

        internal ClipRow(ClipEntry entry, string when, string pinned)
        {
            Entry = entry;
            Lines = ClipList.Preview(entry.Start);
            string line = string.Join(" ", Lines.Split(['\n', ' '], StringSplitOptions.RemoveEmptyEntries));
            Name = entry.Pinned && pinned.Length > 0 ? line + ", " + pinned : line;
            When = BidiText.Date(when) ?? when;
        }

        internal ClipEntry? Entry { get; }

        /// <summary>What a screen reader says.</summary>
        public string Name { get; }
        public bool Heading => Entry == null;
        public string Lines { get; } = "";

        /// <summary>One long line may take three rows. Text that has lines of its own keeps them, each cut at the edge.</summary>
        public TextWrapping Wrapping => Lines.Contains("\n") ? TextWrapping.NoWrap : TextWrapping.Wrap;

        /// <summary>By its own first letter, so a sentence in Hebrew reads right in an English window.</summary>
        public FlowDirection Reads => BidiText.ReadsRightToLeft(Lines) == true ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        public string When { get; } = "";
        public string Glyph => char.ConvertFromUtf32(Entry?.Pinned == true ? 0xE840 : 0xE8E4);
    }

    /// <summary>What the clipboard card lists and how it finds things. Free of Windows calls.</summary>
    internal static class ClipList
    {
        internal const int LongestLine = 300;
        private const int MostLines = 3, MostMarks = 20;

        /// <param name="now">The time here.</param>
        /// <param name="text">The words for a text's key.</param>
        /// <param name="further">The entries that have what was typed further on than their start.</param>
        internal static IReadOnlyList<ClipRow> Rows(IEnumerable<ClipEntry> entries, DateTime now, CultureInfo culture, Func<string, string> text, string typed, bool pinsOnly, ICollection<string>? further = null)
        {
            string[] words = Words(typed);
            var rows = new List<ClipRow>();
            int day = -1;
            foreach (var entry in entries.Where(entry => (entry.Pinned || !pinsOnly) && (Has(entry.Start, words) || further?.Contains(entry.Id) == true)))
            {
                var copied = entry.Time.ToLocalTime();
                int own = DateGroups.KeyFor(copied, now.Date, culture.DateTimeFormat.FirstDayOfWeek);
                if (own != day) rows.Add(new ClipRow(text(DateGroups.ResourceKey(day = own))));
                rows.Add(new ClipRow(entry, When(copied, now, culture), text("Str_Launcher_Pinned")));
            }
            return rows;
        }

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
