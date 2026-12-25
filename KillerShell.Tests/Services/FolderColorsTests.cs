using System;
using System.IO;
using System.Linq;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class FolderColorsTests
{
    [Theory]
    [InlineData(null, "Black")]
    [InlineData("", "Black")]
    [InlineData("Plaid", "Black")]
    [InlineData("blue", "Blue")]
    [InlineData("Magenta", "Magenta")]
    public void ASavedColorIsReadAndAnythingElseIsBlack(string? saved, string color)
        => Assert.Equal(color, FolderColors.Read(saved));

    [Theory]
    [InlineData("folder_icon", "Black", "folder_icon")]
    [InlineData("folder_icon", "Red", "red_folder_icon")]
    [InlineData("recents_icon", "Teal", "teal_recents_icon")]
    [InlineData("text_document_icon", "Black", "text_document_icon")]
    [InlineData("script_document_icon", "Purple", "purple_script_document_icon")]
    [InlineData("drive_icon", "Red", "drive_icon")]
    [InlineData("my_pc_icon", "Red", "my_pc_icon")]
    [InlineData("text_editor_icon", "Red", "red_text_editor_icon")]
    [InlineData("open_folder_icon", "Blue", "blue_open_folder_icon")]
    [InlineData("bin_full_icon", "Green", "green_bin_full_icon")]
    [InlineData("archive_document_icon", "Yellow", "yellow_archive_document_icon")]
    public void OnlyFoldersAndFilesTakeAColor(string icon, string color, string file)
        => Assert.Equal(file, FolderColors.FileOf(icon, color));

    /// <summary>A missing file would quietly show black, so every one is looked for, and its front is compared with the dot that picks it.</summary>
    [Fact]
    public void EveryColorHasEveryFolderAndFileInTheColorItsDotShows()
    {
        string icons = Path.Combine(Root(), "Resources", "icons");
        Assert.Equal((9, 52), (FolderColors.All.Length, FolderColors.Icons.Count));
        foreach (var (color, top, bottom) in FolderColors.All)
            foreach (string icon in FolderColors.Icons)
            {
                string file = FolderColors.FileOf(icon, color);
                var picture = Read(icons, file, 512);
                foreach (int size in new[] { 16, 20, 24, 30, 32, 36, 40, 48 }) Read(icons, "small/" + file + "_" + size, size);
                // High and low on it, clear of the drips, the outline and what is drawn on it.
                if (icon == "folder_icon")
                {
                    Near(top, picture, 160, 109, file);
                    Near(bottom, picture, 320, 397, file);
                }
                else if (icon.EndsWith("_document_icon", StringComparison.Ordinal))
                {
                    Near(top, picture, 154, 90, file);
                    Near(bottom, picture, 342, 442, file);
                }
            }
        // And nothing lies there that no color asks for.
        var asked = FolderColors.All.SelectMany(color => FolderColors.Icons.Select(icon => FolderColors.FileOf(icon, color.Name)));
        string[] names = [.. FolderColors.All.Select(color => color.Name.ToLowerInvariant() + "_")];
        Assert.Empty(Directory.GetFiles(icons, "*.png").Select(Path.GetFileNameWithoutExtension).Where(file => names.Any(name => file.StartsWith(name, StringComparison.Ordinal))).Except(asked));
    }

    private static BitmapSource Read(string icons, string file, int size)
    {
        var picture = new FormatConvertedBitmap(new BitmapImage(new Uri(Path.Combine(icons, file + ".png"))), PixelFormats.Bgra32, null, 0);
        Assert.Equal((file, size, size), (file, picture.PixelWidth, picture.PixelHeight));
        return picture;
    }

    private static void Near(string wanted, BitmapSource picture, int x, int y, string file)
    {
        var bytes = new byte[4];
        picture.CopyPixels(new System.Windows.Int32Rect(x, y, 1, 1), bytes, 4, 0);
        var color = (Color)ColorConverter.ConvertFromString(wanted);
        int off = new[] { bytes[2] - color.R, bytes[1] - color.G, bytes[0] - color.B }.Max(Math.Abs);
        Assert.True(off <= 12, $"{file} is {bytes[2]},{bytes[1]},{bytes[0]} at {x},{y}, and its dot is {wanted}.");
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "MainWindow.xaml"))) dir = dir.Parent;
        return dir!.FullName;
    }
}
