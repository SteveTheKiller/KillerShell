using System;

namespace KillerShell.Desktop
{
    /// <summary>How many rows of window buttons a bar needs. It grows a row rather than let the buttons get too
    /// short to read or press. An upright bar grows a column.</summary>
    internal static class BarRows
    {
        internal const int Most = 3;

        /// <summary>The shortest button worth having: an icon with some of its title, or the icon alone upright.</summary>
        internal static double ShortestButton(BarShape shape) => shape.Upright ? shape.IconSize + 12 : shape.IconSize + 72;

        /// <summary>The most buttons in one row, with the buttons shared out over <paramref name="rows"/>.</summary>
        internal static int Longest(int buttons, int rows) => (buttons + rows - 1) / rows;

        /// <summary>The rows for this many buttons in the room <paramref name="along"/> the bar. It gives a row back
        /// only once there is a button's room to spare, so opening and closing one window can't make the bar, and
        /// every maximized window with it, jump each time.</summary>
        internal static int Needed(int buttons, double along, BarShape shape, int now)
        {
            if (double.IsInfinity(along) || along <= 0) return now;
            for (int rows = 1; rows < Most; rows++)
            {
                int longest = Longest(buttons, rows) + (rows < now ? 1 : 0);
                if (longest * ShortestButton(shape) <= along) return rows;
            }
            return Most;
        }
    }
}
