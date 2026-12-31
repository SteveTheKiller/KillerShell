using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>One fixed row of the title bar's tool search.</summary>
    /// <remarks>
    /// <c>ShortcutLabel</c> names the row of the shortcut table (KsAll, ShortcutsOverlay.cs) whose keys
    /// this row shows, so a moved shortcut cannot leave an old one printed here. Empty means no key.
    /// </remarks>
    internal sealed class ToolSearchItem(string id, string group, string labelKey, string shortcutLabel, string keywords)
    {
        internal string Id { get; } = id;
        internal string Group { get; } = group;
        internal string LabelKey { get; } = labelKey;
        internal string ShortcutLabel { get; } = shortcutLabel;
        internal string Keywords { get; } = keywords;
    }

    /// <summary>One row as it is searched: its name in the current language and in English.</summary>
    internal sealed class ToolSearchEntry(string id, string group, string name, string english, string keywords,
        string keys = "", Action? run = null)
    {
        internal string Id { get; } = id;
        internal string Group { get; } = group;
        internal string Name { get; } = name;
        internal string English { get; } = english;
        internal string Keywords { get; } = keywords;
        internal string Keys { get; } = keys;
        internal Action? Run { get; } = run;
    }

    /// <summary>
    /// What the title bar's tool search lists and how it ranks, free of WPF. What each row runs is
    /// bound in Shell/ToolSearch.cs. The installed terminal profiles are added there too, because
    /// they differ per computer.
    /// </summary>
    internal static class ToolSearchCatalog
    {
        internal const string Tools = "Tools", Terminal = "Terminal", Editor = "Editor";
        internal const string FileSearch = "filesearch";

        private const int PerGroup = 8, MostResults = 15;

        // Keywords are the other names people type, in English whatever the interface language,
        // because the English names are searched in every language too. The text that comes first
        // scores highest, so an administrator row names its tool after "admin" and the plain tool wins.
        internal static readonly ToolSearchItem[] Items =
        [
            new("processes", Tools, "Str_Rail_ProcessesOpen", "Str_Ks_TaskManager", "task manager taskmgr services.msc kill end task startup running apps"),
            new("performance", Tools, "Str_TabTitle_Performance", "Str_Ks_Performance", "performance monitor perfmon resource monitor resmon cpu memory ram gpu network hardware"),
            new("storage", Tools, "Str_Rail_StorageOpen", "Str_Ks_Storage", "disk space usage free space treemap folder sizes large files drive"),
            new("connections", Tools, "Str_TabTitle_Connections", "", "remote desktop rdp mstsc ssh putty server connect"),
            new("registry", Tools, "Str_TabTitle_RegistryEditor", "Str_Ks_RegistryEditor", "regedit registry keys hkey hklm hkcu"),
            new("eventviewer", Tools, "Str_TabTitle_EventViewer", "Str_Ks_EventViewer", "eventvwr event logs errors warnings windows log"),
            new("processesadmin", Tools, "Str_Rail_ProcessesAdmin", "Str_Ks_TaskManagerAdmin", "admin elevated task manager taskmgr"),
            new("storageadmin", Tools, "Str_Rail_StorageAdmin", "Str_Ks_StorageAdmin", "admin administrator disk space usage"),

            new("psadmin", Terminal, "Str_Term_PowerShellAdmin", "Str_Ks_ShellAdmin", "terminal admin elevated pwsh"),
            new("cmdadmin", Terminal, "Str_Term_CmdAdmin", "Str_Ks_ShellCmdAdmin", "terminal admin elevated cmd"),
            new("psprofile", Terminal, "Str_Prof_Edit", "", "terminal startup script"),
            new("profiles", Terminal, "Str_Term_ManageProfiles", "", "terminal settings default shell"),

            new("newdoc", Editor, "Str_Rail_NewDoc", "", "text editor notepad txt write note blank file"),
            new("newdocadmin", Editor, "Str_Rail_NewDocAdmin", "Str_Ks_NewDocAdmin", "admin elevated administrator text editor notepad hosts"),
            new("newfile", Editor, "Str_Rail_NewFileHere", "", "create text file"),

            new(FileSearch, "Search", "Str_ToolSearch_Files", "Str_Ks_SearchPanel", "killersearch find files search panel"),
            new("network", "Nav", "Str_Perf_Network", "", "computers shares shared folders nas smb lan neighborhood"),
            new("mapdrive", "Nav", "Str_Menu_MapDrive", "", "map network drive letter share nas smb net use connect"),
            new("bookmarks", "Nav", "Str_Ks_Bookmarks", "Str_Ks_Bookmarks", "favorites saved folders"),
            new("newtab", "Tabs", "Str_Ks_NewTab", "Str_Ks_NewTab", "file browser explorer"),
            new("reopentab", "Tabs", "Str_Ks_ReopenTab", "Str_Ks_ReopenTab", "restore undo close bring back"),
            new("newwindow", "Tabs", "Str_Ks_NewWindow", "Str_Ks_NewWindow", ""),
            new("splitpane", "View", "Str_Ks_SplitPane", "Str_Ks_SplitPane", "tile side by side"),
            new("sidebyside", "View", "Str_Layout_LeftRight", "", "panes side by side layout vertical"),
            new("stacked", "View", "Str_Layout_TopBottom", "", "panes one above the other stacked layout horizontal"),
            new("sidebar", "View", "Str_Ks_Sidebar", "Str_Ks_Sidebar", "folder tree sidebar"),
            new("menubar", "View", "Str_Ks_MenuBar", "Str_Ks_MenuBar", "toolbar"),
            new("compact", "View", "Str_Ks_Compact", "Str_Ks_Compact", "full screen fullscreen hide title bar footer"),
            new("hidden", "View", "Str_Ks_ShowHidden", "Str_Ks_ShowHidden", "dotfiles"),
            new("theme", "View", "Str_Ks_Theme", "Str_Ks_Theme", "dark mode light mode appearance colors"),
            new("language", "View", "Str_Ks_Language", "Str_Ks_Language", "translation"),
            new("exporthtml", "File", "Str_Ks_ExportHtml", "Str_Ks_ExportHtml", "save report"),
            new("exportcsv", "File", "Str_Ks_ExportCsv", "Str_Ks_ExportCsv", "save spreadsheet excel"),
            new("invert", "File", "Str_Menu_InvertSelection", "", "select the other files opposite reverse selection"),
            new("settings", "File", "Str_Sys_Settings", "Str_Sys_Settings", "app options preferences config"),
            // The same window, by the words for Windows' settings. After "settings", so that name finds the first. An empty box
            // still lists it with the tools.
            new("pcsettings", Tools, "Str_TabTitle_PcSettings", "", "windows settings control panel power plan sleep screen timeout powercfg windows update printers uninstall programs notifications privacy camera microphone accent rename computer"),
            new("shortcuts", "Help", "Str_Help_Shortcuts", "Str_Ks_Help", "keyboard keys hotkeys help"),
            new("about", "Help", "Str_About_Title", "Str_Ks_About", "version update"),
        ];

        /// <summary>
        /// The rows to show for what was typed. An empty box lists the tools, terminals and editor;
        /// anything typed searches every row, best match first, a few rows from each group.
        /// </summary>
        internal static List<ToolSearchEntry> Find(string query, IReadOnlyList<ToolSearchEntry> entries)
        {
            if (string.IsNullOrWhiteSpace(query))
                return entries.Where(entry => entry.Group is Tools or Terminal or Editor)
                    .GroupBy(entry => entry.Group).SelectMany(group => group).ToList();

            // OrderByDescending is stable, so rows that tie stay in the catalog's order.
            var ranked = entries
                .Select(entry => (Entry: entry, Score: CommandSearch.Score(query,
                    (entry.Name, 100), (entry.English, 85), (entry.Keywords, 70))))
                .Where(match => match.Score > 0)
                .OrderByDescending(match => match.Score)
                .ToList();
            // Once something matches well, the long tail of loose matches is noise.
            int floor = ranked.Count > 0 ? ranked[0].Score / 3 : 0;
            return ranked.Where(match => match.Score >= floor)
                .GroupBy(match => match.Entry.Group)
                .SelectMany(group => group.Take(PerGroup))
                .Take(MostResults)
                .Select(match => match.Entry)
                .ToList();
        }

        /// <summary>
        /// The found rows with the file search always among them, because the title bar has no other
        /// button for it. It leads the list of an empty box and follows whatever matched the text.
        /// </summary>
        internal static List<ToolSearchEntry> WithFileSearch(string query, List<ToolSearchEntry> found, IReadOnlyList<ToolSearchEntry> entries)
        {
            var files = entries.Where(entry => entry.Id == FileSearch && !found.Contains(entry));
            return string.IsNullOrWhiteSpace(query) ? [.. files, .. found] : [.. found, .. files];
        }
    }
}
