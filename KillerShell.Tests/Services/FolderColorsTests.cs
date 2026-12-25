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
    public void OnlyFoldersAndFilesTakeAColor(string icon, string color, string name)
        => Assert.Equal(name, FolderColors.FileOf(icon, color));
}
