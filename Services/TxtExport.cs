using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using KillerShell.Models;

namespace KillerShell.Services
{
    /// <summary>
    /// The plain-text results Export writes (Shell/Export.cs): the same five columns as the CSV, padded into
    /// aligned columns so the file reads straight in Notepad or a terminal. Column headers stay English, as the
    /// CSV's do.
    /// </summary>
    internal static class TxtExport
    {
        private static readonly string[] Headers = ["Name", "Folder", "Size (bytes)", "Modified", "Found"];
        private const string Gutter = "  ";

        internal static void Export(string outputPath, IEnumerable<SearchResult> results)
            => SafeFileWrite.Write(outputPath, Encoding.UTF8.GetPreamble()
                .Concat(Encoding.UTF8.GetBytes(Build(results))).ToArray());

        internal static string Build(IEnumerable<SearchResult> results)
        {
            var rows = new List<string[]> { Headers };
            foreach (var r in results)
            {
                string found = string.Join("; ", r.Matches.Select(m =>
                    m.Lines.Count > 0 ? $"{m.Term.ModeName} ({m.Lines.Count})" : m.Term.ModeName));
                rows.Add([OneLine(r.FileName), OneLine(r.Directory),
                    r.SizeBytes.ToString(CultureInfo.InvariantCulture), Modified(r.Modified), OneLine(found)]);
            }

            var widths = new int[Headers.Length];
            foreach (var row in rows)
                for (int c = 0; c < row.Length; c++) widths[c] = Math.Max(widths[c], row[c].Length);

            var sb = new StringBuilder();
            for (int i = 0; i < rows.Count; i++)
            {
                sb.AppendLine(Line(rows[i], widths));
                if (i == 0) sb.AppendLine(Line([.. widths.Select(w => new string('-', w))], widths));
            }
            return sb.ToString();
        }

        // Size is right-aligned so the digits line up, and no line carries trailing spaces.
        private static string Line(string[] cells, int[] widths)
        {
            var sb = new StringBuilder();
            for (int c = 0; c < cells.Length; c++)
            {
                if (c > 0) sb.Append(Gutter);
                bool last = c == cells.Length - 1;
                sb.Append(c == 2 ? cells[c].PadLeft(widths[c]) : last ? cells[c] : cells[c].PadRight(widths[c]));
            }
            // Empty trailing cells (no date, nothing found) would otherwise leave padding at the line's end.
            return sb.ToString().TrimEnd();
        }

        // A name can legally hold neither a newline nor a tab on Windows, but a found-text summary or a
        // network path from elsewhere might; either would break the columns.
        private static string OneLine(string s) => s.Replace('\r', ' ').Replace('\n', ' ').Replace('\t', ' ');

        // ISO, whatever the Windows region, as the CSV writes it.
        private static string Modified(DateTime d) =>
            d == default ? string.Empty : d.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }
}
