using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows.Media;

namespace KillerShell.Services
{
    /// <summary>The kinds of file the storage map tells apart by color. None is a folder, or a file nobody has looked at yet.</summary>
    internal enum StorageKind : byte { None, Data, Programs, Videos, System, Pictures, Archives, Music, Documents, Code, Other }

    internal static class StorageAnalysisLogic
    {
        private static readonly Dictionary<string, string> ExtensionCategories = BuildCategories();

        /// <summary>The scan progress line: folder and file counts, total size, and what was skipped.</summary>
        internal static string ScanSummary(long dirs, long files, string size, long skipped, Func<string, string> loc)
        {
            var ci = System.Globalization.CultureInfo.InvariantCulture;
            return string.Format(ci, loc("Str_Storage_ScanCounts"), dirs.ToString("N0", ci), files.ToString("N0", ci)) + "  " + size +
                   (skipped > 0 ? "  (" + skipped.ToString("N0", ci) + " " + loc("Str_Storage_Skipped") + ")" : "");
        }

        internal static string ShortSize(long bytes)
        {
            const long mb = 1L << 20;
            const long gb = 1L << 30;
            if (bytes >= gb) return (bytes / gb).ToString(CultureInfo.InvariantCulture) + "G";
            if (bytes >= mb) return (bytes / mb).ToString(CultureInfo.InvariantCulture) + "M";
            return (bytes / 1024).ToString(CultureInfo.InvariantCulture) + "K";
        }

        internal static string FormatSize(long bytes)
        {
            const double kb = 1024;
            const double mb = kb * 1024;
            const double gb = mb * 1024;
            const double tb = gb * 1024;
            if (bytes >= tb) return (bytes / tb).ToString("0.00", CultureInfo.InvariantCulture) + " TB";
            if (bytes >= gb) return (bytes / gb).ToString("0.00", CultureInfo.InvariantCulture) + " GB";
            if (bytes >= mb) return (bytes / mb).ToString("0.0", CultureInfo.InvariantCulture) + " MB";
            if (bytes >= kb) return (bytes / kb).ToString("0.0", CultureInfo.InvariantCulture) + " KB";
            return bytes.ToString(CultureInfo.InvariantCulture) + " B";
        }

        internal static string CategoryFor(string fileName)
        {
            int dot = fileName.LastIndexOf('.');
            string extension = dot >= 0 && dot < fileName.Length - 1 ? fileName[(dot + 1)..] : string.Empty;
            return ExtensionCategories.TryGetValue(extension, out string? category) ? category : "oth";
        }

        /// <summary>What the map colors a file as. Broader than CategoryFor, whose names the command line prints.</summary>
        internal static StorageKind KindOf(string fileName)
        {
            string category = CategoryFor(fileName);
            return category switch
            {
                "img" => StorageKind.Pictures,
                "vid" => StorageKind.Videos,
                "aud" => StorageKind.Music,
                "doc" => StorageKind.Documents,
                "arc" => StorageKind.Archives,
                "code" => StorageKind.Code,
                "data" or "pkg" => StorageKind.Data,
                "font" or "cfg" => StorageKind.System,
                "sys" => SystemFiles.Contains(fileName[fileName.LastIndexOf('.')..]) ? StorageKind.System : StorageKind.Programs,
                _ => StorageKind.Other,
            };
        }

        private static readonly HashSet<string> SystemFiles = new(StringComparer.OrdinalIgnoreCase)
            { ".sys", ".drv", ".efi", ".mui", ".winmd", ".pdb", ".lib", ".obj", ".lnk" };

        internal static Color KindColor(StorageKind kind) => kind switch
        {
            StorageKind.Data => Color.FromRgb(0x38, 0xA0, 0x83),
            StorageKind.Programs => Color.FromRgb(0x3F, 0x7F, 0xC4),
            StorageKind.Videos => Color.FromRgb(0xD9, 0x69, 0x4F),
            StorageKind.System => Color.FromRgb(0x7B, 0x80, 0x87),
            StorageKind.Pictures => Color.FromRgb(0xCF, 0x7F, 0xB4),
            StorageKind.Archives => Color.FromRgb(0x8B, 0x7F, 0xD0),
            StorageKind.Music => Color.FromRgb(0x6F, 0xA9, 0xCF),
            StorageKind.Documents => Color.FromRgb(0xC9, 0xAD, 0x4B),
            StorageKind.Code => Color.FromRgb(0xD3, 0x9A, 0x55),
            _ => Color.FromRgb(0x56, 0x5B, 0x61),
        };

