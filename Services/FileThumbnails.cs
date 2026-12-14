using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>
    /// Pictures of files this app can't draw itself: a video's frame, a PDF's first page, a document's saved
    /// preview. Another process draws them (HelperQueue.cs), and the window keeps its ordinary icon until one
    /// arrives, or for good when the file has none.
    /// </summary>
    internal sealed class FileThumbnails(Func<string, ProcessStartInfo>? start, TimeSpan limit)
        : HelperQueue<BitmapSource>(start, limit, remembered: 200)
    {
        internal const int SmallestUseful = 48;
        private const int LargestSide = 1024;
        private const string ThumbnailHandler = "{e357fccd-a995-4576-b01f-234630154e96}";
        private const string OlderHandler = "{BB2E617C-0920-11d1-9A0B-00C04FC2D6C1}";

        internal static FileThumbnails Shared { get; set; } = new(null, TimeSpan.FromSeconds(8));

        private static readonly Dictionary<string, bool> Handled = new(StringComparer.OrdinalIgnoreCase);
        private static readonly Lazy<bool> AdministratorHalf = new(Desktop.DesktopSession.IsAdministratorHalf);

        /// <summary>False in an administrator window, so that no other program's code runs as administrator.</summary>
        internal static bool MayAsk => !AdministratorHalf.Value;

        /// <summary>Whether this file could have such a picture. Reads nothing but the registry, once for each type.</summary>
        internal static bool Wanted(string path, bool directory, int px)
        {
            if (directory || px < SmallestUseful || Shell.MainWindow.DemoMode || DevicePath.Is(path) || IconCache.IsPhoto(path, directory)) return false;
            string extension;
            try { extension = Path.GetExtension(path); } catch (ArgumentException) { return false; }
            return extension.Length > 1 && HasHandler(extension) && MayAsk;
        }

        private static bool HasHandler(string extension)
        {
            lock (Handled)
            {
                if (Handled.TryGetValue(extension, out bool known)) return known;
                // Windows ships no handler for a PDF, and the helper draws those without one. A shortcut's only
                // passes on its target's picture, and the shortcut's own icon says more.
                bool handled = extension.Equals(".pdf", StringComparison.OrdinalIgnoreCase)
                    || (!extension.Equals(".lnk", StringComparison.OrdinalIgnoreCase)
                        && !extension.Equals(".url", StringComparison.OrdinalIgnoreCase)
                        && (Registered(extension, ThumbnailHandler) || Registered(extension, OlderHandler)));
                return Handled[extension] = handled;
            }
        }

        private static bool Registered(string extension, string kind)
        {
            const int ShellExtension = 16;
            var name = new StringBuilder(64);
            int length = name.Capacity;
            return AssocQueryString(0, ShellExtension, extension, kind, name, ref length) == 0 && name.Length > 0;
        }

        /// <summary>The size asked for. There are three, so zooming through the tile sizes doesn't draw a file again at each.</summary>
        internal static int Bucket(int px, double scale) => px * scale <= 96 ? 96 : px * scale <= 256 ? 256 : 512;

        internal static bool IsOnlineOnly(FileAttributes attributes)
        {
            const FileAttributes RecallOnOpen = (FileAttributes)0x40000, RecallOnDataAccess = (FileAttributes)0x400000;
            return (attributes & (FileAttributes.Offline | RecallOnOpen | RecallOnDataAccess)) != 0;
        }

        private protected override bool TryRead(BinaryReader from, out BitmapSource? answer) => TryRead(from, LargestSide, out answer);

        internal static bool TryRead(BinaryReader from, int largest, out BitmapSource? answer)
        {
            answer = null;
            int width = from.ReadInt32();
            if (width == 0) return true;
            int height = from.ReadInt32();
            if (width < 1 || width > largest || height < 1 || height > largest) return false;
            answer = Picture(width, height, from.ReadBytes(width * height * 4), largest);
            return answer != null;
        }

        /// <summary>Four bytes a pixel, blue first, top row first. Some handlers leave the transparency byte at zero
        /// all the way through, which means solid, not invisible.</summary>
        internal static BitmapSource? Picture(int width, int height, byte[] pixels, int largest = LargestSide)
        {
            if (width < 1 || width > largest || height < 1 || height > largest || pixels.Length != width * height * 4) return null;
            bool anyAlpha = false, straight = false;
            for (int at = 0; at < pixels.Length; at += 4)
            {
                byte alpha = pixels[at + 3];
                anyAlpha |= alpha != 0;
                straight |= pixels[at] > alpha || pixels[at + 1] > alpha || pixels[at + 2] > alpha;
            }
            var picture = BitmapSource.Create(width, height, 96, 96,
                !anyAlpha ? PixelFormats.Bgr32 : straight ? PixelFormats.Bgra32 : PixelFormats.Pbgra32, null, pixels, width * 4);
            picture.Freeze();
            return picture;
        }

        [DllImport("shlwapi.dll", EntryPoint = "AssocQueryStringW", CharSet = CharSet.Unicode)]
        private static extern int AssocQueryString(int flags, int what, string association, string? extra, StringBuilder result, ref int length);
    }
}
