using System;

namespace KillerShell.Services
{
    /// <summary>
    /// How a Performance summary box's top line gives way when the box gets narrow: the icon
    /// beside the reading shrinks first, then the number gives back the size it gained over the
    /// old 20 so the icon can stay, then the icon goes, and only then does the number shrink
    /// below its full size. The number is what the box is for, so it is never cut off while
    /// there is any size left to give.
    /// </summary>
    internal static class SummaryFit
    {
        internal const double IconLargest = 28;
        internal const double IconSmallest = 16;
        internal const double IconGap = 8;
        internal const double ValueLargest = 26;   // was 20, before the name moved to the box's corner (Steve, 2026-11-28)
        internal const double ValueBesideIcon = 20; // the smallest the number goes to keep the icon, which Steve keeps
        internal const double ValueSmallest = 11;

        /// <summary>The icon size (0 for none) and the number's font size for a box
        /// <paramref name="available"/> wide whose widest reading is
        /// <paramref name="readingWidth"/> wide at full size. Whole pixels and points, so
        /// neither sits between two and blurs.</summary>
        internal static (double Icon, double Value) Choose(double available, double readingWidth)
        {
            double icon = Math.Floor(Math.Min(IconLargest, available - readingWidth - IconGap));
            if (icon >= IconSmallest) return (icon, ValueLargest);
            if (readingWidth > 0)
            {
                double beside = Math.Floor(ValueLargest * (available - IconSmallest - IconGap) / readingWidth);
                if (beside >= ValueBesideIcon) return (IconSmallest, beside);
            }
            if (readingWidth <= available || readingWidth <= 0) return (0, ValueLargest);
            return (0, Math.Max(ValueSmallest, Math.Floor(ValueLargest * available / readingWidth)));
        }
    }
}
