using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace KillerShell.Desktop
{
    /// <summary>The icons Windows can put on a desktop that are not files, in the order it puts them.</summary>
    internal enum DeskPlace { None, ThisPc, UserFolder, Network, RecycleBin, ControlPanel }

    internal enum DeskSort { Name, Type, Size, Date }

    /// <summary>One icon on the desktop.</summary>
    /// <param name="Key">What its spot is saved under. It leaves the folder out, so a desktop that OneDrive moves keeps its layout.</param>
    internal sealed record DeskItem(string Key, string Path, string Name, bool IsDirectory, DeskPlace Place = DeskPlace.None, long Size = 0, DateTime Modified = default);

    /// <summary>What is on the desktop: the user's own folder and the one every user of the PC shares, shown as one.</summary>
    internal static class DeskFiles
    {
        // No file name can hold these.
        private const string SharedMark = "*", PlaceMark = ":";

        internal static string Mine => Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        internal static string Shared => Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);

        internal static IReadOnlyList<DeskItem> List(string mine, string shared, IEnumerable<DeskPlace> places)
        {
            var items = new List<DeskItem>(places.Select(place => new DeskItem(PlaceMark + place, PathOf(place), "", true, place)));
            Add(mine, "", items);
            if (!SameFolder(mine, shared)) Add(shared, SharedMark, items);
            // Icons are kept by name whatever its capitals, and a folder can be set to hold two that differ only by those.
            return items.GroupBy(item => item.Key, StringComparer.OrdinalIgnoreCase).Select(same => same.First()).ToList();
        }

        private static void Add(string folder, string mark, List<DeskItem> items)
        {
            if (folder.Length == 0) return;
            try
            {
                foreach (var entry in new DirectoryInfo(folder).EnumerateFileSystemInfos())
                {
                    if ((entry.Attributes & FileAttributes.Hidden) != 0) continue;
                    var file = entry as FileInfo;
                    items.Add(new DeskItem(mark + entry.Name, entry.FullName, file == null ? entry.Name : Label(entry.Name), file == null, DeskPlace.None, file?.Length ?? 0, entry.LastWriteTime));
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }   // what was read so far is shown
        }

        /// <summary>The key a file on the desktop has, or null for one that isn't on it.</summary>
        internal static string? KeyOf(string path, string mine, string shared)
        {
            string folder = Path.GetDirectoryName(path) ?? "";
            return SameFolder(folder, mine) ? Path.GetFileName(path) : SameFolder(folder, shared) ? SharedMark + Path.GetFileName(path) : null;
        }

        /// <summary>A shortcut goes without its ending, as it does everywhere in Windows.</summary>
        internal static string Label(string name)
            => Path.GetExtension(name).ToLowerInvariant() is ".lnk" or ".url" ? Path.GetFileNameWithoutExtension(name) : name;

        internal static bool SameFolder(string a, string b) => string.Equals(a.TrimEnd('\\'), b.TrimEnd('\\'), StringComparison.OrdinalIgnoreCase);

        /// <summary>Names in the order Windows lists them, with 2 before 10.</summary>
        internal static readonly IComparer<string> ByName = Comparer<string>.Create(StrCmpLogicalW);

        /// <summary>The order icons are put down in: places, then folders, then files.</summary>
        internal static IReadOnlyList<DeskItem> Sort(IEnumerable<DeskItem> items, DeskSort by)
        {
            var ordered = items.OrderBy(item => item.Place == DeskPlace.None).ThenBy(item => item.Place).ThenBy(item => !item.IsDirectory);
            ordered = by switch
            {
                DeskSort.Type => ordered.ThenBy(item => item.IsDirectory ? "" : Path.GetExtension(item.Path), StringComparer.OrdinalIgnoreCase),
                DeskSort.Size => ordered.ThenByDescending(item => item.Size),
                DeskSort.Date => ordered.ThenByDescending(item => item.Modified),
                _ => ordered,
            };
            return [.. ordered.ThenBy(item => item.Name, ByName).ThenBy(item => item.Key, StringComparer.Ordinal)];
        }

        // The icons that are not files. Windows keeps which are shown here, and Desktop icon settings is where that is chosen.
        private const string Hidden = @"Software\Microsoft\Windows\CurrentVersion\Explorer\HideDesktopIcons\NewStartPanel";

        private static readonly (DeskPlace Place, string Id)[] Places =
        [
            (DeskPlace.ThisPc, "{20D04FE0-3AEA-1069-A2D8-08002B30309D}"),
            (DeskPlace.UserFolder, "{59031a47-3f72-44a7-89c5-5595fe6b30ee}"),
            (DeskPlace.Network, "{F02C1A0D-BE21-4350-88B0-7367FC96EF3C}"),
            (DeskPlace.RecycleBin, "{645FF040-5081-101B-9F08-00AA002F954E}"),
            (DeskPlace.ControlPanel, "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}"),
        ];

        internal static IReadOnlyList<DeskPlace> ShownPlaces()
        {
            using var key = Registry.CurrentUser.OpenSubKey(Hidden);
            // Only the bin is there until something else is asked for.
            return [.. Places.Where(p => (key?.GetValue(p.Id) is int hidden ? hidden : p.Place == DeskPlace.RecycleBin ? 0 : 1) == 0).Select(p => p.Place)];
        }

        /// <summary>The name KillerShell's own windows know the place by, or its folder.</summary>
        internal static string PathOf(DeskPlace place) => place switch
        {
            DeskPlace.ThisPc => Shell.MainWindow.ThisPc,
            DeskPlace.UserFolder => Environment.GetFolderPath(Environment.SpecialFolder.UserProfile),
            DeskPlace.Network => Shell.MainWindow.NetworkPlace,
            DeskPlace.RecycleBin => Shell.MainWindow.RecycleBin,
            _ => "::" + Places.First(p => p.Place == place).Id,
        };

        [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)] private static extern int StrCmpLogicalW(string a, string b);
    }
}
