using System;
using System.Globalization;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>A screen's edges, by the numbers Windows gives them (ABE_LEFT to ABE_BOTTOM).</summary>
    internal enum BarEdge { Left, Top, Right, Bottom }

    /// <summary>Which edge of the screen the taskbar is on, how far it reaches in from it, and whether it hides
    /// until the pointer gets there.</summary>
    internal sealed record BarShape(BarEdge Edge, int Size, bool Hides = false)
    {
        /// <summary>A button says what it opens, or is its icon alone.</summary>
        internal bool Names { get; init; } = true;

        /// <summary>The clock's own formats, empty for the ones Windows has.</summary>
        internal string ClockDate { get; init; } = "";
        internal string ClockTime { get; init; } = "";

        /// <summary>The clock's face (ClockFace.cs), its font and color, and whether it shows the seconds.</summary>
        internal string ClockStyle { get; init; } = "";
        internal string ClockFont { get; init; } = "";
        internal string ClockColor { get; init; } = "";
        internal bool ClockSeconds { get; init; }

        /// <summary>How big the clock is (ClockFace.Sizes), empty for medium.</summary>
        internal string ClockSize { get; init; } = "";

        internal const string NamesSetting = "TaskbarNames", DateSetting = "TaskbarClockDate", TimeSetting = "TaskbarClockTime";
        internal const string ClockStyleSetting = "TaskbarClockStyle", ClockFontSetting = "TaskbarClockFont",
            ClockColorSetting = "TaskbarClockColor", ClockSecondsSetting = "TaskbarClockSeconds", ClockSizeSetting = "TaskbarClockSize";
        internal const string EdgeSetting = "TaskbarEdge", SizeSetting = "TaskbarSize", HidesSetting = "TaskbarAutoHide";
        internal const int Smallest = 24, Largest = 72, Step = 4, FirstSize = 32;

        /// <summary>"1" while each monitor's bar has a shape of its own.</summary>
        internal const string EachSetting = "TaskbarEachMonitor";

        /// <summary>Where one monitor's own choice is saved.</summary>
        internal static string NameOn(string setting, string screen) => setting + " " + screen;

        /// <summary>Where a choice made on one screen's bar is saved: for that bar alone while each has its own.</summary>
        internal static string SavedAs(Func<string, string?> saved, string setting, string screen)
            => saved(EachSetting) == "1" ? NameOn(setting, screen) : setting;

        /// <summary>The shape of the bar on one screen. While each has its own, what hasn't been chosen for this
        /// screen is still the shared choice.</summary>
        internal static BarShape Read(Func<string, string?> saved, string screen)
            => Read(saved(EachSetting) == "1" ? name => saved(NameOn(name, screen)) ?? saved(name) : saved);

        internal static BarShape Read(Func<string, string?> saved) => new(
            Enum.TryParse<BarEdge>(saved(EdgeSetting), out var edge) && Enum.IsDefined(typeof(BarEdge), edge) ? edge : BarEdge.Bottom,
            int.TryParse(saved(SizeSetting), NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                ? Math.Max(Smallest, Math.Min(Largest, size)) : FirstSize,
            saved(HidesSetting) == "1")
        {
            Names = saved(NamesSetting) != "0",
            ClockDate = saved(DateSetting) ?? "",
            ClockTime = saved(TimeSetting) ?? "",
            ClockStyle = saved(ClockStyleSetting) is { } style && ClockFace.Styles.Contains(style) ? style : "",
            ClockFont = saved(ClockFontSetting) ?? "",
            ClockColor = saved(ClockColorSetting) ?? "",
            ClockSeconds = saved(ClockSecondsSetting) == "1",
            ClockSize = saved(ClockSizeSetting) is { } clockSize && ClockFace.Sizes.Any(s => s.Value == clockSize) ? clockSize : "",
        };

        /// <summary>On the left or right edge, where there is only room for the windows' icons.</summary>
        internal bool Upright => Edge is BarEdge.Left or BarEdge.Right;

        /// <summary>The same for every button, whether its program is running or only pinned.</summary>
        internal int IconSize => Size >= 60 ? 32 : Size >= 40 ? 24 : Size >= 28 ? 20 : 16;

        internal double TextSize => Size >= 60 ? 14 : Size >= 48 ? 13 : Size >= 28 ? 12 : 11;

        /// <summary>The strip of <paramref name="room"/> along this edge.</summary>
        internal DesktopNative.Rect Strip(DesktopNative.Rect room, int thickness)
        {
            switch (Edge)
            {
                case BarEdge.Left: room.Right = room.Left + thickness; break;
                case BarEdge.Top: room.Bottom = room.Top + thickness; break;
                case BarEdge.Right: room.Left = room.Right - thickness; break;
                default: room.Top = room.Bottom - thickness; break;
            }
            return room;
        }
    }
}
