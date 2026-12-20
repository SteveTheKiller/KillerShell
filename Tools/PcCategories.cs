using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Tools
{
    /// <summary>A group of PC Settings' pages, with a tab down the window's side.</summary>
    internal sealed record PcCategory(string NameKey, int Glyph, params string[] Pages);

    /// <summary>Which page is in which group, in the order the tabs stand. The pages are in PcSettingsControl.cs.</summary>
    internal static class PcCategories
    {
        internal static readonly IReadOnlyList<PcCategory> All =
        [
            new("Str_Pc_System", 0xE770, "display", "night", "sound", "power", "notifications", "storage", "about"),
            new("Str_Pc_Devices", 0xE772, "bluetooth", "mouse", "keyboard", "printers"),
            new("Str_Perf_Network", 0xE968, "wifi", "network"),
            new("Str_Pc_Personalize", 0xE771, "background", "colors"),
            new("Str_Taskbar_PartApps", 0xE71D, "installed", "apps", "startup"),
            new("Str_Pc_TimeAccess", 0xE775, "time", "access"),
            new("Str_Pc_Privacy", 0xE72E, "privacy"),
            new("Str_Pc_Update", 0xE895, "update"),
        ];

        /// <summary>The page a name stands for, or null. The mouse and the keyboard were one page called input, which shortcuts may still ask for.</summary>
        internal static string? Page(string name)
        {
            if (string.Equals(name, "input", StringComparison.OrdinalIgnoreCase)) name = "mouse";
            return All.SelectMany(category => category.Pages).FirstOrDefault(page => string.Equals(page, name, StringComparison.OrdinalIgnoreCase));
        }

        internal static PcCategory Of(string page) => All.First(category => category.Pages.Contains(page));
    }
}