        /// <summary>The kind's name: the key of its text, and the English for where there are no language files.</summary>
        internal static (string Key, string English) KindName(StorageKind kind) => kind switch
        {
            StorageKind.Data => ("Str_Storage_KindData", "Data"),
            StorageKind.Programs => ("Str_Pc_Programs", "Programs"),
            StorageKind.Videos => ("Str_QA_Videos", "Videos"),
            StorageKind.System => ("Str_Storage_KindSystem", "System"),
            StorageKind.Pictures => ("Str_QA_Pictures", "Pictures"),
            StorageKind.Archives => ("Str_Storage_KindArchives", "Archives"),
            StorageKind.Music => ("Str_QA_Music", "Music"),
            StorageKind.Documents => ("Str_QA_Documents", "Documents"),
            StorageKind.Code => ("Str_Storage_KindCode", "Code"),
            _ => ("Str_Storage_KindOther", "Other"),
        };

        internal const int Kinds = 11;

        /// <summary>The legend: the kinds that take up room, largest first, each with its share of the total in percent.</summary>
        internal static List<(StorageKind Kind, string Share)> Shares(long[] bytesByKind, long total)
        {
            var kinds = new List<(StorageKind Kind, long Bytes)>();
            for (int i = 1; i < bytesByKind.Length; i++)
                if (bytesByKind[i] > 0) kinds.Add(((StorageKind)i, bytesByKind[i]));
            kinds.Sort((a, b) => a.Bytes == b.Bytes ? a.Kind.CompareTo(b.Kind) : b.Bytes.CompareTo(a.Bytes));   // two of one size never trade places
            return kinds.ConvertAll(k => (k.Kind, Percent(k.Bytes, total)));
        }

        private static string Percent(long bytes, long total)
        {
            double percent = total > 0 ? 100.0 * bytes / total : 0;
            return percent < 0.05 ? "<0.1%"
                : percent.ToString(percent < 9.95 ? "0.0" : "0", CultureInfo.InvariantCulture) + "%";
        }

        private static Dictionary<string, string> BuildCategories()
        {
            var categories = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            void Add(string category, string extensions)
            {
                foreach (string extension in extensions.Split(' ')) categories[extension] = category;
            }
            Add("img", "png jpg jpeg gif bmp webp ico svg tif tiff raw heic heif avif jxl psd xcf kra");
            Add("vid", "mp4 mkv avi mov wmv flv webm m4v mpg mpeg ts mts m2ts vob 3gp ogv");
            Add("aud", "mp3 wav flac ogg m4a wma aac opus mid midi aif aiff alac ape");
            Add("doc", "pdf doc docx xls xlsx ppt pptx odt ods odp txt md rtf csv epub mobi azw azw3 one msg eml tex");
            Add("arc", "zip rar 7z tar gz bz2 xz zst tgz tbz2 txz iso cab wim vhd vhdx vdi vmdk qcow qcow2 img");
            Add("code", "cs fs fsx vb js jsx ts tsx py cpp c h hpp html css xaml json xml yml yaml sql ps1 psm1 sh bat cmd java rs go rb lua php swift kt kts dart scala vue svelte razor cshtml");
            Add("sys", "exe dll sys msi msp msix appx ocx drv efi mui winmd pdb lib obj lnk scr cpl");
            Add("data", "db db3 sqlite sqlite3 mdb accdb dbf dat bin blob cache index edb ldf mdf ndf log evtx etl trace dmp dump bak tmp temp ost pst");
            Add("pkg", "archive pak vpk cpk bundle bundles asset assets resource resources unity3d uasset uexp ubulk utoc ucas pck");
            Add("font", "ttf otf woff woff2 eot fon fnt");
            Add("cfg", "ini cfg conf config toml properties reg inf manifest lock");
            return categories;
        }

        internal static long Aggregate<T>(T node, Func<T, IList<T>?> children,
            Func<T, long> readSize, Action<T, long> writeSize)
        {
            IList<T>? descendants = children(node);
            if (descendants == null) return readSize(node);
            long total = 0;
            foreach (T child in descendants)
                total += Aggregate(child, children, readSize, writeSize);
            writeSize(node, total);
            var sorted = new List<T>(descendants);
            sorted.Sort((left, right) => readSize(right).CompareTo(readSize(left)));
            descendants.Clear();
            foreach (T child in sorted) descendants.Add(child);
            return total;
        }
    }
}
