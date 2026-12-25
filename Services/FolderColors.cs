using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// The color of the folder, bin and file icons. Black is the art as it was drawn, and every other color has its own copy
    /// of each one beside it, named color_icon.png, with its own small drawings (PixelArt.cs). Drives, This PC and the tools
    /// have none. The 98SE theme keeps its own, and Windows' icons have no color either (KillerIcons.cs).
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
            "plain_document_icon", "text_document_icon", "log_document_icon", "markdown_document_icon", "html_document_icon",
            "markup_document_icon", "data_document_icon", "settings_document_icon", "table_document_icon", "script_document_icon",
            "program_document_icon", "pdf_document_icon", "book_document_icon", "scan_document_icon", "form_data_document_icon",
            "office_document_icon", "rich_text_document_icon", "picture_document_icon", "sound_document_icon", "video_document_icon",
            "archive_document_icon", "mail_document_icon", "certificate_document_icon", "certificate_key_document_icon",
            "color_profile_document_icon", "event_log_document_icon", "note_document_icon", "database_document_icon",
            "calendar_document_icon", "kbench_document_icon", "kshot_document_icon", "ksloc_document_icon",
            "folder_icon", "open_folder_icon", "home_folder_icon", "desktop_folder_icon", "documents_folder_icon",
            "downloads_folder_icon", "pictures_folder_icon", "music_folder_icon", "videos_folder_icon", "favorites_folder_icon",
            "cloud_folder_icon", "templates_folder_icon", "public_folder_icon", "program_files_icon", "windows_folder_icon",
            "recents_icon", "search_results_icon", "bin_empty_icon", "bin_full_icon", "text_editor_icon",
        };

        private static volatile string? _current;

        /// <summary>Where the saved color is read. Tests put their own here.</summary>
        internal static Func<string, string?> Saved { get; set; } = App.GetSetting;

        /// <summary>The color in use. Kept, because every row asks.</summary>
        internal static string Current => _current ??= Read(Saved(Setting));

        /// <summary>Reads the saved color again, and says whether it changed.</summary>
        internal static bool Refresh()
        {
            string before = Current, now = Read(Saved(Setting));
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
