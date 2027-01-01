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

        private static readonly Dictionary<string, Theme> Families = new[] { Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure, Theme.Bruised, Theme.Mourning, Theme.Sepulchre }
            .ToDictionary(KeyOf);

        // ThemeManager keeps the accent it already has when a theme has none saved. That would leave the bar's
        // own accent on after it is cleared, so a theme with none saved answers with its first one.
        private static readonly Dictionary<string, string> First = Families.ToDictionary(pair => pair.Key, pair => ThemeManager.AccentChoiceFor(pair.Value).ToString());

        /// <summary>Where a theme's accent is saved.</summary>
        internal static string KeyOf(Theme theme) => ThemeAccentRules.SettingKey(theme == Theme.SE98 ? "98SE" : theme.ToString());

        internal static IEnumerable<string> Keys => First.Keys;

        /// <summary>Whether the bar's accent in this theme is kept apart from the one it has in the others. Bruised, Mourning and Sepulchre
        /// looked the same whatever accent was saved, so one left from another theme must not recolor them.</summary>
        internal static bool KeptApart(Theme theme) => theme is Theme.Bruised or Theme.Mourning or Theme.Sepulchre;

        /// <summary>Where the bar's own accent is saved while it is in this theme.</summary>
        internal static string SettingFor(Theme? theme) => theme is { } known && KeptApart(known) ? "Taskbar" + KeyOf(known) : Setting;

        /// <summary>The setting the bar's theme is in: its own, or the windows'.</summary>
        internal static string ThemePlace(Func<string, string?> saved) => saved(ThemeSetting) is { Length: > 0 } ? ThemeSetting : "Theme";

        private static Theme? ThemeOf(Func<string, string?> saved) => ThemeManager.Named(saved(ThemePlace(saved)))?.Theme;

        /// <summary>The accent saved for the bar, or null while it follows the windows.</summary>
        internal static Accent? Own(Func<string, string?> saved) => OwnIn(ThemeOf(saved), saved);

        // The name of an older version's theme stands for a color of Bruised, which goes before the saved one (ThemeAccentRules.OldColor).
        private static Accent? OwnIn(Theme? theme, Func<string, string?> saved)
        {
            string place = ThemePlace(saved);
            if (theme == Theme.Bruised && ThemeManager.Named(saved(place))?.Color is { } old) return place == ThemeSetting ? old : null;
            return Enum.TryParse<Accent>(saved(SettingFor(theme)), out var accent) && Enum.IsDefined(typeof(Accent), accent) ? accent : null;
        }

        /// <summary>Saves an accent for the bar, or with null has it follow the windows again.</summary>
        internal static void Pick(Accent? accent, Func<string, string?> saved, Action<string, string> save)
        {
            Settle(saved, save);
            save(SettingFor(ThemeOf(saved)), accent?.ToString() ?? "");
        }

        /// <summary>Before a pick: the name of an older version's theme becomes Bruised in the color it stands for, which
        /// would go before the new one. Nothing looks different for it.</summary>
        internal static void Settle(Func<string, string?> saved, Action<string, string> save)
        {
            string place = ThemePlace(saved);
            if (ThemeManager.Named(saved(place))?.Color is not { } old) return;
            save(place == ThemeSetting ? SettingFor(Theme.Bruised) : KeyOf(Theme.Bruised), old.ToString());
            save(place, Theme.Bruised.ToString());
        }

        /// <summary>A saved setting as the taskbar should see it.</summary>
        internal static string? Read(string name, Func<string, string?> saved)
        {
            if (name == "Theme") return saved(ThemePlace(saved));
            if (!First.TryGetValue(name, out string? first)) return saved(name);
            if (OwnIn(Families[name], saved) is { } own) return own.ToString();
            return (name == KeyOf(Theme.Bruised) ? ThemeAccentRules.OldColor(saved("Theme")) : null)
                ?? saved(name) ?? (name == KeyOf(Theme.SE98) ? saved("SE98Accent") : null) ?? first;   // the older spelling ThemeManager also reads
        }
    }
}
