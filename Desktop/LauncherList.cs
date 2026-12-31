using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>One app as Windows lists it. Id opens it, and Target is the file, address or place behind it.
    /// A Store app has none.</summary>
    internal sealed record InstalledApp(string Id, string Name, string Target)
    {
        /// <summary>For a saved PC or server, which the menu treats like an app (BarConnections.cs).</summary>
        internal RemoteConnection? Connection { get; init; }

        private string Extension
        {
            get
            {
                // Some targets are addresses, or names Windows has for its own places.
                int dot = Target.LastIndexOf('.');
                return dot > 1 && Target[1] == ':' && Target.IndexOf('\\') == 2 ? Target.Substring(dot).ToLowerInvariant() : "";
            }
        }

        /// <summary>A file Windows can start as administrator.</summary>
        internal bool IsProgramFile => Extension is ".exe" or ".msc" or ".com" or ".bat" or ".cmd";

        /// <summary>Anything but a manual or a web page that came with a program.</summary>
        internal bool IsProgram => !Target.StartsWith("http", StringComparison.OrdinalIgnoreCase) && (Extension.Length == 0 || IsProgramFile);

        /// <summary>The app as the bar knows its windows. One without an id of its own goes by its file.</summary>
        internal TaskApp OnBar => Connection != null ? InMenu : new(Id.Contains(@"\") && Target.Length > 0 ? TaskApp.IdFrom("", "", Target) : Id, Name, Target);

        /// <summary>The app as it is pinned to the menu. A connection's pin has the program that opens it, but only for its icon.</summary>
        internal TaskApp InMenu => new(Id, Name, Connection is { } to ? RemoteConnections.Program(to.Kind) : Target);
    }

    /// <summary>One of KillerShell's own tools, and what opens a window with it.</summary>
    internal sealed record LauncherTool(string Id, string Name, string English, string Keywords, Controls.IconCode Glyph, string Arguments);

    /// <summary>A row of the list: an app, a tool, a file, or a heading with none of them.</summary>
    internal sealed record LauncherRow(string Name, InstalledApp? App = null, LauncherTool? Tool = null)
    {
        internal string File { get; init; } = "";

        /// <summary>Said quietly at the end of the row, as a file's folder is.</summary>
        internal string Detail { get; init; } = "";

        internal bool Heading => App == null && Tool == null && File.Length == 0;
    }

    /// <summary>What the KillerShell menu lists and how it ranks. Free of Windows calls and of WPF.</summary>
    internal static class LauncherList
    {
        internal const string PinsSetting = "LauncherPins", RecentSetting = "LauncherRecent";

        private const int MostRecent = 5, MostFound = 12;
        private static readonly string[] FamilyNames = ["Killendar", "KillerBench", "KillerMCP", "KillerNotes", "KillerPDF", "KillerScan", "KillerShot"];

        /// <summary>The other Killer apps among these. One that is installed twice, as from the Store too, counts once.</summary>
        internal static IReadOnlyList<InstalledApp> Family(IReadOnlyList<InstalledApp> apps)
            => [.. FamilyNames.Select(name => apps.FirstOrDefault(app => app.Name == name)).OfType<InstalledApp>()];

        /// <summary>What was used last, then every app under its first letter.</summary>
        internal static IReadOnlyList<LauncherRow> All(IReadOnlyList<InstalledApp> apps, IReadOnlyList<string> recent, string recentHeading = "")
        {
            var rows = new List<LauncherRow>();
            var used = recent.Select(id => apps.FirstOrDefault(app => app.Id == id)).OfType<InstalledApp>().ToList();
            if (used.Count > 0)
            {
                rows.Add(new LauncherRow(recentHeading));
                rows.AddRange(used.Select(Row));
            }
            string letter = "";
            foreach (var app in apps.OrderBy(app => LetterOf(app.Name) == "#" ? 0 : 1).ThenBy(app => app.Name, StringComparer.CurrentCultureIgnoreCase))
            {
                if (LetterOf(app.Name) != letter) rows.Add(new LauncherRow(letter = LetterOf(app.Name)));
                rows.Add(Row(app));
            }
            return rows;
        }

        /// <summary>The apps and tools that match, best first. Nothing for an empty box.</summary>
        internal static IReadOnlyList<LauncherRow> Find(string query, IReadOnlyList<InstalledApp> apps, IReadOnlyList<LauncherTool> tools, IReadOnlyList<string> recent)
        {
            if (string.IsNullOrWhiteSpace(query)) return [];
            // Equal matches go by use, and a tool of ours stands before an app nobody has opened lately.
            var found = tools.Select(tool => (Row: new LauncherRow(tool.Name, Tool: tool), Used: 0,
                    Score: CommandSearch.Score(query, (tool.Name, 100), (tool.English, 85), (tool.Keywords, 70))))
                .Concat(apps.Select(app =>
                {
                    int used = recent.ToList().IndexOf(app.Id), full = app.IsProgram ? 100 : 60;
                    return (Row: Row(app), Used: used < 0 ? -1 : recent.Count - used,
                        // All of a connection together too, because each field has to have every word, as in "web fairview".
                        Score: app.Connection is { } to ? CommandSearch.Score(query, (app.Name, full), (to.Place, 85), (to.Group, 70), (app.Name + " " + to.Group + " " + to.Place, 60))
                            : CommandSearch.Score(query, (app.Name, full), (app.IsProgramFile ? Path.GetFileNameWithoutExtension(app.Target) : "", 70)));
                }))
                .Where(match => match.Score > 0)
                .OrderByDescending(match => match.Used > 0 ? match.Score * 5 / 4 : match.Score).ThenByDescending(match => match.Used)   // what someone uses is likelier what they mean
                .ThenBy(match => match.Row.Name, StringComparer.CurrentCultureIgnoreCase)
                .ToList();
            // Once something matches well, the long tail of loose matches is noise.
            int best = found.Select(match => match.Score).DefaultIfEmpty(0).Max();
            return [.. found.Where(match => match.Score >= best / 3).Take(MostFound).Select(match => match.Row)];
        }

        internal static IReadOnlyList<string> Recent(string? saved) => (saved ?? "").Split(['\n'], StringSplitOptions.RemoveEmptyEntries);

        /// <summary>What to save after an app is opened.</summary>
        internal static string Remember(string? saved, string id) => string.Join("\n", Recent(saved).Where(other => other != id).Prepend(id).Take(MostRecent));

        private static LauncherRow Row(InstalledApp app) => new(app.Name, app);

        /// <summary>The letter without its accent, so É sits with E. Everything that isn't one shares a heading.</summary>
        private static string LetterOf(string name)
        {
            string plain = CommandSearch.Normalize(name);
            return plain.Length > 0 && char.IsLetter(plain[0]) ? plain.Substring(0, 1).ToUpper(CultureInfo.CurrentUICulture) : "#";
        }
    }
}
