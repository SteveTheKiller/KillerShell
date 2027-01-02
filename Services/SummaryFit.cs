using System;

namespace KillerShell.Services
{
    /// <summary>
    /// How a Performance summary box's top line gives way when the box gets narrow. The icon keeps
    /// its full size, so every box's icon matches. Network's came out smaller before.
    /// The number shrinks beside it instead, down to ValueBesideIcon, and past that the icon goes
    /// and the number takes the room back. The number is what the box is for, so it is never cut
    /// off while there is any size left to give.
    /// </summary>
    internal static class SummaryFit
    {
        internal const double IconLargest = 28;
        internal const double IconGap = 8;
        internal const double ValueLargest = 26;   // was 20, before the name moved to the box's corner
        internal const double ValueBesideIcon = 16; // the smallest the number goes to keep the icon
        internal const double ValueSmallest = 11;
        /// <summary>The unit ("%", "KB/s") beside the number, as a share of the number's size.</summary>
        internal const double UnitScale = 0.6;

        /// <summary>A reading split at its last space into the number and the unit with its leading space.</summary>
        internal static (string Number, string Unit) Split(string reading)
        {
            reading ??= string.Empty;
            int space = reading.LastIndexOf(' ');
            return space < 0 ? (reading, string.Empty) : (reading.Substring(0, space), reading.Substring(space));
        }

        /// <summary>How wide a number is. <paramref name="room"/> counts each digit as the font's widest, so for a tile's widest
        /// reading it is the room every number fits in.</summary>
        internal static double Width(string number, Func<char, double> letter, bool room = false)
        {
            double digit = 0, all = 0;
            if (room) for (char each = '0'; each <= '9'; each++) digit = Math.Max(digit, letter(each));
            foreach (char each in number) all += room && each is >= '0' and <= '9' ? digit : letter(each);
            return all;
        }

        /// <summary>The icon size (0 for none) and the number's font size for a box
        /// <paramref name="available"/> wide whose widest reading is
        /// <paramref name="readingWidth"/> wide at full size. Whole points, so the number
        /// never sits between two sizes and blurs.</summary>
        internal static (double Icon, double Value) Choose(double available, double readingWidth)
        {
            if (readingWidth <= 0) return (IconLargest, ValueLargest);
            double beside = Math.Floor(ValueLargest * (available - IconLargest - IconGap) / readingWidth);
            if (beside >= ValueBesideIcon) return (IconLargest, Math.Min(ValueLargest, beside));
            if (readingWidth <= available) return (0, ValueLargest);
            return (0, Math.Max(ValueSmallest, Math.Floor(ValueLargest * available / readingWidth)));
        }
    }
}
