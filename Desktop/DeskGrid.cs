using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>One icon's place: a screen, by the name that survives a restart, and a cell of its grid.</summary>
    internal sealed record DeskSpot(string Screen, int Column, int Row);

    /// <summary>How many icons fit on a screen.</summary>
    internal sealed record DeskArea(string Screen, int Columns, int Rows);

    /// <summary>
    /// Where the desktop's icons go. What is saved is where each one belongs, and what is shown makes do with the screens there
    /// are, so unplugging a monitor for an hour costs nobody their layout.
    /// </summary>
    internal static class DeskGrid
    {
        internal const string Setting = "DesktopIcons";

        /// <param name="keys">The icons, in the order new ones are put down.</param>
        /// <param name="areas">The connected screens, the main one first.</param>
        internal static Dictionary<string, DeskSpot> Arrange(IReadOnlyList<string> keys, IReadOnlyDictionary<string, DeskSpot> saved, IReadOnlyList<DeskArea> areas)
        {
            var spots = new Dictionary<string, DeskSpot>(StringComparer.OrdinalIgnoreCase);
            if (areas.Count == 0) return spots;
            var taken = new HashSet<DeskSpot>();

            // Every icon that can have its own spot gets it before any other is fitted in.
            foreach (string key in keys)
                if (saved.TryGetValue(key, out var spot) && IsOn(spot, areas) && taken.Add(spot)) spots[key] = spot;
            foreach (string key in keys)
            {
                if (spots.ContainsKey(key)) continue;
                DeskSpot? spot = saved.TryGetValue(key, out var wanted) && areas.FirstOrDefault(area => area.Screen == wanted.Screen) is { } own
                    ? Nearest(wanted, own, taken) : null;
                spot ??= areas.Select(area => Cells(area).FirstOrDefault(cell => !taken.Contains(cell))).FirstOrDefault(cell => cell != null)
                    ?? new DeskSpot(areas[0].Screen, areas[0].Columns - 1, areas[0].Rows - 1);   // all full: they pile up in the last one
                taken.Add(spot);
                spots[key] = spot;
            }
            return spots;
        }

        /// <summary>What to save after showing <paramref name="shown"/>: a new icon where it landed, and one that only made do
        /// where it really belongs.</summary>
        internal static Dictionary<string, DeskSpot> Keep(IEnumerable<string> keys, IReadOnlyDictionary<string, DeskSpot> saved,
            IReadOnlyDictionary<string, DeskSpot> shown, IReadOnlyList<DeskArea> areas)
        {
            var kept = new Dictionary<string, DeskSpot>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in keys)
                if (saved.TryGetValue(key, out var own) && !IsOn(own, areas)) kept[key] = own;
                else if (shown.TryGetValue(key, out var spot)) kept[key] = spot;
            return kept;
        }

        /// <summary>Moves icons together so that <paramref name="held"/> lands on <paramref name="target"/>. Nothing else moves:
        /// where a spot is taken, the icon goes to the nearest free one.</summary>
        internal static Dictionary<string, DeskSpot> Move(IReadOnlyDictionary<string, DeskSpot> spots, IReadOnlyCollection<string> moving,
            string held, DeskSpot target, DeskArea area)
        {
            var moved = new Dictionary<string, DeskSpot>(StringComparer.OrdinalIgnoreCase);
            var going = new HashSet<string>(moving, StringComparer.OrdinalIgnoreCase);
            foreach (var pair in spots)
                if (!going.Contains(pair.Key)) moved[pair.Key] = pair.Value;
            var taken = new HashSet<DeskSpot>(moved.Values);
            var from = spots.TryGetValue(held, out var start) ? start : target;

            // The one under the pointer first, since that is the one being aimed.
            foreach (string key in going.OrderBy(key => !string.Equals(key, held, StringComparison.OrdinalIgnoreCase)))
            {
                bool together = spots.TryGetValue(key, out var old) && old.Screen == from.Screen;
                var wanted = together ? new DeskSpot(area.Screen, target.Column + old.Column - from.Column, target.Row + old.Row - from.Row) : target;
                var spot = Nearest(wanted, area, taken) ?? new DeskSpot(area.Screen, area.Columns - 1, area.Rows - 1);
                taken.Add(spot);
                moved[key] = spot;
            }
            return moved;
        }

        /// <summary>The icon an arrow key goes to, or null at the edge: the nearest one that way, where being out of line counts
        /// double.</summary>
        internal static string? Next(IReadOnlyDictionary<string, DeskSpot> spots, DeskSpot from, int across, int down)
            => spots.Where(pair => pair.Value.Screen == from.Screen)
                .Select(pair => (pair.Key, Ahead: (pair.Value.Column - from.Column) * across + (pair.Value.Row - from.Row) * down,
                    Aside: Math.Abs((pair.Value.Column - from.Column) * down) + Math.Abs((pair.Value.Row - from.Row) * across)))
                .Where(icon => icon.Ahead > 0).OrderBy(icon => icon.Ahead + 2 * icon.Aside).ThenBy(icon => icon.Aside).Select(icon => icon.Key).FirstOrDefault();

        private static bool IsOn(DeskSpot spot, IReadOnlyList<DeskArea> areas)
            => areas.Any(area => area.Screen == spot.Screen && spot.Column < area.Columns && spot.Row < area.Rows);

        private static IEnumerable<DeskSpot> Cells(DeskArea area)
            => from column in Enumerable.Range(0, area.Columns) from row in Enumerable.Range(0, area.Rows) select new DeskSpot(area.Screen, column, row);

        private static DeskSpot? Nearest(DeskSpot wanted, DeskArea area, HashSet<DeskSpot> taken)
        {
            int column = Math.Max(0, Math.Min(area.Columns - 1, wanted.Column)), row = Math.Max(0, Math.Min(area.Rows - 1, wanted.Row));
            return Cells(area).Where(cell => !taken.Contains(cell))
                .OrderBy(cell => (cell.Column - column) * (cell.Column - column) + (cell.Row - row) * (cell.Row - row)).FirstOrDefault();
        }

        // One line for each icon. Neither a file name nor Windows' name for a screen can hold the bar between the parts.
        internal static string Save(IReadOnlyDictionary<string, DeskSpot> spots)
            => string.Join("\n", spots.OrderBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => string.Format(CultureInfo.InvariantCulture, "{0}|{1}|{2}|{3}", pair.Key, pair.Value.Screen, pair.Value.Column, pair.Value.Row)));

        internal static Dictionary<string, DeskSpot> Load(string? saved)
        {
            var spots = new Dictionary<string, DeskSpot>(StringComparer.OrdinalIgnoreCase);
            foreach (string line in (saved ?? "").Split('\n'))
            {
                string[] parts = line.Split('|');
                if (parts.Length == 4 && int.TryParse(parts[2], NumberStyles.None, CultureInfo.InvariantCulture, out int column)
                    && int.TryParse(parts[3], NumberStyles.None, CultureInfo.InvariantCulture, out int row))
                    spots[parts[0]] = new DeskSpot(parts[1], column, row);
            }
            return spots;
        }
    }
}
