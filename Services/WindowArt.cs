using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;

namespace KillerShell.Services
{
    /// <summary>
    /// A tab's picture as an icon for its window. The strip's art is 160 pixels wide, and Windows asks a window for
    /// icons of 16 to 96 depending on the scaling, so the icon carries every one of those sizes and nothing has to be
    /// stretched afterwards.
    /// </summary>
    internal static class WindowArt
    {
        private static readonly int[] Sizes = [16, 20, 24, 28, 32, 40, 48, 56, 64, 80, 96];

        // By the picture itself, so a theme or a folder color with other art gets another icon.
        private static readonly ConditionalWeakTable<ImageSource, BitmapFrame> Made = new();

        /// <summary>The icon, or nothing for a tab without a picture of its own.</summary>
        internal static BitmapFrame? Of(SearchTab tab)
        {
            // 98SE has other pictures below 32 than above.
            if (TabFolderIconConverter.PictureOf(tab, 32, onDisk: false) is not BitmapSource large) return null;
            var small = TabFolderIconConverter.PictureOf(tab, 16, onDisk: false) as BitmapSource ?? large;
            return Made.GetValue(large, _ => Make(small, large));
        }

        private static BitmapFrame Make(BitmapSource small, BitmapSource large)
        {
            byte[][] pictures = [.. Sizes.Select(size => Png(size < 32 ? small : large, size))];
            var file = new MemoryStream();
            using (var write = new BinaryWriter(file, System.Text.Encoding.UTF8, leaveOpen: true))
            {
                write.Write((short)0);
                write.Write((short)1);   // an icon, not a pointer
                write.Write((short)Sizes.Length);
                int at = 6 + 16 * Sizes.Length;
                for (int i = 0; i < Sizes.Length; i++)
                {
                    write.Write((byte)Sizes[i]);
                    write.Write((byte)Sizes[i]);
                    write.Write((short)0);
                    write.Write((short)1);
                    write.Write((short)32);
                    write.Write(pictures[i].Length);
                    write.Write(at);
                    at += pictures[i].Length;
                }
                foreach (byte[] picture in pictures) write.Write(picture);
            }
            file.Position = 0;
            return new IconBitmapDecoder(file, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad).Frames[0];
        }

        private static byte[] Png(BitmapSource picture, int size)
        {
            // Scaled with the color weighted by how solid it is, or clear pixels would bleed into the edge.
            BitmapSource scaled = new FormatConvertedBitmap(picture, PixelFormats.Pbgra32, null, 0);
            double by = size / (double)Math.Max(picture.PixelWidth, picture.PixelHeight);
            if (by != 1) scaled = new TransformedBitmap(scaled, new ScaleTransform(by, by));
            var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(new FormatConvertedBitmap(scaled, PixelFormats.Bgra32, null, 0)) } };
            using var file = new MemoryStream();
            png.Save(file);
            return file.ToArray();
        }
    }
}
