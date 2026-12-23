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

        // The pages of Tools/PcCategories.cs by name. Building the pages themselves asks Windows for all they show.
        private static readonly (string Id, string NameKey, int Glyph, string Keywords)[] SettingsPages =
        [
            ("display", "Str_Pc_DisplayPage", 0xE7F4, "monitor screen resolution scale refresh rate brightness hdr"),
            ("night", "Str_Pc_NightLight", 0xE708, "blue light warm"),
            ("sound", "Str_Pc_Sound", 0xE767, "audio volume speaker headphones microphone"),
            ("power", "Str_Pc_Power", 0xE945, "battery sleep lid energy"),
            ("notifications", "Str_Tray_Notifications", 0xEA8F, "alerts do not disturb focus"),
            ("storage", "Str_Pc_Storage", 0xEDA2, "disk space drive cleanup"),
            ("about", "Str_Pc_About", 0xE946, "computer name rename specs processor memory version"),
            ("bluetooth", "Str_Pc_Bluetooth", 0xE702, "wireless pair headphones devices"),
            ("mouse", "Str_Pc_MouseTouchpad", 0xE962, "pointer speed scroll cursor"),
            ("keyboard", "Str_Pc_Keyboard", 0xE765, "repeat typing"),
            ("printers", "Str_Pc_Printers", 0xE749, "print queue scanner"),
            ("wifi", "Str_Pc_Wifi", 0xE701, "wireless network internet"),
            ("network", "Str_Pc_Addresses", 0xE968, "ip address dns ethernet adapter internet"),
            ("background", "Str_Pc_Background", 0xEB9F, "wallpaper picture desktop"),
            ("colors", "Str_Pc_Colors", 0xE790, "accent dark light mode transparency"),
            ("installed", "Str_Pc_Installed", 0xE71D, "uninstall remove programs add"),
            ("apps", "Str_Pc_DefaultApps", 0xECAA, "open with file types browser"),
            ("startup", "Str_Pc_StartupApps", 0xE768, "autostart boot sign in"),
            ("time", "Str_Pc_Time", 0xE823, "clock date zone"),
            ("access", "Str_Pc_Access", 0xE776, "accessibility ease of access contrast sticky keys"),
            ("privacy", "Str_Pc_Privacy", 0xE72E, "camera microphone location permissions"),
            ("update", "Str_Pc_Update", 0xE895, "windows update patches restart"),
        ];

        /// <summary>The Windows settings as tools, each opening Settings on its page.</summary>
        internal static IEnumerable<LauncherTool> Pages(Func<string, string> name, Func<string, string>? english = null)
            => SettingsPages.Select(page => new LauncherTool(PagePrefix + page.Id, name(page.NameKey), (english ?? name)(page.NameKey), page.Keywords, page.Glyph,
                Shell.MainWindow.PcSettingsFlag + ":" + page.Id));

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
            const int oneRow = 6;   // as many as the narrowest menu holds; more make a long strip of a single row
            static int Rows(int many, int wide) => (many + wide - 1) / wide;
            int equal = Math.Max(1, across / tiles.Count);
            int[] shares = [.. tiles.Select(_ => equal)];
            if (tiles.All(many => many >= equal) && tiles.Max(many => Rows(many, equal)) - tiles.Min(many => Rows(many, equal)) <= 1) return shares;
            for (int rows = 1; rows <= tiles.Max(); rows++)
            {
                int[] needed = [.. tiles.Zip(least, (many, fewest) => Math.Max(fewest, Rows(many, rows)))];
                if (needed.Sum() <= (rows == 1 ? Math.Min(across, oneRow) : across)) return needed;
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
