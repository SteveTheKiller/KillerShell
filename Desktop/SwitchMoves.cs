using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Desktop
{
    /// <summary>Which window the switcher has chosen and how its grid is laid out, free of Windows calls and of WPF.</summary>
    internal static class SwitchMoves
    {
        private static readonly double[] Widths = [400, 340, 280, 240, 200, 160, 120, 90];

        /// <summary>The windows, the last used first. One nobody has used yet goes behind those, the newest button first.</summary>
        internal static IReadOnlyList<IntPtr> Recent(IReadOnlyList<IntPtr> recent, IReadOnlyList<IntPtr> shown, IntPtr front)
            => [.. shown.Where(window => window == front), .. recent.Where(window => window != front && shown.Contains(window)),
                .. shown.Where(window => window != front && !recent.Contains(window)).Reverse()];

        /// <summary>Tab goes around. The arrows stop at the edges, and follow the screen in a right-to-left language.</summary>
        internal static int Step(int at, int count, int columns, KeyAnswer move, bool mirrored)
        {
            if (count == 0) return 0;
            if (move is KeyAnswer.Next or KeyAnswer.Tasks) return (at + 1) % count;
            if (move == KeyAnswer.Back) return (at + count - 1) % count;
            int to = move switch
            {
                KeyAnswer.Left => at + (mirrored ? 1 : -1),
                KeyAnswer.Right => at + (mirrored ? -1 : 1),
                KeyAnswer.Up => at - columns,
                // From above a short last row, down goes to its end.
                KeyAnswer.Down => at / columns < (count - 1) / columns ? Math.Min(count - 1, at + columns) : at,
                _ => at,
            };
            return to < 0 || to >= count ? at : to;
        }

        /// <summary>The largest pictures that fit the room, in rows about as wide as the screen is. What a cell needs
        /// around its picture is given too.</summary>
        internal static (double Width, int Columns, int Rows) Fit(int count, double across, double down, double besides, double above)
        {
            foreach (double width in Widths)
            {
                int most = (int)(across / (width + besides)), deep = (int)(down / (width * 5 / 8 + above));
                if (most * deep < count) continue;
                int columns = Math.Min(most, Math.Max((int)Math.Ceiling(Math.Sqrt(count * 1.6)), (count + deep - 1) / deep));
                return (width, columns, (count + columns - 1) / columns);
            }
            double least = Widths[Widths.Length - 1];
            return (least, Math.Max(1, (int)(across / (least + besides))), Math.Max(1, (int)(down / (least * 5 / 8 + above))));
        }
    }
}
