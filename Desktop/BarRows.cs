using System;
using System.Collections.Generic;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Where the buttons go along a bar. Windows' buttons are all one length, and shorten together as more open. A
    /// pinned program that isn't running is its icon alone. The bar grows a row rather than let the buttons get too
    /// short to read or press, and an upright bar grows a column.
    /// </summary>
    internal static class BarRows
    {
        internal const int Most = 3;
        private const double LongestButton = 190, Slack = 0.01;

        /// <summary>The shortest button worth having: an icon with some of its title, or the icon alone upright.</summary>
        private static double Shortest(BarShape shape) => shape.Upright ? shape.IconSize + 12 : shape.IconSize + 72;

        private static double Longest(BarShape shape) => shape.Upright ? shape.Size : LongestButton;

        /// <summary>A button that is an icon and nothing else.</summary>
        private static double IconAlone(BarShape shape) => shape.Upright ? Shortest(shape) : shape.IconSize + 20;

        /// <summary>How long these buttons are side by side with none of them shortened, which is what a dock has room for.</summary>
        internal static double Length(IReadOnlyList<bool> iconAlone, BarShape shape)
        {
            double length = 0;
            foreach (bool small in iconAlone) length += small ? Math.Min(Longest(shape), IconAlone(shape)) : Longest(shape);
            return length;
        }

        /// <summary>The rows for these buttons in the room <paramref name="along"/> the bar. It gives a row back only
        /// once there is a button's room to spare, so opening and closing one window can't make the bar, and every
        /// maximized window with it, jump each time.</summary>
        internal static int Needed(IReadOnlyList<bool> iconAlone, double along, BarShape shape, int now)
        {
            if (double.IsInfinity(along) || along <= 0) return now;
            for (int rows = 1; rows < Most; rows++)
            {
                IReadOnlyList<bool> tried = rows < now ? [.. iconAlone, false] : iconAlone;
                if (Rows(tried, Shortest(shape), along, shape, null) <= rows) return rows;
            }
            return Most;
        }

        /// <summary>Each button's row, its start along the bar, and its length.</summary>
        internal static IReadOnlyList<(int Row, double Start, double Length)> Places(IReadOnlyList<bool> iconAlone, double along, BarShape shape, int rows)
        {
            double fits = 1, tooLong = Longest(shape);
            if (double.IsInfinity(along) || Rows(iconAlone, tooLong, along, shape, null) <= rows) fits = tooLong;
            else
                for (int i = 0; i < 24; i++)
                {
                    double middle = (fits + tooLong) / 2;
                    if (Rows(iconAlone, middle, along, shape, null) <= rows) fits = middle; else tooLong = middle;
                }
            var places = new List<(int, double, double)>(iconAlone.Count);
            Rows(iconAlone, fits, along, shape, places);
            return places;
        }

        private static int Rows(IReadOnlyList<bool> iconAlone, double length, double along, BarShape shape, List<(int, double, double)>? places)
        {
            int row = 0;
            double start = 0;
            foreach (bool small in iconAlone)
            {
                double own = small ? Math.Min(length, IconAlone(shape)) : length;
                if (start > 0 && start + own > along + Slack) { row++; start = 0; }
                places?.Add((row, start, own));
                start += own;
            }
            return row + 1;
        }
    }
}
