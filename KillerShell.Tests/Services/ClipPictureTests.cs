using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// Pictures and lists of files as the clipboard has them, byte for byte. Any program can put anything there, so a damaged one
// must come back as nothing and never as an error.
public sealed class ClipPictureTests
{
    private const int Red = 0xFF0000, Green = 0x00FF00, Blue = 0x0000FF, White = 0xFFFFFF;

    /// <summary>A bitmap as the clipboard has it: the header, whatever stands between, and the rows, the lowest first.</summary>
    private static byte[] Dib(int width, int height, short bits, byte[] pixels, int packed = 0, byte[]? between = null, int colors = 0)
    {
        using var memory = new MemoryStream();
        using var writer = new BinaryWriter(memory);
        foreach (int part in new[] { 40, width, height }) writer.Write(part);
        writer.Write((short)1);
        writer.Write(bits);
        foreach (int part in new[] { packed, 0, 0, 0, colors, 0 }) writer.Write(part);
        writer.Write(between ?? []);
        writer.Write(pixels);
        writer.Flush();
        return memory.ToArray();
    }

    private static byte[] Ints(params uint[] values) => [.. values.SelectMany(BitConverter.GetBytes)];

    private static BitmapSource Open(byte[] png)
        => new PngBitmapDecoder(new MemoryStream(png), BitmapCreateOptions.None, BitmapCacheOption.OnLoad).Frames[0];

