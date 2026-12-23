using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A tab's picture as its window's icon, at every size a Windows scaling asks for. Opens no window.</summary>
public sealed class WindowArtTests
{
    [Fact]
    public Task EveryKindOfTabHasASharpIcon() => RuntimeComponentProcess.Run(nameof(WindowArtScenario));
}

public static class WindowArtScenario
{
    // Small and large icons at 100, 125, 150, 175, 200, 250 and 300%.
    private static readonly int[] Needed = [16, 20, 24, 28, 32, 40, 48, 56, 64, 80, 96];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var tabs = new Dictionary<string, SearchTab>
            {
                ["folder"] = Folder(Path.GetTempPath()),
                ["home"] = Folder(home),
                ["gone"] = Folder(@"Q:\no\such\folder"),
                ["this pc"] = Folder(KillerShell.Shell.MainWindow.ThisPc),
                ["terminal"] = Shell('\uE756'),
                ["administrator's terminal"] = Shell('\uE7EF'),
                ["ended terminal"] = Shell('\uE711'),
                ["text"] = new SearchTab("setlist.txt") { Editor = new EditorControl("") },
                ["search"] = new SearchTab("invoice") { IsSearching = true },
            };
            var last = new Dictionary<string, ImageSource>();
            foreach (Theme theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                foreach (var (name, tab) in tabs.Select(pair => (pair.Key, pair.Value)))
                {
                    var icon = Assert.IsAssignableFrom<BitmapFrame>(WindowArt.Of(tab));
                    Assert.Same(icon, WindowArt.Of(tab));   // or Windows would be handed a new one all the time
                    if (last.TryGetValue(name, out var before)) Assert.False(ReferenceEquals(before, icon), name + " kept the other theme's icon.");
                    last[name] = icon;

                    var frames = icon.Decoder.Frames;
                    foreach (int size in Needed)
                    {
                        var frame = Assert.Single(frames, f => f.PixelWidth == size && f.PixelHeight == size);
                        double seen = Alpha(frame).Count(a => a > 40) / (double)(size * size);
                        Assert.True(seen > 0.15, $"The {name} icon at {size} in {theme} covers {seen:P0}.");
                    }
                }
                // Each kind has a picture of its own.
                Assert.Equal(tabs.Count - 1, tabs.Keys.Select(name => Convert.ToBase64String(Pixels(At(last[name], 32)))).Distinct().Count());   // a folder that is gone looks like one
            }

            // 98SE's pictures are drawn dot by dot, at 16 and at 32. Those come through untouched.
            Assert.Equal(Pixels((BitmapSource)IconCache.Art("folder_icon", 16)!), Pixels(At(last["folder"], 16)));
            var drawn = new CroppedBitmap(new FormatConvertedBitmap((BitmapSource)IconCache.Art("folder_icon", 32)!, PixelFormats.Bgra32, null, 0), new Int32Rect(0, 0, 160, 160));
            var dots = new byte[160 * 160 * 4];
            drawn.CopyPixels(dots, 160 * 4, 0);
            var large = Pixels(At(last["folder"], 32));
            for (int y = 0; y < 32; y++)
                for (int x = 0; x < 32; x++)
                    for (int c = 0; c < 4; c++)
                        Assert.Equal(dots[((y * 5 + 2) * 160 + x * 5 + 2) * 4 + c], large[(y * 32 + x) * 4 + c]);

            // A tab with nothing in it yet has no picture, and its window keeps the shell.
            Assert.Null(WindowArt.Of(new SearchTab("New tab")));
        }
        finally { app.Shutdown(); }
    }

    private static SearchTab Folder(string folder) => new("folder") { CurrentFolder = folder, IsBrowsing = true };

    private static SearchTab Shell(char glyph) => new("code") { Term = new TerminalControl(TerminalSkin.Default), TabGlyph = glyph.ToString() };

    private static BitmapFrame At(ImageSource icon, int size) => ((BitmapFrame)icon).Decoder.Frames.Single(f => f.PixelWidth == size);

    private static byte[] Pixels(BitmapSource picture)
    {
        var straight = new FormatConvertedBitmap(picture, PixelFormats.Bgra32, null, 0);
        var bytes = new byte[straight.PixelWidth * straight.PixelHeight * 4];
        straight.CopyPixels(bytes, straight.PixelWidth * 4, 0);
        for (int i = 0; i < bytes.Length; i += 4) if (bytes[i + 3] == 0) bytes[i] = bytes[i + 1] = bytes[i + 2] = 0;   // unseen
        return bytes;
    }

    private static IEnumerable<byte> Alpha(BitmapSource picture) => Pixels(picture).Where((_, i) => i % 4 == 3);
}
