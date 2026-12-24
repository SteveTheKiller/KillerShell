using System.Text;

namespace KillerShell.Services
{
    /// <summary>What a KillerShell window is called in the taskbar, Alt+Tab and Win+Tab: what its active tab shows.</summary>
    internal static class WindowName
    {
        private const int Longest = 100;

        /// <param name="shown">The tab's own title. A terminal's can come from the program in it, and a folder's from
        /// whoever named the folder, so neither is trusted to be one short line.</param>
        /// <param name="kind">What the tab is, for a terminal and for a tab without a title.</param>
        /// <param name="escalated">"Escalated: {0}" for an administrator window, or nothing for an ordinary one. It comes
        /// first, because a taskbar button cuts off the end.</param>
        internal static string Of(string? shown, string kind, bool terminal, string? escalated)
        {
            string name = OneLine(shown);
            // A terminal's title is only the folder it's in, which would read like a file list of that folder.
            name = name.Length == 0 ? kind : terminal ? name + " - " + kind : name;
            return escalated == null ? name : string.Format(escalated, name);
        }

        /// <summary>The title of an SSH tab: what the server calls it, and the connection's name until it does. Windows itself
        /// names a new console after its program, which is no title.</summary>
        internal static string OfServer(string? told, string name, string program)
            => told == null || told.IndexOf(program, System.StringComparison.OrdinalIgnoreCase) >= 0 || OneLine(told) is not { Length: > 0 } title ? name : title;

        private static string OneLine(string? text)
        {
            var line = new StringBuilder();
            bool gap = false;
            foreach (char c in VisibleName.Escape(text))
            {
                if (char.IsWhiteSpace(c) || char.IsControl(c)) { gap = line.Length > 0; continue; }
                if (gap) line.Append(' ');
                gap = false;
                line.Append(c);
                if (line.Length > Longest) break;
            }
            if (line.Length <= Longest) return line.ToString();
            line.Length = Longest - 3;
            if (char.IsHighSurrogate(line[line.Length - 1])) line.Length--;   // never half a character
            return line.ToString().TrimEnd() + "...";
        }
    }
}
