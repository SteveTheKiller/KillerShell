using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Tools
{
    /// <summary>One subject in Settings. It has a page of its own, or shares an entry's page with others.</summary>
    /// <param name="Id">Names it on the command line, as in --pcsettings:power, and must never change.</param>
    /// <param name="Words">English words it is also found by.</param>
    /// <param name="Own">KillerShell's own, from AppSettingsDialog.xaml. The rest are Windows', each a <see cref="PcPage"/>.</param>
    internal sealed record SettingsPart(string Id, string NameKey, Controls.IconCode Glyph, string Words, bool Own = false);

    /// <summary>A line in Settings' sidebar, and its parts from the top of its page to the bottom.</summary>
    internal sealed record SettingsEntry(string NameKey, Controls.IconCode Glyph, params string[] Parts);

    /// <param name="NameKey">The heading over its entries, or null for the first ones, which have none.</param>
    internal sealed record SettingsGroup(string? NameKey, params SettingsEntry[] Entries);

    /// <summary>How Settings is sorted. This is the only place that knows, so an entry can move or take in another by changing
    /// a line here. Nothing here asks Windows for anything.</summary>
    internal static class SettingsMap
    {
        internal static readonly IReadOnlyList<SettingsPart> Parts =
        [
            new("general", "Str_Settings_General", 0xE713, "start with windows update terminal folders recycle bin shortcuts clear data killer windows icon folder color", Own: true),
            new("wifi", "Str_Pc_Wifi", 0xE701, "wireless network internet"),
            new("network", "Str_Pc_Addresses", 0xE968, "ip address dns ethernet adapter internet"),
            new("bluetooth", "Str_Pc_Bluetooth", 0xE702, "wireless pair headphones devices"),
            new("background", "Str_Pc_Background", 0xEB9F, "wallpaper picture desktop personalization"),
            new("colors", "Str_Pc_Colors", 0xE790, "accent dark light mode transparency personalization"),
            new("animations", "Str_Settings_Animations", 0xE768, "motion fade slide speed effects", Own: true),
            new("taskbar", "Str_Settings_Taskbar", 0xE90E, "bar monitor start menu windows key alt tab desktop", Own: true),
            new("taskbarlook", "Str_Settings_TaskbarLook", 0xE771, "bar edge size dock color theme names group hide tray preview thumbnail frame title", Own: true),
            new("clipboard", "Str_Clip_Title", 0xF0E3, "copy paste copies pins win+alt+v win+v taskbar"),
            new("notifications", "Str_Tray_Notifications", 0xEA8F, "alerts do not disturb focus"),
            new("time", "Str_Pc_Time", 0xE823, "clock date zone"),
            new("clock", "Str_Taskbar_PartClock", 0xE823, "taskbar time date led analog flip font seconds", Own: true),
            new("display", "Str_Pc_DisplayPage", 0xE7F4, "monitor screen resolution scale refresh rate brightness hdr"),
            new("night", "Str_Pc_NightLight", 0xE708, "blue light warm"),
            new("sound", "Str_Pc_Sound", 0xE767, "audio volume speaker headphones microphone"),
            new("mouse", "Str_Pc_MouseTouchpad", 0xE962, "pointer speed scroll cursor"),
            new("keyboard", "Str_Pc_Keyboard", 0xE765, "repeat typing"),
            new("printers", "Str_Pc_Printers", 0xE749, "print queue scanner"),
            new("power", "Str_Pc_Power", 0xE945, "battery sleep lid energy"),
            new("storage", "Str_Pc_Storage", 0xEDA2, "disk space drive cleanup"),
            new("installed", "Str_Pc_Installed", 0xE71D, "uninstall remove programs add"),
            new("apps", "Str_Pc_DefaultApps", 0xECAA, "open with file types browser"),
            new("associations", "Str_Settings_Associations", (0xE8A5, "document"), "open with file types extensions register", Own: true),
            new("startup", "Str_Pc_StartupApps", 0xF103, "autostart boot sign in"),
            new("access", "Str_Pc_Access", 0xE776, "accessibility ease of access contrast sticky keys"),
            new("privacy", "Str_Pc_Privacy", 0xE72E, "camera microphone location permissions"),
            new("update", "Str_Pc_Update", 0xE895, "windows update patches restart"),
            new("about", "Str_Pc_About", 0xE946, "computer name rename specs processor memory version"),
        ];

        internal static readonly IReadOnlyList<SettingsGroup> Groups =
        [
            new(null, new SettingsEntry("Str_Settings_General", 0xE713, "general")),
            new("Str_Set_Connections",
                new("Str_Perf_Network", 0xE968, "network", "wifi"),   // Wi-Fi goes on top while the PC is on it
                new("Str_Pc_Bluetooth", 0xE702, "bluetooth")),
            new("Str_QA_Desktop",
                new("Str_Set_Appearance", 0xE771, "background", "colors", "animations"),
                new("Str_Settings_Taskbar", 0xE90E, "taskbar", "taskbarlook", "clipboard"),
                new("Str_Tray_Notifications", 0xEA8F, "notifications"),
                new("Str_Pc_Time", 0xE823, "time", "clock")),
            new("Str_Set_Hardware",
                new("Str_Pc_DisplayPage", 0xE7F4, "display", "night"),
                new("Str_Pc_Sound", 0xE767, "sound"),
                new("Str_Pc_MouseTouchpad", 0xE962, "mouse"),
                new("Str_Pc_Keyboard", 0xE765, "keyboard"),
                new("Str_Pc_Printers", 0xE749, "printers"),
                new("Str_Pc_Power", 0xE945, "power"),
                new("Str_Pc_Storage", 0xEDA2, "storage")),
            new("Str_Taskbar_PartApps",
                new("Str_Pc_Installed", 0xE71D, "installed"),
                new("Str_Pc_DefaultApps", 0xECAA, "apps", "associations"),
                new("Str_Pc_StartupApps", 0xF103, "startup")),
            new("Str_Nav_ThisPc",
                new("Str_Pc_Access", 0xE776, "access"),
                new("Str_Pc_Privacy", 0xE72E, "privacy"),
                new("Str_Pc_Update", 0xE895, "update"),
                new("Str_Pc_About", 0xE946, "about")),
        ];

        /// <summary>The headings that start folded, so that a page opens with what someone most likely came for and fits in the
        /// window. The first part of a page is open even so. A page that fits as it is has none here.</summary>
        internal static readonly HashSet<string> StartFolded =
        [
            "Str_Pc_Wifi", "Str_Pc_Addresses",
            "Str_Pc_Slideshow", "Str_Settings_Animations",
            "Str_Settings_TaskbarLook", "Str_Clip_Title",
            "Str_Pc_PowerButton", "Str_Pc_SleepButton", "Str_Pc_Lid",
            "Str_Settings_Associations",
            "Str_Pc_UpdateHistory",   // up to 20 of them
        ];

        internal static IEnumerable<SettingsEntry> Entries => Groups.SelectMany(group => group.Entries);

        /// <summary>The part a name stands for, or null. The mouse and the keyboard were one page called input, which shortcuts may still ask for.</summary>
        internal static SettingsPart? Part(string name)
        {
            if (string.Equals(name, "input", StringComparison.OrdinalIgnoreCase)) name = "mouse";
            return Parts.FirstOrDefault(part => string.Equals(part.Id, name, StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>The entry whose page has a part on it.</summary>
        internal static SettingsEntry EntryOf(string part) => Entries.First(entry => entry.Parts.Contains(part));
    }
}
