using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>Which screens have a KillerShell taskbar.</summary>
    internal static class BarScreens
    {
        internal const string Setting = "TaskbarScreens";

        /// <summary>"1" when every bar lists every window, not only the ones on its own screen.</summary>
        internal const string AllWindowsSetting = "TaskbarAllWindows";

        /// <summary>The screens App Settings offers. The tests put their own here.</summary>
        internal static Func<IReadOnlyList<DesktopNative.Screen>> Connected = DesktopNative.Screens;

        /// <summary>The chosen screens that are connected. Until one is chosen, every screen but the
        /// main one, where the Windows taskbar is, or the only screen there is.</summary>
        internal static IReadOnlyList<DesktopNative.Screen> Pick(IReadOnlyList<DesktopNative.Screen> connected, string? saved)
        {
            if (Load(saved) is { } chosen) return [.. connected.Where(s => chosen.Contains(s.Id))];
            return connected.Count > 1 ? [.. connected.Where(s => !s.IsMain)] : connected;
        }

        /// <summary>The bar the Windows key opens the menu on: the main screen's, as Windows does, and without one there the
        /// one on the screen being worked on.</summary>
        internal static string ForMenu(IReadOnlyList<string> bars, string? main, string? here)
            => bars.FirstOrDefault(id => id == main) ?? bars.FirstOrDefault(id => id == here) ?? bars[0];

        /// <summary>What to save after one screen is ticked or cleared. Screens that aren't connected
        /// right now keep their place.</summary>
        internal static string Choose(IReadOnlyList<DesktopNative.Screen> connected, string? saved, string id, bool on)
        {
            var kept = (Load(saved) ?? [.. Pick(connected, null).Select(s => s.Id)]).Where(other => other != id);
            return Save(on ? kept.Append(id) : kept);
        }

        internal static IReadOnlyList<string>? Load(string? saved)
            => saved == null ? null : saved.Split(['|'], StringSplitOptions.RemoveEmptyEntries);

        // Windows' names for screens never hold a bar character.
        internal static string Save(IEnumerable<string> ids) => string.Join("|", ids);
    }
}
