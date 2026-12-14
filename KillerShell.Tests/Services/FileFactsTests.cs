using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What the dimensions, duration, artist and date taken columns say about a file.</summary>
public sealed class FileFactsTests : IDisposable
{
    private readonly string _folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-facts-" + Guid.NewGuid().ToString("N"))).FullName;

    public void Dispose() => Directory.Delete(_folder, true);

    [Fact]
    public void APhotoHasItsDimensionsAndTheDateItWasTaken()
    {
        var facts = FileFacts.Read(Photo("a.jpg", orientation: 1));
        Assert.Equal((64, 48), (facts.Width, facts.Height));
        Assert.Equal(new DateTime(2024, 5, 6, 7, 8, 9), facts.Taken);
        Assert.Equal(TimeSpan.Zero, facts.Duration);
        Assert.Empty(facts.Artist);
    }

    [Fact]
    public void APhotoTakenSidewaysHasTheDimensionsItIsShownWith()
    {
        var facts = FileFacts.Read(Photo("a.jpg", orientation: 6));
        Assert.Equal((48, 64), (facts.Width, facts.Height));
    }

    [Fact]
    public void ASongHasItsArtistAndDuration()
    {
        var facts = FileFacts.Read(Song("a.mp3", "The Test Tones"));
        Assert.Equal("The Test Tones", facts.Artist);
        Assert.InRange(facts.Duration.TotalSeconds, 4, 7);
        Assert.Equal(0, facts.Width);
    }

