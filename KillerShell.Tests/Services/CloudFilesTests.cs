using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What a file in a OneDrive folder is marked as, and that looking at one never downloads it.</summary>
public sealed class CloudFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(
        Path.Combine(Path.GetTempPath(), "ks-cloud-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    // The numbers are what Windows reported for each kind in a real synced folder.
    [Theory]
    [InlineData(0x401620, 0x39u, false, CloudState.OnlineOnly)]
    [InlineData(0x481620, 0x39u, false, CloudState.NotSynced)]      // asked for, and not here yet
    [InlineData(0x000420, 0x09u, false, CloudState.OnThisPc)]
    [InlineData(0x080420, 0x09u, false, CloudState.AlwaysKept)]
    [InlineData(0x000420, 0x01u, false, CloudState.NotSynced)]      // changed since it was last sent
    [InlineData(0x000020, 0x00u, false, CloudState.NotSynced)]      // never sent
    [InlineData(0x080410, 0x09u, true, CloudState.AlwaysKept)]
    [InlineData(0x000410, 0x09u, true, CloudState.None)]            // says nothing about what is inside it
    [InlineData(0x000010, 0x00u, true, CloudState.NotSynced)]
    public void EachKindOfFileGetsItsMark(int attributes, uint cloud, bool directory, CloudState expected)
        => Assert.Equal(expected, CloudFiles.StateOf((FileAttributes)attributes, cloud, directory));

    // Windows can hide the sync state. Only what the attributes prove is claimed then.
    [Theory]
    [InlineData(0x400020, CloudState.OnlineOnly)]
    [InlineData(0x080020, CloudState.AlwaysKept)]
    [InlineData(0x000020, CloudState.None)]
    public void AHiddenSyncStateIsNotGuessed(int attributes, CloudState expected)
        => Assert.Equal(expected, CloudFiles.StateOf((FileAttributes)attributes, null, directory: false));

    [Fact]
    public void AnOrdinaryFolderHasNoMarks()
    {
        File.WriteAllText(Path.Combine(_folder, "note.txt"), "hello");
        Assert.False(CloudFiles.IsSynced(_folder));
        Assert.Empty(CloudFiles.Read(_folder));
    }

    [Fact]
    public void TheMarkRedrawsTheRow()
    {
        var row = new SearchResult { FilePath = Path.Combine(_folder, "a.txt"), FileName = "a.txt" };
        var changed = new List<string?>();
        row.PropertyChanged += (_, e) => changed.Add(e.PropertyName);
        Assert.Equal("", row.CloudGlyph);

        row.Cloud = CloudState.OnlineOnly;
        Assert.NotEqual("", row.CloudGlyph);
        Assert.Contains(nameof(SearchResult.CloudGlyph), changed);
        Assert.Contains(nameof(SearchResult.CloudLabel), changed);
        Assert.Contains(nameof(SearchResult.IsOnlineOnly), changed);

        changed.Clear();
        row.Cloud = CloudState.OnlineOnly;
        Assert.Empty(changed);
    }

    [Fact]
    public void AnOnlinePictureIsNotOpenedForItsTileOrDetails()
    {
        string here = Picture("here.png"), online = Picture("online.png");
        File.SetAttributes(online, FileAttributes.Offline);

        // A picture that isn't there gets the icon every .png shares.
        var shared = IconCache.For(Path.Combine(_folder, "missing.png"), 64);
        Assert.NotSame(shared, IconCache.For(here, 64));
        Assert.Same(shared, IconCache.For(online, 64));
        Assert.Equal(40, FileDetailsMetadata.Read(here).PixelWidth);
        Assert.Equal(0, FileDetailsMetadata.Read(online).PixelWidth);
    }

    [Fact]
    public async Task SearchingInsideFilesSkipsAnOnlineFileAndSaysSo()
    {
        File.WriteAllText(Path.Combine(_folder, "here.txt"), "needle");
        string online = Path.Combine(_folder, "online.txt");
        File.WriteAllText(online, "needle");
        File.SetAttributes(online, FileAttributes.Offline);

        var engine = new SearchEngine();
        var found = new List<SearchResult>();
        engine.ResultsBatch += batch => { lock (found) found.AddRange(batch); };
        var group = new TermGroup();
        group.Terms.Clear();
        group.Terms.Add(new SearchTerm { Pattern = "needle", Mode = SearchTerm.SearchMode.Content });
        await engine.SearchAsync(_folder, [group], [], "", "", false, CancellationToken.None);

        Assert.Equal("here.txt", Assert.Single(found).FileName);
        Assert.Equal(1, engine.IncompletePaths);
    }

    private string Picture(string name)
    {
        string path = Path.Combine(_folder, name);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(40, 30, 96, 96, PixelFormats.Bgr24, null,
            Enumerable.Repeat((byte)120, 40 * 30 * 3).ToArray(), 40 * 3)));
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }
}