    /// <summary>The colors from the top left, and how opaque they are.</summary>
    private static (int[] Colors, byte[] Alpha) Pixels(BitmapSource picture)
    {
        var pixels = new uint[picture.PixelWidth * picture.PixelHeight];
        new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, 4 * picture.PixelWidth, 0);
        return ([.. pixels.Select(pixel => (int)(pixel & 0xFFFFFF))], [.. pixels.Select(pixel => (byte)(pixel >> 24))]);
    }

    internal static byte[] Png(int width, int height, Func<int, int, uint> color)
    {
        var pixels = new uint[width * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++) pixels[y * width + x] = color(x, y);
        var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgra32, null, pixels, 4 * width)) } };
        using var memory = new MemoryStream();
        encoder.Save(memory);
        return memory.ToArray();
    }

    // ── From a bitmap ───────────────────────────────────────────────────────────────────────────

    public static TheoryData<string, byte[]> TwoByTwo => new()
    {
        // Red and green over blue and white. Each row fills up to four bytes.
        { "24 bits", Dib(2, 2, 24, [255, 0, 0, 255, 255, 255, 0, 0, 0, 0, 255, 0, 255, 0, 0, 0]) },
        // The fourth byte means nothing here, and most programs leave it zero. Taken for how opaque it is, nothing would show.
        { "32 bits", Dib(2, 2, 32, Ints(0x0000FF, 0xFFFFFF, 0xFF0000, 0x00FF00)) },
        // As Windows makes it from a program's own kind of bitmap.
        { "32 bits with masks", Dib(2, 2, 32, Ints(0x0000FF, 0xFFFFFF, 0xFF0000, 0x00FF00), packed: 3, between: Ints(0xFF0000, 0x00FF00, 0x0000FF)) },
        { "8 bits with colors", Dib(2, 2, 8, [2, 3, 0, 0, 0, 1, 0, 0], between: Ints(0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF), colors: 4) },
        { "from the top", Dib(2, -2, 32, Ints(0xFF0000, 0x00FF00, 0x0000FF, 0xFFFFFF)) },
        { "with more behind it", [.. Dib(2, 2, 32, Ints(0x0000FF, 0xFFFFFF, 0xFF0000, 0x00FF00)), 1, 2, 3] },
    };

    [Theory]
    [MemberData(nameof(TwoByTwo))]
    public void ABitmapKeepsItsColors(string kind, byte[] dib)
    {
        var picture = Open(ClipPicture.FromDib(dib) ?? throw new InvalidOperationException(kind));
        Assert.Equal((2, 2), (picture.PixelWidth, picture.PixelHeight));
        var (colors, alpha) = Pixels(picture);
        Assert.Equal([Red, Green, Blue, White], colors);
        Assert.All(alpha, one => Assert.Equal(255, one));
    }

    public static TheoryData<string, byte[]> Damaged => new()
    {
        { "nothing", [] },
        { "half a header", [40, 0, 0, 0, 2, 0, 0, 0] },
        { "no width", Dib(0, 2, 32, new byte[16]) },
        { "a width below zero", Dib(-2, 2, 32, new byte[16]) },
        { "no height", Dib(2, 0, 32, new byte[16]) },
        { "the lowest height there is", Dib(2, int.MinValue, 32, new byte[16]) },
        { "less than it says", Dib(2, 2, 32, new byte[15]) },
        { "more than there is anywhere", Dib(60000, 60000, 32, new byte[16]) },
        { "bits nobody has", Dib(2, 2, 13, new byte[16]) },
        { "more colors than there are", Dib(2, 2, 8, new byte[8], colors: int.MaxValue) },
        { "colors below zero", Dib(2, 2, 8, new byte[8], colors: -4) },
        { "a header of any length", [.. BitConverter.GetBytes(int.MaxValue), .. new byte[60]] },
    };

    [Theory]
    [MemberData(nameof(Damaged))]
    public void ADamagedBitmapIsNoPicture(string kind, byte[] dib) => Assert.True(ClipPicture.FromDib(dib) == null, kind);

    // ── A program's own PNG ─────────────────────────────────────────────────────────────────────

    [Fact]
    public void APngEndsWhereItEnds()
    {
        byte[] png = Png(3, 2, (_, _) => 0xFF336699);
        Assert.Equal(png, ClipPicture.Whole([.. png, 0, 0, 7, 9]));   // Windows hands out more memory than was asked for
        Assert.Equal(png, ClipPicture.Whole(png));
        Assert.Null(ClipPicture.Whole([.. png.Take(png.Length - 5)]));
        Assert.Null(ClipPicture.Whole([.. png.Take(20)]));
        Assert.Null(ClipPicture.Whole([.. Encoding.ASCII.GetBytes("GIF89a"), .. png]));
        Assert.Null(ClipPicture.Whole([]));
        byte[] endless = [.. png];
        endless[8] = 0x7F;   // its first part says that it is two billion bytes long
        Assert.Null(ClipPicture.Whole(endless));
    }

    // ── How it shows in the list ────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(1920, 1080, 228, 128)]
    [InlineData(1000, 100, 320, 32)]
    [InlineData(200, 2000, 13, 128)]
    [InlineData(100, 50, 100, 50)]      // a small one isn't blown up
    [InlineData(1, 1, 1, 1)]
    [InlineData(4000, 2, 320, 1)]
    public void ThePreviewFitsItsPlace(int width, int height, int previewWidth, int previewHeight)
    {
        var look = ClipPicture.Look(Png(width, height, (_, _) => 0xFF336699))!;
        Assert.Equal((width, height), (look.Width, look.Height));
        var preview = ClipPicture.Open(look.Preview)!;
        Assert.InRange(preview.PixelWidth, previewWidth - 1, previewWidth + 1);
        Assert.InRange(preview.PixelHeight, previewHeight - 1, previewHeight + 1);
        Assert.True(preview.IsFrozen);
        Assert.InRange(preview.Width, preview.PixelWidth - 0.5, preview.PixelWidth + 0.5);   // whatever the picture says about its print size
    }

    [Fact]
    public void WhatIsSeeThroughShowsOnWhite()
    {
        var look = ClipPicture.Look(Png(64, 32, (x, _) => x < 32 ? 0x00000000u : 0xFF000000u))!;
        var (colors, _) = Pixels(ClipPicture.Open(look.Preview)!);
        Assert.InRange(colors[0] & 0xFF, 250, 255);
        Assert.InRange(colors[63] & 0xFF, 0, 5);
    }

    [Fact]
    public void ADamagedPngHasNoLook()
    {
        byte[] png = Png(300, 200, (x, y) => 0xFF000000u + (uint)(x * 7919 + y * 104729));
        for (int i = 60; i < png.Length - 20; i++) png[i] = 0x55;
        Assert.Null(ClipPicture.Look(png));
        Assert.Null(ClipPicture.Look([1, 2, 3]));
        Assert.Null(ClipPicture.Open([1, 2, 3]));
        // A few bytes can say that they are a picture of gigabytes. The header alone rules that out.
        byte[] bomb = Png(1, 1, (_, _) => 0xFFFFFFFF);
        bomb[16] = bomb[20] = 0;
        bomb[17] = bomb[21] = 1;   // 65,537 wide and high
        Assert.Null(ClipPicture.Look(bomb));
        Assert.Null(ClipPicture.ToDib(bomb));
    }

    // ── Back to a bitmap ────────────────────────────────────────────────────────────────────────

    [Fact]
    public void EveryProgramGetsAPlainBitmap()
    {
        // Red, half see-through black, nothing at all.
        byte[] dib = ClipPicture.ToDib(Png(3, 2, (x, y) => y == 1 ? 0xFF0000FF : x switch { 0 => 0xFFFF0000, 1 => 0x80000000, _ => 0x00000000 }))!;
        Assert.Equal([40, 3, 2], [BitConverter.ToInt32(dib, 0), BitConverter.ToInt32(dib, 4), BitConverter.ToInt32(dib, 8)]);
        Assert.Equal((1, 32, 0), (BitConverter.ToInt16(dib, 12), BitConverter.ToInt16(dib, 14), BitConverter.ToInt32(dib, 16)));
        Assert.Equal(40 + 3 * 2 * 4, dib.Length);
        // The lowest row first, and what was see-through is on white.
        Assert.Equal([255, 0, 0, 255], dib.Skip(40).Take(4));
        Assert.Equal([0, 0, 255, 255], dib.Skip(52).Take(4));
        Assert.All(dib.Skip(56).Take(3), one => Assert.InRange(one, 126, 128));
        Assert.Equal([255, 255, 255, 255], dib.Skip(60).Take(4));
        Assert.Null(ClipPicture.ToDib([1, 2, 3]));
    }

    [Fact]
    public void ThereAndBackIsTheSamePicture()
    {
        byte[] png = Png(7, 5, (x, y) => 0xFF000000u | (uint)(x * 30 << 16 | y * 50 << 8 | x * y));
        Assert.Equal(Pixels(Open(png)).Colors, Pixels(Open(ClipPicture.FromDib(ClipPicture.ToDib(png)!)!)).Colors);
    }

    // ── Files ───────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void FilesAreReadAsWindowsWritesThem()
    {
        byte[] head = [20, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0];
        byte[] wide = [.. head, 1, 0, 0, 0, .. Encoding.Unicode.GetBytes("C:\\a b.txt\0\\\\srv\\share\\\u00FC.pdf\0\0")];
        Assert.Equal([@"C:\a b.txt", "\\\\srv\\share\\\u00FC.pdf"], ClipDrop.Paths(wide));
        Assert.Equal(["C:\\a b.txt", "\\\\srv\\share\\\u00FC.pdf"], ClipDrop.Paths([.. wide, 65, 0, 66, 0]));   // what is behind it is anything
        byte[] narrow = [.. head, 0, 0, 0, 0, .. Encoding.ASCII.GetBytes("C:\\old.txt\0D:\\two.txt\0\0")];
        Assert.Equal([@"C:\old.txt", @"D:\two.txt"], ClipDrop.Paths(narrow));
    }

    [Fact]
    public void FilesAreWrittenAsWindowsReadsThem()
    {
        byte[] drop = ClipDrop.Of(["C:\\a.txt", "D:\\\u00E9"]);
        Assert.Equal((20, 1), (BitConverter.ToInt32(drop, 0), BitConverter.ToInt32(drop, 16)));
        Assert.Equal("C:\\a.txt\0D:\\\u00E9\0\0", Encoding.Unicode.GetString(drop, 20, drop.Length - 20));
        Assert.Equal(["C:\\a.txt", "D:\\\u00E9"], ClipDrop.Paths(drop));
    }

    [Fact]
    public void ADamagedListHasNoFiles()
    {
        Assert.Empty(ClipDrop.Paths([]));
        Assert.Empty(ClipDrop.Paths(new byte[19]));
        Assert.Empty(ClipDrop.Paths([.. BitConverter.GetBytes(int.MaxValue), .. new byte[12], 1, 0, 0, 0, 65, 0]));
        Assert.Empty(ClipDrop.Paths([.. BitConverter.GetBytes(-1), .. new byte[12], 1, 0, 0, 0, 65, 0]));
        Assert.Empty(ClipDrop.Paths([20, .. new byte[15], 1, 0, 0, 0, 0, 0]));
        Assert.Equal(["C:\\a"], ClipDrop.Paths([20, .. new byte[15], 1, 0, 0, 0, .. Encoding.Unicode.GetBytes("C:\\a")]));   // no end
        // A line break can't be in a name, and one here would become two files in the history.
        Assert.Equal(["C:\\a"], ClipDrop.Paths([20, .. new byte[15], 1, 0, 0, 0, .. Encoding.Unicode.GetBytes("C:\\b\nC:\\c\0C:\\d|e\0C:\\a\0\0")]));
    }
}
