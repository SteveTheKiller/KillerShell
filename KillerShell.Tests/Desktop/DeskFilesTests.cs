using System;
using System.IO;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What is on the desktop: the user's folder and the one everyone shares, as one list.</summary>
public sealed class DeskFilesTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "ks-desk-" + Guid.NewGuid().ToString("N"));
    private readonly string _mine, _shared;

    public DeskFilesTests()
    {
        _mine = Directory.CreateDirectory(Path.Combine(_root, "Mine")).FullName;
        _shared = Directory.CreateDirectory(Path.Combine(_root, "Shared")).FullName;
    }

    public void Dispose() => Directory.Delete(_root, true);

    private string Put(string folder, string name, string text = "")
    {
        string path = Path.Combine(folder, name);
        File.WriteAllText(path, text);
        return path;
    }

    private DeskItem[] List() => [.. DeskFiles.List(_mine, _shared, [])];

    [Fact]
    public void BothFoldersAreShownAndTheSameNameInEachIsTwoIcons()
    {
        Put(_mine, "Notes.txt");
        Put(_shared, "Notes.txt");
        Directory.CreateDirectory(Path.Combine(_mine, "Work"));
        var items = List();
        Assert.Equal(3, items.Length);
        Assert.Equal(3, items.Select(i => i.Key).Distinct().Count());
        Assert.True(items.Single(i => i.Name == "Work").IsDirectory);
    }

    [Fact]
    public void WindowsOwnFilesAndHiddenOnesStayOut()
    {
        File.SetAttributes(Put(_mine, "desktop.ini"), FileAttributes.Hidden | FileAttributes.System);
        File.SetAttributes(Put(_mine, "secret.txt"), FileAttributes.Hidden);
        Put(_mine, "seen.txt");
        Assert.Equal(["seen.txt"], List().Select(i => i.Name));
    }

    [Theory]
    [InlineData("Paint.lnk", "Paint")]
    [InlineData("Site.url", "Site")]
    [InlineData("Report.final.docx", "Report.final.docx")]
    public void AShortcutIsShownWithoutItsEnding(string file, string label)
    {
        Put(_mine, file);
        Assert.Equal(label, Assert.Single(List()).Name);
    }

    [Fact]
    public void AFolderThatIsNotThereIsAnEmptyOne()
    {
        Put(_mine, "a.txt");
        Assert.Single(DeskFiles.List(_mine, Path.Combine(_root, "Missing"), []));
    }

    [Fact]
    public void TheSharedFolderBeingTheSameOneIsNotListedTwice()
    {
        Put(_mine, "a.txt");
        Assert.Single(DeskFiles.List(_mine, _mine + "\\", []));
    }

    [Fact]
    public void FoldersComeFirstAndNamesSortTheWayExplorerSortsThem()
    {
        foreach (string name in new[] { "file10.txt", "file2.txt", "Alpha.txt" }) Put(_mine, name);
        Directory.CreateDirectory(Path.Combine(_mine, "zebra"));
        Assert.Equal(["zebra", "Alpha.txt", "file2.txt", "file10.txt"], DeskFiles.Sort(List(), DeskSort.Name).Select(i => i.Name));
    }

    [Fact]
    public void TheOtherOrdersPutTheBiggestNewestAndSameKindTogether()
    {
        File.SetLastWriteTimeUtc(Put(_mine, "old.log", "123456"), new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(Put(_mine, "new.bat", "1"), new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        File.SetLastWriteTimeUtc(Put(_mine, "mid.log", "123"), new DateTime(2023, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        Assert.Equal(["old.log", "mid.log", "new.bat"], DeskFiles.Sort(List(), DeskSort.Size).Select(i => i.Name));
        Assert.Equal(["new.bat", "mid.log", "old.log"], DeskFiles.Sort(List(), DeskSort.Date).Select(i => i.Name));
        Assert.Equal(["new.bat", "mid.log", "old.log"], DeskFiles.Sort(List(), DeskSort.Type).Select(i => i.Name));
    }

    [Fact]
    public void APathIsKnownByTheKeyItIsListedUnder()
    {
        string mine = Put(_mine, "a.txt"), shared = Put(_shared, "b.txt");
        var items = DeskFiles.List(_mine, _shared, []);
        Assert.All(new[] { mine, shared }, path => Assert.Equal(items.Single(i => i.Path == path).Key, DeskFiles.KeyOf(path, _mine, _shared)));
        Assert.Null(DeskFiles.KeyOf(Path.Combine(_root, "elsewhere.txt"), _mine, _shared));
    }

    [Fact]
    public void PlacesComeBeforeEverything()
    {
        Put(_mine, "a.txt");
        var items = DeskFiles.List(_mine, _shared, [DeskPlace.RecycleBin, DeskPlace.ThisPc]).ToList();
        Assert.Equal([DeskPlace.ThisPc, DeskPlace.RecycleBin, DeskPlace.None], DeskFiles.Sort(items, DeskSort.Size).Select(i => i.Place));
    }
}
