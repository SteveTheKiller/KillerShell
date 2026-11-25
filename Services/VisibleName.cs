using System;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// File names as they are drawn for the user.
    /// </summary>
    internal static class VisibleName
    {
        /// <summary>
        /// Bidi controls shown as visible escapes. "invoice" + U+202E + "fdp.exe" would otherwise
        /// draw as "invoiceexe.pdf" in the list and in a delete or open confirmation.
        /// </summary>
        internal static string Escape(string? name)
        {
            if (string.IsNullOrEmpty(name)) return string.Empty;
            if (name!.IndexOfAny(Controls) < 0) return name;

            var sb = new System.Text.StringBuilder(name.Length + 16);
            foreach (char c in name)
            {
                if (Array.IndexOf(Controls, c) >= 0) sb.Append("<U+").Append(((int)c).ToString("X4")).Append('>');
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static readonly char[] Controls =
        [
            '‪', '‫', '‬', '‭', '‮',   // embeddings and overrides
            '⁦', '⁧', '⁨', '⁩',             // isolates
            '‎', '‏', '؜',                       // directional marks
        ];

        /// <summary>The first <paramref name="max"/> paths, one per line, for a confirm dialog.</summary>
        internal static string PathList(IEnumerable<string> paths, int max)
            => string.Join(Environment.NewLine, paths.Take(max).Select(Escape));
    }
}
