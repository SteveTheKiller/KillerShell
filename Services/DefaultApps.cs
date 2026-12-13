using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace KillerShell.Services
{
    /// <summary>The app Windows opens a kind of file or link with. No name means none was chosen.</summary>
    internal sealed record DefaultApp(string Type, string Name);

    internal static class DefaultApps
    {
        private const int IsProtocol = 0x1000, Executable = 2, FriendlyName = 4;

        internal static IReadOnlyList<DefaultApp> Read()
            => [.. new[] { "http", "mailto", ".pdf", ".jpg", ".mp3", ".mp4", ".txt" }.Select(type => new DefaultApp(type, For(type)))];

        /// <summary>The app for a file type, such as ".pdf", or for a kind of link, such as "http".</summary>
        internal static string For(string type)
            // With none chosen Windows answers with the program that asks which to use.
            => Path.GetFileName(Ask(type, Executable)).Equals("OpenWith.exe", StringComparison.OrdinalIgnoreCase) ? "" : Ask(type, FriendlyName);

        private static string Ask(string type, int what)
        {
            var answer = new StringBuilder(1024);
            int length = answer.Capacity;
            return AssocQueryString(type[0] == '.' ? 0 : IsProtocol, what, type, null, answer, ref length) == 0 ? answer.ToString() : "";
        }

        [DllImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(int flags, int what, string association, string? extra, StringBuilder result, ref int length);
    }
}
