using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// The color of the folder icons. Black is the art as it was drawn, and every other color has its own copy of each
    /// folder-shaped icon beside it, named color_icon.png and made by scripts/make-folder-colors.py. The 98SE theme
    /// keeps its own folders.
    /// </summary>
    internal static class FolderColors
    {
        internal const string Setting = "FolderColor", Black = "Black";

        /// <summary>The colors to pick from, with the top and bottom of each one's gradient.</summary>
        internal static readonly (string Name, string Top, string Bottom)[] All =
        [
            (Black, "#000000", "#000000"), ("Red", "#F36661", "#CD403B"), ("Orange", "#FEAC42", "#D8861C"),
            ("Yellow", "#FFEF16", "#EAD900"), ("Green", "#34BB62", "#0E953C"), ("Teal", "#35CEBE", "#0FA898"),
            ("Blue", "#5B96EF", "#3570C9"), ("Purple", "#CF98F9", "#A972D3"), ("Magenta", "#FF68DF", "#EF42B9"),
        ];

        internal static readonly HashSet<string> Icons = new(StringComparer.OrdinalIgnoreCase)
        {
            "folder_icon", "home_folder_icon", "desktop_folder_icon", "documents_folder_icon", "downloads_folder_icon",
            "pictures_folder_icon", "music_folder_icon", "videos_folder_icon", "favorites_folder_icon",
            "program_files_icon", "windows_folder_icon", "recents_icon", "search_results_icon",
        };

        private static volatile string? _current;

        /// <summary>The color in use. Kept, because every folder row asks.</summary>
        internal static string Current => _current ??= Read(App.GetSetting(Setting));

        /// <summary>Reads the saved color again, and says whether it changed.</summary>
        internal static bool Refresh()
        {
            string before = Current, now = Read(App.GetSetting(Setting));
            _current = now;
            return now != before;
        }

        internal static string Read(string? saved)
            => All.Select(color => color.Name).FirstOrDefault(name => string.Equals(name, saved, StringComparison.OrdinalIgnoreCase)) ?? Black;

        /// <summary>The file an icon is drawn from in a color.</summary>
        internal static string FileOf(string icon, string color)
            => color == Black || !Icons.Contains(icon) ? icon : color.ToLowerInvariant() + "_" + icon;
    }
}
