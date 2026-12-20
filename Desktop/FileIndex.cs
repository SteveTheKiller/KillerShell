using System;
using System.Collections.Generic;
using System.Data.OleDb;
using System.IO;
using System.Linq;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>Finds files by name in the index Windows keeps for its own search. With that switched off there are none.</summary>
    internal static class FileIndex
    {
        private const int Most = 8;

        /// <summary>The newest files with every typed word in their names. Takes a fraction of a second, so never on a window's thread.</summary>
        internal static IReadOnlyList<string> Find(string typed)
        {
            if (Words(typed) is not { } words) return [];
            try
            {
                using var index = new OleDbConnection("Provider=Search.CollatorDSO;Extended Properties='Application=Windows';");
                index.Open();
                using var ask = index.CreateCommand();
                ask.CommandText = "SELECT TOP " + Most + " System.ItemPathDisplay FROM SYSTEMINDEX WHERE SCOPE='file:' AND CONTAINS(System.FileName, '" + words + "') ORDER BY System.DateModified DESC";
                using var rows = ask.ExecuteReader();
                var found = new List<string>();
                while (rows.Read())
                    if (rows[0] is string { Length: > 3 } path && path[1] == ':') found.Add(path);
                return found;
            }
            catch (Exception error) when (error is OleDbException or InvalidOperationException or System.Runtime.InteropServices.COMException) { return []; }
        }

        /// <summary>The typed words as the index wants them, or nothing for too few letters. Only letters and digits are
        /// left, so nothing typed can be read as part of the question.</summary>
        internal static string? Words(string typed)
        {
            string plain = new([.. typed.Select(c => char.IsLetterOrDigit(c) ? c : ' ')]);
            string[] words = plain.Split([' '], StringSplitOptions.RemoveEmptyEntries);
            return words.Sum(word => word.Length) < 2 ? null : string.Join(" AND ", words.Select(word => "\"" + word + "*\""));
        }
    }

    /// <summary>The files opened last, from the shortcuts Windows keeps of them. It keeps none when that is switched off.</summary>
    internal static class RecentFiles
    {
        private const int Most = 8, LookedAt = 60;

        internal static IReadOnlyList<string> Now()
        {
            try
            {
                var links = new DirectoryInfo(Environment.GetFolderPath(Environment.SpecialFolder.Recent)).GetFiles("*.lnk")
                    .OrderByDescending(link => link.LastWriteTimeUtc).Take(LookedAt).Select(link => ShortcutTarget.RawPath(link.FullName));
                return Pick(links, path => new DriveInfo(path.Substring(0, 1)).DriveType != DriveType.Network && File.Exists(path), Most);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException) { return []; }
        }

        /// <summary>The first few that are still there, each once. A file on another computer is left out, because looking
        /// for it can wait on that computer and signs in to it.</summary>
        internal static IReadOnlyList<string> Pick(IEnumerable<string?> paths, Func<string, bool> exists, int most)
            => [.. paths.OfType<string>().Where(path => path.Length > 3 && !ShortcutTarget.IsRemote(path)).Distinct(StringComparer.OrdinalIgnoreCase).Where(exists).Take(most)];
    }
}
