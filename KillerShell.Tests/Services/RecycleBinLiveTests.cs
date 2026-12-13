using System;
using System.IO;
using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>
/// Windows' own Recycle Bin, with files this test makes. Category=Window keeps it out of local runs, and it refuses the
/// development machine as well. It never empties the bin, because anything else in there isn't its own.
/// </summary>
[Trait("Category", "Window")]
public sealed class RecycleBinLiveTests
{
    [Fact]
    public void ItemsComeBackWhereTheyWereAndGoForGood()
    {
        Assert.NotEqual("SHREDDER", Environment.MachineName.ToUpperInvariant());
        string root = Path.Combine(Path.GetTempPath(), "KillerShell-live-bin-" + Guid.NewGuid().ToString("N"));
        string plain = Path.Combine(root, "plain.txt"), taken = Path.Combine(root, "taken.txt"), doomed = Path.Combine(root, "doomed.txt");
        string folder = Path.Combine(root, "folder.v1"), lost = Path.Combine(root, "gone", "lost.txt");
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Path.GetDirectoryName(lost)!);
        foreach (string file in new[] { plain, taken, doomed, lost, Path.Combine(folder, "inside.txt") }) File.WriteAllText(file, "old");
        var bin = new RecycleBin();
        BinItem? In(string path) => RecycleBin.Find(bin.List(), path, _began);
        try
        {
            Assert.Empty(FileOps.Recycle([plain, taken, doomed, folder, lost], silent: true).Failed);
            Assert.False(File.Exists(plain) || Directory.Exists(folder));
            Directory.Delete(Path.GetDirectoryName(lost)!);
            File.WriteAllText(taken, "newer");

            BinItem[] items = [.. new[] { plain, taken, folder, lost }.Select(path => Assert.IsType<BinItem>(In(path)))];
            Assert.Equal(3, items[0].Size);
            Assert.True(items[2].IsDirectory);
            var back = bin.Restore(items);
            Assert.Empty(back.Failed);
            Assert.Equal(4, back.Succeeded);
            Assert.Equal("old", File.ReadAllText(plain));
            Assert.Equal("old", File.ReadAllText(Path.Combine(folder, "inside.txt")));
            Assert.Equal("old", File.ReadAllText(lost));
            Assert.Equal("newer", File.ReadAllText(taken));
            Assert.Equal("old", File.ReadAllText(Path.Combine(root, "taken (2).txt")));
            Assert.Contains(Path.Combine(root, "taken (2).txt"), back.SucceededTargets);

            var last = Assert.IsType<BinItem>(In(doomed));
            Assert.Empty(bin.Delete([last]).Failed);
            Assert.Null(In(doomed));
            Assert.Single(bin.Restore([last]).Failed);
        }
        finally
        {
            var mine = bin.List().Where(item => item.Folder.StartsWith(root, StringComparison.OrdinalIgnoreCase)).ToList();
            if (mine.Count > 0) bin.Delete(mine);
            if (Directory.Exists(root)) Directory.Delete(root, recursive: true);
        }
    }

    private readonly DateTime _began = DateTime.UtcNow;
}
