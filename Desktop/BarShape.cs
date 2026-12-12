using System;
using System.Globalization;

namespace KillerShell.Desktop
{
    /// <summary>A screen's edges, by the numbers Windows gives them (ABE_LEFT to ABE_BOTTOM).</summary>
    internal enum BarEdge { Left, Top, Right, Bottom }

    /// <summary>Which edge of the screen the taskbar is on, how far it reaches in from it, and whether it hides
    /// until the pointer gets there.</summary>
    internal sealed record BarShape(BarEdge Edge, int Size, bool Hides = false)
    {
        internal const string EdgeSetting = "TaskbarEdge", SizeSetting = "TaskbarSize", HidesSetting = "TaskbarAutoHide";
        internal const int Smallest = 32, Largest = 72, Step = 4, FirstSize = 40;

        internal static BarShape Read(Func<string, string?> saved) => new(
            Enum.TryParse<BarEdge>(saved(EdgeSetting), out var edge) && Enum.IsDefined(typeof(BarEdge), edge) ? edge : BarEdge.Bottom,
            int.TryParse(saved(SizeSetting), NumberStyles.None, CultureInfo.InvariantCulture, out int size)
                ? Math.Max(Smallest, Math.Min(Largest, size)) : FirstSize,
            saved(HidesSetting) == "1");

        /// <summary>On the left or right edge, where there is only room for the windows' icons.</summary>
        internal bool Upright => Edge is BarEdge.Left or BarEdge.Right;

        internal int IconSize => Size >= 60 ? 32 : Size >= (Upright ? 40 : 48) ? 24 : 16;

        internal double TextSize => Size >= 60 ? 14 : Size >= 48 ? 13 : 12;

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
