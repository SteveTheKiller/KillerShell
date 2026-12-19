using System;
using System.Globalization;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>A screen's edges, by the numbers Windows gives them (ABE_LEFT to ABE_BOTTOM).</summary>
    internal enum BarEdge { Left, Top, Right, Bottom }

    /// <summary>What is on the bar. The names are what the order is saved as.</summary>
    internal enum BarPart { Start, Apps, Tray, Clock }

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

        /// <summary>The bar's parts from its start to its end, each one once. Text, so that two shapes read from the same
        /// settings are equal and the bar isn't laid out again for nothing.</summary>
        internal string Order { get; init; } = UsualOrder;

        /// <summary>A bar that floats centered on its edge, only as long as what is on it.</summary>
        internal bool Dock { get; init; }

        internal const string UsualOrder = "Start,Apps,Tray,Clock";
        internal const string OrderSetting = "TaskbarParts", DockSetting = "TaskbarDock";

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
            Order = Repaired(saved(OrderSetting)),
            Dock = saved(DockSetting) == "1",
            ClockDate = saved(DateSetting) ?? "",
            ClockTime = saved(TimeSetting) ?? "",
            ClockStyle = saved(ClockStyleSetting) is { } style && ClockFace.Styles.Contains(style) ? style : "",
            ClockFont = saved(ClockFontSetting) ?? "",
            ClockColor = saved(ClockColorSetting) ?? "",
            ClockSeconds = saved(ClockSecondsSetting) == "1",
            ClockSize = saved(ClockSizeSetting) is { } clockSize && ClockFace.Sizes.Any(s => s.Value == clockSize) ? clockSize : "",
        };

        /// <summary>What was saved without the parts it names twice or that don't exist, and with the missing ones after them.</summary>
        private static string Repaired(string? saved)
        {
            string[] known = UsualOrder.Split(',');
            return string.Join(",", (saved ?? "").Split(',').Where(known.Contains).Concat(known).Distinct());
        }

        internal BarPart[] Parts => [.. Order.Split(',').Select(name => (BarPart)Enum.Parse(typeof(BarPart), name))];

        /// <summary>Past the apps' buttons, so what a part opens ends where the part does.</summary>
        internal bool AtEnd(BarPart part) => Array.IndexOf(Parts, part) > Array.IndexOf(Parts, BarPart.Apps);

        /// <summary>Where a dock this long goes in the strip the bar claimed: in the middle, with a gap all around it.</summary>
        internal DesktopNative.Rect Segment(DesktopNative.Rect strip, int length, int gap)
        {
            strip.Left += gap;
            strip.Top += gap;
            strip.Right -= gap;
            strip.Bottom -= gap;
            if (Upright)
            {
                length = Math.Min(length, strip.Height);
                strip.Top += (strip.Height - length) / 2;
                strip.Bottom = strip.Top + length;
            }
            else
            {
                length = Math.Min(length, strip.Width);
                strip.Left += (strip.Width - length) / 2;
                strip.Right = strip.Left + length;
            }
            return strip;
        }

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
