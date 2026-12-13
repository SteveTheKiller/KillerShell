using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>
    /// Windows' network places: the shares Explorer lists under "Network locations", kept as
    /// shortcuts in %AppData%\Microsoft\Windows\Network Shortcuts. Each place is a folder holding
    /// target.lnk (an older one can be a bare .lnk). The sidebar tree lists them under Network.
    /// Reading them touches only those local shortcut files, never the share itself.
    /// </summary>
    internal static class NetworkPlaces
    {
        /// <summary>The tree's Network group, and the Network listing it opens (Shell/NetworkView.cs). Not a real
        /// path, so no folder ever falls under it by prefix; a folder inside a place is matched through <see cref="Contains"/>.</summary>
        internal const string GroupPath = ":Network:";

        internal static string Folder => Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), @"Microsoft\Windows\Network Shortcuts");

        internal static IReadOnlyList<(string Name, string Path)> Read() => Read(Folder, ShortcutTarget.RawPath);

        /// <summary>The places in <paramref name="folder"/> that point at a share, sorted by name,
        /// one per share. <paramref name="target"/> reads a .lnk's target without resolving it.</summary>
        internal static IReadOnlyList<(string Name, string Path)> Read(string folder, Func<string, string?> target)
        {
            var links = new List<(string name, string lnk)>();
            try
            {
                foreach (string dir in Directory.GetDirectories(folder))
                {
                    string lnk = Path.Combine(dir, "target.lnk");
                    if (File.Exists(lnk)) links.Add((Path.GetFileName(dir), lnk));
                }
                foreach (string lnk in Directory.GetFiles(folder, "*.lnk"))
                    links.Add((Path.GetFileNameWithoutExtension(lnk), lnk));
            }
            catch (IOException) { return []; }
            catch (UnauthorizedAccessException) { return []; }

            var places = new List<(string Name, string Path)>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (name, lnk) in links.OrderBy(l => l.name, StringComparer.CurrentCultureIgnoreCase))
            {
                string? path;
                try { path = target(lnk)?.Trim(); }
                catch { continue; }
                if (!IsShare(path)) continue;
                path = path!.TrimEnd('\\');
                if (seen.Add(path)) places.Add((name, path));
            }
            return places;
        }

        /// <summary>True when <paramref name="path"/> is <paramref name="place"/> or a folder inside it.</summary>
        internal static bool Contains(string place, string path)
            => path.StartsWith(place, StringComparison.OrdinalIgnoreCase)
               && (path.Length == place.Length || path[place.Length] == '\\');

        // A UNC share (\\server\share), not a \\?\ or \\.\ device path and not a web or FTP place.
        private static bool IsShare(string? path)
            => path != null && path.StartsWith(@"\\", StringComparison.Ordinal)
               && !path.StartsWith(@"\\?\", StringComparison.Ordinal) && !path.StartsWith(@"\\.\", StringComparison.Ordinal)
               && path.TrimEnd('\\').IndexOf('\\', 2) > 2;
    }
}
