using System;
using System.IO;
using System.Linq;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The parts of the Recycle Bin that decide something. Nothing here opens the real one (RecycleBinLiveTests.cs does, on a VM).</summary>
public sealed class RecycleBinTests : IDisposable
{
    private static readonly DateTime Noon = new(2026, 12, 12, 12, 0, 0, DateTimeKind.Utc);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "KillerShell-bin-" + Guid.NewGuid().ToString("N"));

    public RecycleBinTests() => Directory.CreateDirectory(_root);
    public void Dispose() => Directory.Delete(_root, recursive: true);

    private BinItem Item(string name, string id = @"C:\$Recycle.Bin\S-1\$RAAAAAA.txt", DateTime? deleted = null, string? folder = null)
        => new(id, name, folder ?? _root, deleted ?? Noon, 3, false);

    [Fact]
    public void AnItemGoesBackWhereItWasUnderItsFullName()
        => Assert.Equal(Path.Combine(_root, "plain.txt"), RecycleBin.PlaceFor(Item("plain.txt")));

    [Fact]
    public void AnItemNeverGoesBackOntoSomethingElse()
    {
        File.WriteAllText(Path.Combine(_root, "plain.txt"), "newer");
        Directory.CreateDirectory(Path.Combine(_root, "photos"));
        Assert.Equal(Path.Combine(_root, "plain (2).txt"), RecycleBin.PlaceFor(Item("plain.txt")));
        Assert.Equal(Path.Combine(_root, "photos (2)"), RecycleBin.PlaceFor(Item("photos")));
    }

    [Fact]
    public void UndoTakesTheNewestItemDeletedFromThatPathSinceTheDeleteBegan()
    {
        var older = Item("a.txt", "1", Noon.AddHours(-1));
        var first = Item("a.txt", "2", Noon.AddSeconds(1));
        var newest = Item("A.TXT", "3", Noon.AddSeconds(2));
        var other = Item("b.txt", "4", Noon.AddSeconds(3));
        BinItem[] bin = [older, first, newest, other];
        Assert.Same(newest, RecycleBin.Find(bin, Path.Combine(_root, "a.txt"), Noon));
        Assert.Null(RecycleBin.Find(bin, Path.Combine(_root, "a.txt"), Noon.AddMinutes(1)));
        Assert.Null(RecycleBin.Find(bin, Path.Combine(_root, "c.txt"), Noon));
    }

    [Fact]
    public void UndoLeavesTheSamePathDeletedAgainAfterTheStepEnded()
    {
        var ours = Item("a.txt", "1", Noon.AddSeconds(1));
        var later = Item("a.txt", "2", Noon.AddMinutes(5));   // deleted again in Explorer
        Assert.Same(ours, RecycleBin.Find([ours, later], Path.Combine(_root, "a.txt"), Noon, Noon.AddSeconds(2)));
        Assert.Null(RecycleBin.Find([later], Path.Combine(_root, "a.txt"), Noon, Noon.AddSeconds(2)));
    }

    /// <summary>The bin keeps whole seconds on some drives, so a delete can look a moment older than its own start.</summary>
    [Fact]
    public void AnItemStampedInTheSecondTheDeleteBeganCounts()
        => Assert.NotNull(RecycleBin.Find([Item("a.txt", deleted: Noon)], Path.Combine(_root, "a.txt"), Noon.AddMilliseconds(900)));

    /// <summary>Every file command looks for its file on disk first. A row of the bin must never lead one to the bin's own storage.</summary>
    [Fact]
    public void ARowOfTheBinIsNotAPathOnDisk()
    {
        string real = Path.Combine(_root, "$RAAAAAA.txt");
        File.WriteAllText(real, "x");
        var row = MainWindow.BinRows([Item("plain.txt", real)]).Single();
        Assert.Equal("plain.txt", row.FileName);
        Assert.Equal(_root, row.Directory);
        Assert.Equal(Noon.ToLocalTime(), row.Modified);
        Assert.Equal(".txt", Path.GetExtension(row.FilePath));
        Assert.False(File.Exists(row.FilePath) || Directory.Exists(row.FilePath));
        Assert.Equal(Path.Combine(_root, "plain.txt"), row.ShownPath);
        Assert.Equal(real, row.ArtPath);
        Assert.Null(Record.Exception(() => Path.GetDirectoryName(row.FilePath)));
    }

    [Fact]
    public void AnOrdinaryRowShowsItsOwnPath()
    {
        var row = new KillerShell.Models.SearchResult { FilePath = @"C:\a\b.txt" };
        Assert.Equal(@"C:\a\b.txt", row.ShownPath);
        Assert.Equal(@"C:\a\b.txt", row.ArtPath);
    }
}
