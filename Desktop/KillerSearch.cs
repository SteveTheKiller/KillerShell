using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>What the menu finds when it opens in the middle of the screen: a sum, the apps and tools LauncherList
    /// ranks, the Windows settings, power commands and files. Free of Windows calls and of WPF.</summary>
    internal static class KillerSearch
    {
        /// <summary>Where the menu opens: "Center", or beside the bar.</summary>
        internal const string PlaceSetting = "LauncherPlace", Center = "Center";

        internal const string Sum = "sum", Power = "power:", PagePrefix = "pc:";

        /// <summary>How many tiles across the narrowest menu holds.</summary>
        internal const int Narrowest = 6;

        /// <summary>The Windows settings as tools, each opening Settings on its page. KillerShell's own are left to its Settings tool.</summary>
        internal static IEnumerable<LauncherTool> Pages(Func<string, string> name, Func<string, string>? english = null)
            => Tools.SettingsMap.Parts.Where(part => !part.Own).Select(part => new LauncherTool(PagePrefix + part.Id, name(part.NameKey), (english ?? name)(part.NameKey), part.Words, part.Glyph,
                Shell.MainWindow.PcSettingsFlag + ":" + part.Id));

        /// <summary>Everything but the files, which take longer. What nothing matches goes to the Run box.</summary>
        internal static IReadOnlyList<LauncherRow> Find(string typed, IReadOnlyList<InstalledApp> apps, IReadOnlyList<LauncherTool> tools,
            IReadOnlyList<LauncherTool> commands, IReadOnlyList<string> recent, string run, CultureInfo culture)
        {
            if (string.IsNullOrWhiteSpace(typed)) return [];
            var rows = new List<LauncherRow>();
            if (QuickMath.Answer(typed, culture) is { } answer) rows.Add(new LauncherRow("= " + answer, Tool: new LauncherTool(Sum, "", "", "", 0xE8EF, answer)));
            rows.AddRange(Commands(whole: true));
            rows.AddRange(LauncherList.Find(typed, apps, tools, recent));
            rows.AddRange(Commands(whole: false));
            IEnumerable<LauncherRow> Commands(bool whole) => commands.Where(command => SpeltOut(typed, command) == whole).Select(command => new LauncherRow(command.Name, Tool: command));
            if (rows.Count == 0) rows.Add(RunRow(run, typed));
            return rows;
        }

        internal static LauncherRow RunRow(string name, string typed) => new(name, Tool: new LauncherTool("run", "", "", "", 0xE7AC, typed));

        /// <summary>The rows with the files that were found after them, ahead of a lone Run box.</summary>
        internal static IReadOnlyList<LauncherRow> WithFiles(IReadOnlyList<LauncherRow> rows, IReadOnlyList<string> files, string heading)
        {
            if (files.Count == 0) return rows;
            var found = files.Select(file => new LauncherRow(Path.GetFileName(file)) { File = file, Detail = Path.GetDirectoryName(file) ?? "" }).Prepend(new LauncherRow(heading));
            return rows.Count == 1 && rows[0].Tool?.Id == "run" ? [.. found, .. rows] : [.. rows, .. found];
        }

        /// <summary>Restarting on a slip of the keyboard would be a poor surprise. A power command comes first only for its whole
        /// name (true), last for the first four letters or more (false), and otherwise not at all.</summary>
        private static bool? SpeltOut(string typed, LauncherTool command)
        {
            string query = CommandSearch.Normalize(typed);
            string[] names = [.. new[] { command.Name, command.English, command.Keywords }.Select(CommandSearch.Normalize)];
            return query.Length == 0 ? null : names.Contains(query) ? true
                : query.Length >= 4 && names.Any(name => name.StartsWith(query, StringComparison.Ordinal)) ? false : null;
        }

        /// <summary>How many tiles across each group gets, side by side, in a menu that has room for so many. Groups that come
        /// out about as tall as each other share it equally. Otherwise each has just enough for the fewest rows that fit,
        /// so one with little in it leaves its room to the others. None is narrower than its heading needs (least).</summary>
        internal static int[] Share(IReadOnlyList<int> tiles, IReadOnlyList<int> least, int across)
        {
            static int Rows(int many, int wide) => (many + wide - 1) / wide;
            int equal = Math.Max(1, across / tiles.Count);
            int[] shares = [.. tiles.Select(_ => equal)];
            if (tiles.All(many => many >= equal) && tiles.Max(many => Rows(many, equal)) - tiles.Min(many => Rows(many, equal)) <= 1) return shares;
            for (int rows = 1; rows <= tiles.Max(); rows++)
            {
                int[] needed = [.. tiles.Zip(least, (many, fewest) => Math.Max(fewest, Rows(many, rows)))];
                if (needed.Sum() <= (rows == 1 ? Math.Min(across, Narrowest) : across)) return needed;   // more make a long strip of a single row
            }
            return shares;
        }

        /// <summary>The middle of the screen and half its width, within reason and up to the most it can fill, and as tall as
        /// what is in it up to three fifths of the screen. In pixels.</summary>
        internal static DesktopNative.Rect Place(DesktopNative.Rect screen, double scale, int wanted, double most = 1200)
        {
            int Pixels(double units) => (int)Math.Round(units * scale);
            int wide = Math.Min(screen.Width, Math.Max(Pixels(640), Math.Min(Pixels(Math.Min(1200, most)), screen.Width / 2)));
            int high = Math.Min(wanted, screen.Height * 3 / 5);
            int left = screen.Left + (screen.Width - wide) / 2, top = screen.Top + (screen.Height - high) / 2;
            return new DesktopNative.Rect { Left = left, Top = top, Right = left + wide, Bottom = top + high };
        }
    }
}