    [Fact]
    public void AFileWithNothingToSayIsNotAnError()
    {
        string broken = Path.Combine(_folder, "broken.jpg");
        File.WriteAllText(broken, "not a picture");
        foreach (string path in new[] { broken, Path.Combine(_folder, "gone.mp4") })
        {
            var facts = FileFacts.Read(path);
            Assert.Equal(0, facts.Width);
            Assert.Equal(default, facts.Taken);
            Assert.Empty(facts.Artist);
        }
        using var exclusive = new FileStream(broken, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
    }

    [Theory]
    [InlineData(@"C:\a\photo.jpg", false, true)]
    [InlineData(@"C:\a\song.MP3", false, true)]
    [InlineData(@"C:\a\film.mp4", false, true)]
    [InlineData(@"C:\a\notes.txt", false, false)]
    [InlineData(@"C:\a\LICENSE", false, false)]
    [InlineData(@"C:\a\photo.jpg", true, false)]          // a folder with a picture's name
    [InlineData(@"C:\a\photos.zip?photo.jpg", false, false)]   // inside an archive (ArchiveProvider.ArchiveSep)
    public void OnlyPicturesSongsAndVideosAreRead(string path, bool folder, bool wanted)
        => Assert.Equal(wanted, FileFacts.Wanted(new SearchResult { FilePath = path, IsDirectory = folder }));

    [Fact]
    public void AnOnlineOnlyFileIsNeverRead()
        => Assert.False(FileFacts.Wanted(new SearchResult { FilePath = @"C:\a\photo.jpg", Cloud = CloudState.OnlineOnly }));

    [Fact]
    public void TheAnswerSurvivesTheTripBetweenTheTwoProcesses()
    {
        var sent = new FileFacts { Width = 1920, Height = 1080, Duration = TimeSpan.FromSeconds(3725), Artist = "Ünïcode; Two", Taken = new DateTime(2024, 5, 6, 7, 8, 9) };
        using var pipe = new MemoryStream();
        sent.Write(new BinaryWriter(pipe));
        pipe.Position = 0;
        Assert.True(FileFacts.TryRead(new BinaryReader(pipe), out var got));
        Assert.Equal((1920, 1080, sent.Duration, sent.Artist, sent.Taken), (got!.Width, got.Height, got.Duration, got.Artist, got.Taken));
    }

    [Fact]
    public void TheHelperProcessAnswersAndTheAnswerIsRememberedUntilTheFileChanges()
    {
        string file = Photo("a.jpg", orientation: 1);
        using var queue = new FileFactsQueue();
        using var answered = new ManualResetEventSlim();
        FileFacts? facts = null;
        queue.Load(file, 0, result => { facts = result; answered.Set(); });
        Assert.True(answered.Wait(40000), "no answer at all");
        Assert.Equal(64, facts!.Width);

        var info = new FileInfo(file);
        var row = new SearchResult { FilePath = file, SizeBytes = info.Length, Modified = info.LastWriteTime };
        Assert.Equal(64, queue.Known(row)!.Width);
        row.Modified = row.Modified.AddSeconds(1);
        Assert.Null(queue.Known(row));
    }

    [Fact]
    public void ARowShowsAndSortsByWhatWasRead()
    {
        var row = new SearchResult { FilePath = @"C:\a\film.mp4" };
        Assert.Empty(row.DimensionsLabel);
        Assert.Empty(row.DurationLabel);
        Assert.Empty(row.DateTakenLabel);
        Assert.Equal(GroupKeys.Unspecified, row.DateTakenGroup);
        row.Facts = new FileFacts { Width = 1920, Height = 1080, Duration = TimeSpan.FromSeconds(3725), Artist = "A", Taken = DateTime.Today };
        Assert.Equal("1920 × 1080", row.DimensionsLabel);
        Assert.Equal(1920L * 1080, row.PixelCount);
        Assert.Equal("01:02:05", row.DurationLabel);
        Assert.Equal("A", row.Artist);
        Assert.Equal(DateGroups.Today, row.DateTakenGroup);
    }

    [Fact]
    public void ADownloadIsReadAgainWhenItGetsItsRealNameAndASyncedFileWhenItArrives()
    {
        var row = new SearchResult { FilePath = @"C:\a\photo.jpg.part", Facts = FileFacts.None };
        int asked = 0;
        row.PropertyChanged += (_, e) => { if (e.PropertyName == nameof(SearchResult.FactsUnread) && row.FactsUnread) asked++; };
        row.ApplyRename(@"C:\a\photo.jpg", "photo.jpg");
        Assert.True(row.FactsUnread);
        Assert.Equal(1, asked);

        row.Cloud = CloudState.OnlineOnly;
        row.Facts = FileFacts.None;
        row.Cloud = CloudState.OnThisPc;
        Assert.True(row.FactsUnread);
        Assert.Equal(2, asked);

        row.Facts = new FileFacts { Width = 4, Height = 3 };
        row.ApplyRename(@"C:\a\trip.jpg", "trip.jpg");   // the same picture under another name
        Assert.False(row.FactsUnread);
    }

    private string Photo(string name, ushort orientation) => Media.Photo(Path.Combine(_folder, name), orientation);

    private string Song(string name, string artist) => Media.Song(Path.Combine(_folder, name), artist);
}

/// <summary>Small files a real reader accepts.</summary>
internal static class Media
{
    internal static string Photo(string path, ushort orientation = 1, int width = 64, int height = 48)
    {
        var metadata = new BitmapMetadata("jpg");
        metadata.SetQuery("/app1/ifd/{ushort=274}", orientation);
        metadata.SetQuery("/app1/ifd/exif/{ushort=36867}", "2024:05:06 07:08:09");
        var encoder = new JpegBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(BitmapSource.Create(width, height, 96, 96, PixelFormats.Bgr24, null, new byte[width * height * 3], width * 3), null, metadata, null));
        using var output = File.Create(path);
        encoder.Save(output);
        return path;
    }

    /// <summary>An ID3 tag with an artist and five seconds of silent MPEG frames.</summary>
    internal static string Song(string path, string artist)
    {
        byte[] text = [0, .. Encoding.ASCII.GetBytes(artist)];
        byte[] frame = [.. Encoding.ASCII.GetBytes("TPE1"), 0, 0, 0, (byte)text.Length, 0, 0, .. text];
        byte[] tag = [.. Encoding.ASCII.GetBytes("ID3"), 3, 0, 0, 0, 0, 0, (byte)frame.Length, .. frame];
        byte[] silent = [0xFF, 0xFB, 0x90, 0x00, .. new byte[413]];   // 128 kbps at 44.1 kHz, 26 ms each
        File.WriteAllBytes(path, [.. tag, .. Enumerable.Repeat(silent, 192).SelectMany(one => one)]);
        return path;
    }
}
