using System;
using System.Collections.Generic;
using System.Linq;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The taskbar's own accent color. Without one it follows the windows. The taskbar's process reads
    /// its settings through here, so only its own ThemeManager ever sees the answer.</summary>
    internal static class BarAccent
    {
        internal const string Setting = "TaskbarAccent", ThemeSetting = "TaskbarTheme";

        // ThemeManager keeps the accent it already has when a theme has none saved. That would leave the bar's
        // own accent on after it is cleared, so a theme with none saved answers with its first one.
        private static readonly Dictionary<string, string> First = new[] { Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure }
            .ToDictionary(KeyOf, theme => ThemeManager.AccentChoiceFor(theme).ToString());

        /// <summary>Where a theme's accent is saved.</summary>
        internal static string KeyOf(Theme theme) => ThemeAccentRules.SettingKey(theme == Theme.SE98 ? "98SE" : theme.ToString());

        internal static IEnumerable<string> Keys => First.Keys;

        /// <summary>The accent saved for the bar, or null while it follows the windows.</summary>
        internal static Accent? Own(Func<string, string?> saved)
            => Enum.TryParse<Accent>(saved(Setting), out var accent) && Enum.IsDefined(typeof(Accent), accent) ? accent : null;

        /// <summary>A saved setting as the taskbar should see it.</summary>
        internal static string? Read(string name, Func<string, string?> saved)
        {
            if (name == "Theme" && saved(ThemeSetting) is { Length: > 0 } theme) return theme;
            if (!First.TryGetValue(name, out string? first)) return saved(name);
            if (Own(saved) is { } own) return own.ToString();
            return saved(name) ?? (name == KeyOf(Theme.SE98) ? saved("SE98Accent") : null) ?? first;   // the older spelling ThemeManager also reads
        }
    }
}
