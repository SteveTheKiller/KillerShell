using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>What a list shows of a picture.</summary>
    /// <param name="Preview">A small one, as JPEG on white.</param>
    internal sealed record ClipLook(int Width, int Height, byte[] Preview);

    /// <summary>
    /// The clipboard's pictures. The history keeps them as PNG. Any program can put anything on the clipboard, so what is damaged
    /// or bigger than a picture can be comes back as null.
    /// </summary>
    internal static class ClipPicture
    {
        /// <summary>Five screens of 3840 by 2160 are 41 million.</summary>
        private const int MostPixels = 64 << 20;

        /// <summary>The most bytes a bitmap can have.</summary>
        internal const long MostRaw = 4L * MostPixels + 4096;

        // Twice what the list shows, for a screen at 200%.
        private const int PreviewWidth = 320, PreviewHeight = 128;

        private const int Header = 40, Masks = 3, MasksWithAlpha = 6;
        private static readonly byte[] PngStart = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];

        /// <summary>A bitmap as the clipboard has it, as PNG.</summary>
        internal static byte[]? FromDib(byte[] dib)
        {
            if (PixelsAt(dib) is not { } pixels) return null;
            LetGoSoon(dib.Length);
            using var file = new MemoryStream(14 + dib.Length);
            // The clipboard's bitmap is a .bmp file without the first bytes, which say where its pixels are.
            file.WriteByte((byte)'B');
            file.WriteByte((byte)'M');
            file.Write(BitConverter.GetBytes(14 + dib.Length), 0, 4);
            file.Write(new byte[4], 0, 4);
            file.Write(BitConverter.GetBytes(14 + pixels), 0, 4);
            file.Write(dib, 0, dib.Length);
            file.Position = 0;
            return Try(() =>
            {
                var picture = new BmpBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad).Frames[0];
                // Without the fourth byte of each pixel, which most programs leave zero.
                return Save(new PngBitmapEncoder(), new FormatConvertedBitmap(picture, PixelFormats.Bgr24, null, 0));
            });
        }

        /// <summary>Where the pixels begin. Null when it isn't a bitmap, or has less than it says.</summary>
        private static int? PixelsAt(byte[] dib)
        {
            if (dib.Length < Header) return null;
            int header = BitConverter.ToInt32(dib, 0), width = BitConverter.ToInt32(dib, 4), height = BitConverter.ToInt32(dib, 8);
            int bits = BitConverter.ToInt16(dib, 14), packed = BitConverter.ToInt32(dib, 16), colors = BitConverter.ToInt32(dib, 32);
            if (header < Header || header > dib.Length || height == int.MinValue || !IsPicture(width, Math.Abs(height)) || colors is < 0 or > 256) return null;
            if (bits is not (1 or 4 or 8 or 16 or 24 or 32)) return null;
            if (bits <= 8 && colors == 0) colors = 1 << bits;
            int masks = header > Header ? 0 : packed == Masks ? 12 : packed == MasksWithAlpha ? 16 : 0;
            int pixels = header + masks + 4 * colors;
            long row = ((long)width * bits + 31) / 32 * 4;
            bool plain = packed is 0 or Masks or MasksWithAlpha;
            return pixels >= dib.Length || plain && pixels + row * Math.Abs(height) > dib.Length ? null : pixels;
        }

        private static bool IsPicture(int width, int height) => width > 0 && height > 0 && (long)width * height <= MostPixels;

        /// <summary>A program's own PNG without what is behind its end.</summary>
        internal static byte[]? Whole(byte[] data)
        {
            if (!IsPng(data)) return null;
            for (long at = PngStart.Length; at + 12 <= data.Length;)
            {
                long next = at + 12 + Number(data, (int)at);
                if (next > data.Length) return null;
                if (Encoding.ASCII.GetString(data, (int)at + 4, 4) == "IEND")
                {
                    if (next < data.Length) Array.Resize(ref data, (int)next);
                    return data;
                }
                at = next;
            }
            return null;
        }

        private static bool IsPng(byte[] data) => data.Length >= 33 && data.Take(PngStart.Length).SequenceEqual(PngStart);
        private static uint Number(byte[] data, int at) => (uint)(data[at] << 24 | data[at + 1] << 16 | data[at + 2] << 8 | data[at + 3]);

        /// <summary>How big it is, from its first bytes. Null when nobody has a picture of that size.</summary>
        private static (int Width, int Height)? SizeOf(byte[] png)
        {
            if (!IsPng(png)) return null;
            var (width, height) = ((int)Number(png, 16), (int)Number(png, 20));
            return IsPicture(width, height) ? (width, height) : null;
        }

        /// <summary>What the list shows of it.</summary>
        internal static ClipLook? Look(byte[] png)
        {
            if (SizeOf(png) is not var (width, height)) return null;
            double scale = Math.Min(1, Math.Min((double)PreviewWidth / width, (double)PreviewHeight / height));
            int wide = Math.Max(1, (int)Math.Round(width * scale)), high = Math.Max(1, (int)Math.Round(height * scale));
            return Try(() =>
            {
                var small = Decode(png, scale < 1 ? wide : 0, scale < 1 ? high : 0);
                byte[] pixels = new byte[4 * small.PixelWidth * small.PixelHeight];
                PutOnWhite(small, pixels, 0, fromTheTop: true);
                var preview = BitmapSource.Create(small.PixelWidth, small.PixelHeight, 96, 96, PixelFormats.Bgr32, null, pixels, 4 * small.PixelWidth);
                return new ClipLook(width, height, Save(new JpegBitmapEncoder { QualityLevel = 85 }, preview));
            });
        }

        /// <summary>A picture to show, such as a preview.</summary>
        internal static BitmapSource? Open(byte[] picture) => Try(() => Decode(picture, 0, 0));

        /// <summary>The picture as a plain bitmap, which every program that takes pictures can read. What is see-through comes out white.</summary>
        internal static byte[]? ToDib(byte[] png)
        {
            if (SizeOf(png) is not var (width, height)) return null;
            LetGoSoon(4L * width * height);
            return Try(() =>
            {
                var picture = Decode(png, 0, 0);
                byte[] dib = Bitmap(picture.PixelWidth, picture.PixelHeight);
                PutOnWhite(picture, dib, Header, fromTheTop: false);
                return dib;
            });
        }

        /// <summary>A plain bitmap without its pixels, which are four bytes each and start with the lowest row.</summary>
        internal static byte[] Bitmap(int width, int height)
        {
            byte[] dib = new byte[Header + 4L * width * height];
            foreach (var (at, value) in new[] { (0, Header), (4, width), (8, height), (12, 1 | 32 << 16), (20, dib.Length - Header) })
                BitConverter.GetBytes(value).CopyTo(dib, at);
            return dib;
        }

        /// <summary>Gives the memory of a big picture back a few seconds later. Converting a screenshot of three large screens takes 350 MB,
        /// and a taskbar with nothing to do would hold on to them for hours.</summary>
        private static void LetGoSoon(long bytes)
        {
            if (bytes >= 16 << 20) Collector.Change(5000, Timeout.Infinite);
        }

        private static readonly Timer Collector = new(_ =>
        {
            GC.Collect();
            GC.WaitForPendingFinalizers();   // which hold most of it, outside of .NET
            GC.Collect();
        });

        private static BitmapImage Decode(byte[] picture, int width, int height)
        {
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.CreateOptions = BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile;
            image.StreamSource = new MemoryStream(picture, writable: false);
            if (width > 0) (image.DecodePixelWidth, image.DecodePixelHeight) = (width, height);
            image.EndInit();
            image.Freeze();
            return image;
        }

        /// <summary>Writes the pixels with four bytes each.</summary>
        private static void PutOnWhite(BitmapSource picture, byte[] pixels, int from, bool fromTheTop)
        {
            int width = picture.PixelWidth, height = picture.PixelHeight, row = 4 * width;
            var source = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
            for (int y = 0; y < height; y++)
                source.CopyPixels(new Int32Rect(0, y, width, 1), pixels, row, from + row * (fromTheTop ? y : height - 1 - y));
            for (int at = from; at < pixels.Length; at += 4)
            {
                int alpha = pixels[at + 3];
                if (alpha == 255) continue;
                for (int color = at; color < at + 3; color++) pixels[color] = (byte)((pixels[color] * alpha + 255 * (255 - alpha)) / 255);
                pixels[at + 3] = 255;
            }
        }

        private static byte[] Save(BitmapEncoder encoder, BitmapSource picture)
        {
            encoder.Frames.Add(BitmapFrame.Create(picture));
            using var memory = new MemoryStream();
            encoder.Save(memory);
            return memory.ToArray();
        }

        private static T? Try<T>(Func<T> work) where T : class
        {
            try { return work(); }
            // Everything that Windows' decoders are known to say about a damaged picture.
            catch (Exception error) when (error is FileFormatException or NotSupportedException or IOException or ArgumentException or OverflowException or InvalidOperationException or ExternalException or OutOfMemoryException) { return null; }
        }
    }

    /// <summary>The clipboard's list of files, as Windows has it: a header, and the paths with a zero after each.</summary>
    internal static class ClipDrop
    {
        private const int Header = 20;

        internal static IReadOnlyList<string> Paths(byte[] drop)
        {
            if (drop.Length < Header) return [];
            int start = BitConverter.ToInt32(drop, 0);
            if (start < Header || start >= drop.Length) return [];
            string all = BitConverter.ToInt32(drop, 16) != 0 ? Encoding.Unicode.GetString(drop, start, (drop.Length - start) / 2 * 2) : Encoding.Default.GetString(drop, start, drop.Length - start);
            // What can't be in a path. .NET fails at some of it, and a line break divides one path from the next in the history.
            return [.. all.Split('\0').TakeWhile(path => path.Length > 0).Where(path => path.IndexOfAny(Never) < 0)];
        }

        private static readonly char[] Never = Path.GetInvalidPathChars();

        internal static byte[] Of(IEnumerable<string> paths)
        {
            byte[] names = Encoding.Unicode.GetBytes(string.Concat(paths.Select(path => path + "\0")) + "\0"), drop = new byte[Header + names.Length];
            drop[0] = Header;
            drop[16] = 1;   // two bytes for each letter
            names.CopyTo(drop, Header);
            return drop;
        }
    }
}
