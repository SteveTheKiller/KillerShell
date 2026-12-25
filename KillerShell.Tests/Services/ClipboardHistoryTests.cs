using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// What the clipboard history keeps, for how long, and what is on disk. Each test has a folder, a clock and settings of its
// own. The account's real history and settings are never touched.
public sealed class ClipboardHistoryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "clip-" + Guid.NewGuid().ToString("N"));
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> _settings = new();
    private DateTime _now = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private bool _allowed = true;

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private ClipSettings Settings => new(name => _settings.TryGetValue(name, out var value) ? value : null, () => _allowed);

    private ClipboardHistory Open(ClipLimits? limits = null, Action<Action>? later = null)
    {
        var history = new ClipboardHistory(_folder, Settings, () => _now, limits, later ?? (work => work()));
        history.Sweep();
        return history;
    }

    private string[] Files => Directory.Exists(_folder) ? Directory.GetFiles(_folder) : [];

    private static string[] Texts(ClipboardHistory history) => [.. history.Entries.Select(entry => entry.Start)];

    private void Copy(ClipboardHistory history, params string[] texts)
    {
        foreach (string text in texts)
        {
            _now += TimeSpan.FromSeconds(1);
            Assert.NotNull(history.Add(new ClipContent(text)));
        }
    }

    // ── What comes back ─────────────────────────────────────────────────────────────────────────

    [Fact]
    public void WhatWasCopiedIsThereAgainAfterARestart()
    {
        string text = "Grüße\r\nمرحبا\t\U0001F41A " + new string('x', 5000);
        byte[] rich = Encoding.ASCII.GetBytes(@"{\rtf1 hello}"), html = Encoding.UTF8.GetBytes("Version:0.9\r\n<b>é</b>");
        var before = Open();
        Copy(before, "first");
        _now += TimeSpan.FromMinutes(1);
        Assert.NotNull(before.Add(new ClipContent(text, rich, html)));

        var after = Open();
        Assert.Equal(["first"], Texts(after).Skip(1));
        var entry = after.Entries[0];
        Assert.Equal((text.Length, true, false, _now), (entry.Length, entry.Formatted, entry.Pinned, entry.Time));
        Assert.Equal(text.Substring(0, ClipEntry.StartLength), entry.Start);
        Assert.False(entry.Whole);
        Assert.True(after.Entries[1].Whole);
        var content = after.Read(entry.Id)!;
        Assert.Equal(text, content.Text);
        Assert.Equal(rich, content.Rich);
        Assert.Equal(html, content.Html);
        Assert.Null(after.Read(after.Entries[1].Id)!.Rich);
    }

    [Fact]
    public void ThePartInMemoryNeverEndsInTheMiddleOfACharacter()
    {
        var history = Open();
        Copy(history, new string('x', ClipEntry.StartLength - 1) + "\U0001F41A and more");
        Assert.Equal(new string('x', ClipEntry.StartLength - 1), history.Entries[0].Start);
    }

    [Fact]
    public void NothingOnDiskCanBeRead()
    {
        const string text = "the blue shell opens at noon";
        var history = Open();
        Copy(history, text);
        history.Pin(history.Entries[0].Id, true);
        string file = Assert.Single(Files);
        Assert.Matches("^[0-9a-f]{32}\\.clip$", Path.GetFileName(file));
        string bytes = BitConverter.ToString(File.ReadAllBytes(file));
        using var sha = System.Security.Cryptography.SHA256.Create();
        foreach (byte[] readable in new[] { Encoding.UTF8.GetBytes(text), Encoding.Unicode.GetBytes(text), Encoding.UTF8.GetBytes("noon"),
            sha.ComputeHash(Encoding.UTF8.GetBytes(text)), sha.ComputeHash(Encoding.Unicode.GetBytes(text)) })
            Assert.DoesNotContain(BitConverter.ToString(readable), bytes);
    }

    [Fact]
    public void TheSameTextTwiceIsOneEntryOnTop()
    {
        var history = Open();
        Copy(history, "one", "two", "three");
        history.Pin(history.Entries[2].Id, true);
        string id = history.Entries[2].Id;
        _now += TimeSpan.FromHours(1);
        history.Add(new ClipContent("one", Rich: [1, 2, 3]));
        Assert.Equal(["one", "three", "two"], Texts(history));
        Assert.Equal((id, true, true, _now), (history.Entries[0].Id, history.Entries[0].Pinned, history.Entries[0].Formatted, history.Entries[0].Time));

        // What was copied last wins, so the same words copied without a format paste without one.
        Copy(history, "one");
        Assert.False(history.Entries[0].Formatted);
        Assert.Null(history.Read(id)!.Rich);
        Assert.Equal(3, Files.Length);
        Assert.Equal(["one", "three", "two"], Texts(Open()));
    }

    [Fact]
    public void AnEntryPastedAgainGoesToTheTop()
    {
        var history = Open();
        Copy(history, "one", "two");
        _now += TimeSpan.FromDays(1);
        history.Touch(history.Entries[1].Id);
        history.Touch("nothing");
        Assert.Equal(["one", "two"], Texts(history));
        Assert.Equal(["one", "two"], Texts(Open()));
        Assert.Equal(_now, Open().Entries[0].Time);
    }

    // ── Pictures and files ──────────────────────────────────────────────────────────────────────

    private static byte[] Picture(uint color = 0xFF336699, int width = 40, int height = 20) => ClipPictureTests.Png(width, height, (_, _) => color);
    private static ClipContent OfPicture(byte[] png, string file = "") => new(file, Kind: ClipKind.Picture, Picture: png);
    private static ClipContent OfFiles(params string[] paths) => new(string.Join("\n", paths), Kind: ClipKind.Files);

    [Fact]
    public void PicturesAndFilesAreThereAgainAfterARestart()
    {
        byte[] png = Picture(width: 1920, height: 1080);
        var before = Open();
        Assert.NotNull(before.Add(OfFiles(@"C:\a.txt", @"\\srv\share\b")));
        _now += TimeSpan.FromMinutes(1);
        Assert.NotNull(before.Add(OfPicture(Picture())));
        _now += TimeSpan.FromMinutes(1);
        Assert.NotNull(before.Add(OfPicture(png, @"C:\Shots\one.png")));

        var after = Open();
        Assert.Equal([ClipKind.Picture, ClipKind.Picture, ClipKind.Files], after.Entries.Select(entry => entry.Kind));
        var shot = after.Entries[0];
        Assert.Equal((1920, 1080, @"C:\Shots\one.png"), (shot.Look!.Width, shot.Look.Height, shot.Start));
        Assert.NotNull(ClipPicture.Open(shot.Look.Preview));
        var content = after.Read(shot.Id)!;
        Assert.Equal(png, content.Picture);
        Assert.Equal((ClipKind.Picture, @"C:\Shots\one.png"), (content.Kind, content.Text));
        Assert.Equal("", after.Entries[1].Start);

        var files = after.Entries[2];
        Assert.Null(files.Look);
        Assert.Equal([@"C:\a.txt", @"\\srv\share\b"], after.Read(files.Id)!.Files);
        Assert.Equal(ClipKind.Files, after.Read(files.Id)!.Kind);
        Assert.Null(after.Read(files.Id)!.Picture);
    }

    [Fact]
    public void ThePartInMemoryNeverEndsInTheMiddleOfAPath()
    {
        string[] paths = [.. Enumerable.Range(0, 200).Select(number => @"C:\Reports\Report " + number + ".txt")];
        var history = Open();
        history.Add(OfFiles(paths));
        var entry = history.Entries[0];
        Assert.False(entry.Whole);
        Assert.InRange(entry.Files.Count, 50, 199);
        Assert.Equal(paths.Take(entry.Files.Count), entry.Files);
        Assert.Equal(paths, history.Read(entry.Id)!.Files);
        // Half a path would look like a file that is gone.
        string longest = @"C:\" + new string('x', 3000);
        history.Add(OfFiles(longest, @"C:\b.txt"));
        Assert.Equal([longest], history.Entries[0].Files);
        Assert.False(history.Entries[0].Whole);
    }

    [Fact]
    public void TheSamePictureTwiceIsOneEntryAndAPathIsNotItsText()
    {
        var history = Open();
        history.Add(OfPicture(Picture()));
        history.Add(OfFiles(@"C:\a.txt"));
        Copy(history, @"C:\a.txt");
        history.Add(OfPicture(Picture(0xFF000000)));
        history.Add(OfPicture(Picture()));
        Assert.Equal([ClipKind.Picture, ClipKind.Picture, ClipKind.Text, ClipKind.Files], history.Entries.Select(entry => entry.Kind));
        Assert.Equal(4, Files.Length);
        history.Add(OfFiles(@"C:\a.txt"));
        Assert.Equal(ClipKind.Files, history.Entries[0].Kind);
        Assert.Equal(4, history.Entries.Count);
    }

    [Fact]
    public void APictureThatIsTooBigOrDamagedStaysOutButItsFileDoesNot()
    {
        byte[] png = Picture();
        var history = Open(new ClipLimits(100, 100000, png.Length - 1, 100000));
        Assert.Null(history.Add(OfPicture(png)));
        Assert.Null(history.Add(OfPicture([1, 2, 3])));
        Assert.Null(history.Add(new ClipContent("", Kind: ClipKind.Picture)));
        Assert.Null(history.Add(new ClipContent("", Kind: ClipKind.Files)));
        Assert.Empty(history.Entries);
        Assert.NotNull(history.Add(OfPicture(png, @"C:\one.png")));
        var entry = Assert.Single(history.Entries);
        Assert.Equal((ClipKind.Files, @"C:\one.png"), (entry.Kind, entry.Start));
        Assert.Null(entry.Look);
        Assert.Null(history.Read(entry.Id)!.Picture);
    }

    [Fact]
    public void PicturesCountWithAllTheirBytes()
    {
        byte[] one = Picture(), two = Picture(0xFF000000);
        var history = Open();
        history.Add(OfPicture(one));
        long bytes = history.Entries[0].Bytes;
        Assert.Equal(one.Length + history.Entries[0].Look!.Preview.Length, bytes);
        history.Clear(pins: true);
        history = Open(new ClipLimits(100, bytes + 50, 10000, 10000));
        history.Add(OfPicture(one));
        history.Add(OfPicture(two));
        Assert.Equal(two, history.Read(Assert.Single(history.Entries).Id)!.Picture);
        Assert.Single(Files);
    }

    // ── For how long ────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, 7)]
    [InlineData("1", 1)]
    [InlineData("7", 7)]
    [InlineData("30", 30)]
    [InlineData("clear", 3000)]
    [InlineData("nonsense", 7)]
    public void WhatIsTooOldIsReallyDeleted(string? keep, int days)
    {
        if (keep != null) _settings[ClipSettings.KeepSetting] = keep;
        var history = Open();
        Copy(history, "pinned", "old");
        history.Pin(history.Entries[1].Id, true);
        _now += TimeSpan.FromDays(days) - TimeSpan.FromMinutes(1);
        history.Sweep();
        Assert.Equal(["old", "pinned"], Texts(history));
        if (days == 3000) return;

        // Between two sweeps nothing too old shows either.
        _now += TimeSpan.FromMinutes(2);
        Assert.Equal(["pinned"], Texts(history));
        Assert.Equal(2, Files.Length);
        history.Sweep();
        Assert.Single(Files);
    }

    [Fact]
    public void AfterWeeksWithoutKillerShellTheOldOnesAreGone()
    {
        Copy(Open(), "a", "b");
        _now += TimeSpan.FromDays(40);
        Assert.Empty(Open().Entries);
        Assert.Empty(Files);
    }

    [Fact]
    public void AShorterTimeDeletesRightAway()
    {
        var history = Open();
        Copy(history, "old");
        _now += TimeSpan.FromDays(3);
        Copy(history, "new");
        _settings[ClipSettings.KeepSetting] = "1";
        history.Sweep();
        Assert.Equal(["new"], Texts(history));
        Assert.Single(Files);
    }

    // Ctrl+P twice by mistake must not cost an entry that was pinned for weeks.
    [Fact]
    public void AnOldPinGetsItsTimeAgainWhenItIsUnpinned()
    {
        var history = Open();
        Copy(history, "old");
        history.Pin(history.Entries[0].Id, true);
        _now += TimeSpan.FromDays(60);
        Copy(history, "new");
        history.Pin(history.Entries[1].Id, false);
        Assert.Equal(["old", "new"], Texts(history));
        Assert.Equal(["old", "new"], Texts(Open()).OrderByDescending(text => text));
        _now += TimeSpan.FromDays(7);
        Assert.Empty(history.Entries);
    }

    [Fact]
    public void ItSaysWhenTheListChanged()
    {
        var history = Open();
        int told = 0;
        history.Changed += () => told++;
        void Says(int times, Action does) { told = 0; does(); Assert.Equal(times, told); }
        Says(1, () => Copy(history, "one"));
        Says(1, () => history.Pin(history.Entries[0].Id, true));
        Says(0, () => history.Pin(history.Entries[0].Id, true));
        Says(0, history.Sweep);
        Says(1, () => history.Touch(history.Entries[0].Id));
        Says(1, () => { Copy(Open(), "two"); history.Sweep(); });
        _now += TimeSpan.FromDays(8);
        Says(1, history.Sweep);
        Says(1, () => history.Remove(history.Entries[0].Id));
        Says(0, history.Sweep);
    }

    // The clock said next year, and then somebody put it right. Without this the entries would stay for a year.
    [Fact]
    public void AClockSetBackKeepsNothingLonger()
    {
        var history = Open();
        Copy(history, "one", "two");
        _now -= TimeSpan.FromDays(365);
        history.Sweep();
        Assert.Equal(["two", "one"], Texts(history));
        var again = Open();
        Assert.Equal(["two", "one"], Texts(again));
        Assert.All(again.Entries, entry => Assert.True(entry.Time <= _now));
        _now += TimeSpan.FromDays(8);
        Assert.Empty(Open().Entries);
        Assert.Empty(Files);
    }

    [Fact]
    public void AClockSetBackBetweenTwoStartsDoesNotEither()
    {
        Copy(Open(), "one", "two");
        _now -= TimeSpan.FromDays(365);
        Assert.Equal(["two", "one"], Texts(Open()));
        _now += TimeSpan.FromDays(8);
        Assert.Empty(Open().Entries);
    }

    // ── Until restart ───────────────────────────────────────────────────────────────────────────

    [Fact]
    public void UntilRestartOnlyPinsAreOnDisk()
    {
        _settings[ClipSettings.KeepSetting] = "restart";
        var history = Open();
        Copy(history, "one", "two");
        Assert.Empty(Files);
        Assert.Equal("one", history.Read(history.Entries[1].Id)!.Text);
        Assert.True(history.Pin(history.Entries[1].Id, true));
        Assert.Single(Files);
        _now += TimeSpan.FromDays(100);
        Assert.Equal(["two", "one"], Texts(history));
        Assert.Equal(["one"], Texts(Open()));

        history.Pin(history.Entries[1].Id, false);
        Assert.Empty(Files);
        Assert.Equal("one", history.Read(history.Entries[1].Id)!.Text);
    }

    [Fact]
    public void SwitchingToUntilRestartTakesTheRestOffTheDisk()
    {
        var history = Open();
        Copy(history, "one", "two");
        history.Pin(history.Entries[0].Id, true);
        _settings[ClipSettings.KeepSetting] = "restart";
        history.Sweep();
        Assert.Single(Files);
        Assert.Equal(["two", "one"], Texts(history));
        Assert.Equal("one", history.Read(history.Entries[1].Id)!.Text);

        _settings[ClipSettings.KeepSetting] = "30";
        history.Sweep();
        Assert.Equal(2, Files.Length);
        Assert.Equal(["two", "one"], Texts(Open()));
    }

    [Fact]
    public void AStartFindsNothingUnpinnedOnceItIsUntilRestart()
    {
        var history = Open();
        Copy(history, "one", "two");
        history.Pin(history.Entries[0].Id, true);
        _settings[ClipSettings.KeepSetting] = "restart";
        Assert.Equal(["two"], Texts(Open()));
        Assert.Single(Files);
    }

    // ── How much ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void TheLimitsAreThePromisedOnes()
    {
        const long mega = 1024 * 1024;
        Assert.Equal(new ClipLimits(1000, 200 * mega, 20 * mega, 64 * mega), ClipLimits.Usual);
    }

    [Fact]
    public void TheOldestThatIsNotPinnedGoesFirst()
    {
        var history = Open(new ClipLimits(3, 1000, 200, 1000));
        Copy(history, "a", "b", "c");
        history.Pin(history.Entries[2].Id, true);
        Copy(history, "d");
        Assert.Equal(["d", "c", "a"], Texts(history));
        Assert.Equal(3, Files.Length);
    }

    [Fact]
    public void TooManyBytesLetTheOldestGoToo()
    {
        var history = Open(new ClipLimits(100, 100, 60, 1000));   // a letter is two bytes
        Copy(history, new string('a', 20), new string('b', 20), new string('c', 20));
        Assert.Equal(["c", "b"], Texts(history).Select(text => text.Substring(0, 1)));
        Assert.Equal(2, Files.Length);
    }

    [Fact]
    public void OneThatIsTooBigStaysOut()
    {
        var history = Open(new ClipLimits(100, 1000, 60, 1000));
        Assert.Null(history.Add(new ClipContent(new string('a', 31))));
        // Its words may still fit without the format.
        Assert.NotNull(history.Add(new ClipContent("fits", Rich: new byte[70], Html: new byte[20])));
        Assert.False(history.Entries[0].Formatted);
        Assert.Null(history.Add(new ClipContent("")));
        Assert.Single(history.Entries);
    }

    [Fact]
    public void PinsLeaveRoomForWhatIsCopiedNext()
    {
        var history = Open(new ClipLimits(100, 100, 40, 1000));
        Copy(history, new string('a', 15), new string('b', 15), new string('c', 15));
        Assert.True(history.Pin(history.Entries[0].Id, true));
        Assert.True(history.Pin(history.Entries[1].Id, true));
        Assert.False(history.Pin(history.Entries[2].Id, true));
        Assert.False(history.Entries[2].Pinned);
        Copy(history, new string('d', 20));
        Assert.Equal(["d", "c", "b"], Texts(history).Select(text => text.Substring(0, 1)));

        var few = new ClipLimits(10, 10000, 40, 1000);
        history.Clear(pins: true);
        history = Open(few);
        for (int i = 0; i < 10; i++) Copy(history, "entry " + i);
        Assert.Equal(9, history.Entries.Count(entry => history.Pin(entry.Id, true)));
        Copy(history, "next");
        Assert.Equal("next", history.Entries[0].Start);
        Assert.Equal(10, history.Entries.Count);
    }

    [Fact]
    public void WhatIsOnlyInMemoryHasALimitOfItsOwn()
    {
        _settings[ClipSettings.KeepSetting] = "restart";
        var history = Open(new ClipLimits(100, 1000, 40, 60));
        Copy(history, new string('a', 15), new string('b', 15), new string('c', 15));
        Assert.Equal(["c", "b"], Texts(history).Select(text => text.Substring(0, 1)));
        // One on disk doesn't count there.
        history.Pin(history.Entries[1].Id, true);
        Copy(history, new string('d', 15));
        Assert.Equal(["d", "c", "b"], Texts(history).Select(text => text.Substring(0, 1)));
    }

    // ── Clearing ────────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void ClearKeepsThePinsAndClearAllDoesNot()
    {
        var history = Open();
        Copy(history, "one", "two", "three");
        history.Pin(history.Entries[1].Id, true);
        history.Clear(pins: false);
        Assert.Equal(["two"], Texts(history));
        Assert.Single(Files);
        history.Clear(pins: true);
        Assert.Empty(history.Entries);
        Assert.Empty(Files);
    }

    [Fact]
    public void ARemovedEntryIsGoneFromTheDisk()
    {
        var history = Open();
        Copy(history, "one", "two");
        string id = history.Entries[0].Id;
        history.Remove(id);
        history.Remove(id);
        Assert.Equal(["one"], Texts(history));
        Assert.Null(history.Read(id));
        Assert.Single(Files);
    }

    [Fact]
    public void OffDeletesEverythingAndLetsNothingIn()
    {
        var history = Open();
        Copy(history, "one", "two");
        history.Pin(history.Entries[0].Id, true);
        _settings[ClipSettings.Setting] = "0";
        Assert.Null(history.Add(new ClipContent("three")));
        history.Sweep();
        Assert.Empty(history.Entries);
        Assert.False(Directory.Exists(_folder));
        _settings.TryRemove(ClipSettings.Setting, out _);
        history.Sweep();
        Assert.Empty(history.Entries);
        Copy(history, "four");
        Assert.Equal(["four"], Texts(history));
    }

    [Fact]
    public void ACompanysPolicyIsTheSameAsOff()
    {
        Copy(Open(), "one");
        _allowed = false;
        Assert.False(Settings.On);
        Assert.Empty(Open().Entries);
        Assert.Empty(Files);
    }

    // The window that turned it off has deleted the files, and the taskbar was still busy writing one.
    [Fact]
    public void WhatWasOnItsWayToTheDiskDoesNotComeBack()
    {
        var waiting = new Queue<Action>();
        var history = Open(later: waiting.Enqueue);
        Copy(history, "one", "two");
        history.Remove(history.Entries[0].Id);
        while (waiting.Count > 0) waiting.Dequeue()();
        Assert.Equal(["one"], Texts(history));
        Assert.Single(Files);

        Copy(history, "three");
        _settings[ClipSettings.Setting] = "0";
        ClipboardHistory.Erase(_folder);
        while (waiting.Count > 0) waiting.Dequeue()();
        Assert.Empty(Files);
    }

    [Fact]
    public void EraseLeavesWhatIsNotItsOwn()
    {
        Copy(Open(), "one");
        string other = Path.Combine(_folder, "notes.txt"), half = Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".new");
        File.WriteAllText(other, "mine");
        File.WriteAllText(half, "half");
        ClipboardHistory.Erase(_folder);
        Assert.Equal([other], Files);
        File.Delete(other);
        ClipboardHistory.Erase(_folder);
        Assert.False(Directory.Exists(_folder));
        ClipboardHistory.Erase(_folder);
    }

    // ── When something is wrong with the files ──────────────────────────────────────────────────

    [Fact]
    public void ADamagedFileGoesAndTheOthersStay()
    {
        var history = Open();
        Copy(history, "one");
        string good = Files.Single();
        Copy(history, "two", "three");
        string[] others = [.. Files.Where(file => file != good)];
        File.WriteAllBytes(others[0], [1, 2, 3]);
        byte[] bytes = File.ReadAllBytes(others[1]);
        bytes[8 + BitConverter.ToInt32(bytes, 4) - 5] ^= 0xFF;   // near the end of its first part
        File.WriteAllBytes(others[1], bytes);
        File.WriteAllText(Path.Combine(_folder, Guid.NewGuid().ToString("N") + ".new"), "half written");
        Assert.Equal(["one"], Texts(Open()));
        Assert.Equal([good], Files);
    }

    [Fact]
    public void AnEntryWhoseContentIsDamagedGoesWhenItIsNeeded()
    {
        var history = Open();
        Copy(history, "one");
        string file = Files.Single();
        byte[] bytes = File.ReadAllBytes(file);
        bytes[bytes.Length - 5] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        history = Open();
        Assert.Null(history.Read(Assert.Single(history.Entries).Id));
        Assert.Empty(history.Entries);
        Assert.Empty(Files);
    }

    // After a password reset Windows can be without the account's key until it reaches the company's network again. The other
    // name for the key, in the first or the second part of the file, stands for that here.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnEntryStaysWhileWindowsHasNoKeyForIt(bool content)
    {
        Copy(Open(), "one");
        string file = Files.Single();
        byte[] bytes = File.ReadAllBytes(file);
        int name = 8 + 32 + (content ? BitConverter.ToInt32(bytes, 4) : 0);
        bytes[name] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        var history = Open();
        history.Sweep();
        if (content) Assert.Null(history.Read(Assert.Single(history.Entries).Id));
        else Assert.Empty(history.Entries);
        Assert.Equal([file], Files);

        bytes[name] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        history = Open();
        Assert.Equal(["one"], Texts(history));
        Assert.NotNull(history.Read(history.Entries[0].Id));

        // Turning the history off still deletes what can't be read.
        bytes[name] ^= 0xFF;
        File.WriteAllBytes(file, bytes);
        _settings[ClipSettings.Setting] = "0";
        Open().Sweep();
        Assert.Empty(Files);
    }

    // A virus scanner has it open for a moment. That is no reason to throw it away.
    [Fact]
    public void ALockedFileIsNotADamagedOne()
    {
        Copy(Open(), "one");
        using (new FileStream(Files.Single(), FileMode.Open, FileAccess.Read, FileShare.None)) Assert.Empty(Open().Entries);
        Assert.Equal(["one"], Texts(Open()));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void WhatWasOpenElsewhereWhileEverythingWasDeletedDoesNotComeBack(bool cleared)
    {
        var history = Open();
        Copy(history, "one", "two");
        using (new FileStream(Files[0], FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            if (cleared) history.Clear(pins: true);
            else
            {
                _settings[ClipSettings.Setting] = "0";
                history.Sweep();
                _settings[ClipSettings.Setting] = "1";
            }
            Assert.Single(Files);
            history.Sweep();
            Assert.Empty(history.Entries);
        }
        history.Sweep();
        Assert.Empty(history.Entries);
        Assert.Empty(Files);
    }

    // Its file was open elsewhere when it should have gone, and by the time it was pinned the file could be written.
    [Fact]
    public void APinIsNotDeletedForWhatItWasBefore()
    {
        var history = Open();
        Copy(history, "one");
        string id = history.Entries[0].Id;
        using (new FileStream(Files[0], FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            _settings[ClipSettings.KeepSetting] = "restart";
            history.Sweep();
        }
        Assert.True(history.Pin(id, true));
        history.Sweep();
        Assert.Equal(["one"], Texts(history));
        Assert.Equal(["one"], Texts(Open()));
    }

    // The taskbar listens before it has read the disk, so what was pinned long ago can come in as if it were new.
    [Fact]
    public void APinThatIsCopiedAgainBeforeItWasReadStaysAPin()
    {
        var before = Open();
        Copy(before, "one");
        before.Pin(before.Entries[0].Id, true);

        var history = new ClipboardHistory(_folder, Settings, () => _now);
        Copy(history, "one", "two");
        history.Sweep();
        Assert.Equal([("two", false), ("one", true)], history.Entries.Select(entry => (entry.Start, entry.Pinned)));
        Assert.Equal(2, Files.Length);
        Assert.Equal([("two", false), ("one", true)], Open().Entries.Select(entry => (entry.Start, entry.Pinned)));
    }

    // Deleting waits for its turn, and until then a look at the folder must not bring anything back.
    [Fact]
    public void WhatWaitsToBeDeletedIsGoneFromTheListAtOnce()
    {
        var waiting = new Queue<Action>();
        Copy(Open(), "one", "two");
        var history = Open(later: waiting.Enqueue);
        history.Remove(history.Entries[0].Id);
        Assert.Equal((1, 2), (history.Entries.Count, Files.Length));
        history.Sweep();
        Assert.Equal(["one"], Texts(history));
        while (waiting.Count > 0) waiting.Dequeue()();
        Assert.Equal(["one"], Texts(history));
        Assert.Single(Files);
    }

    [Fact]
    public void AFileDeletedByAnotherProcessIsGoneHereToo()
    {
        var history = Open();
        Copy(history, "one", "two");
        ClipboardHistory.Erase(_folder);
        history.Sweep();
        Assert.Empty(history.Entries);
        Copy(history, "three");
        Assert.Equal(["three"], Texts(Open()));
    }

    [Fact]
    public void WhatCannotBeWrittenStaysUntilItEnds()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_folder)!);
        File.WriteAllText(_folder, "a file where the folder should be");
        try
        {
            var history = Open();
            Copy(history, "one");
            Assert.Equal(["one"], Texts(history));
            Assert.Equal("one", history.Read(history.Entries[0].Id)!.Text);
            history.Sweep();
            Assert.Equal(["one"], Texts(history));
        }
        finally { File.Delete(_folder); }
    }

    [Fact]
    public void TwoAtOnceOnOneFolderHarmNothing()
    {
        var one = Open();
        var two = Open();
        Parallel.Invoke(
            () => { for (int i = 0; i < 40; i++) one.Add(new ClipContent("one " + i)); },
            () => { for (int i = 0; i < 40; i++) two.Add(new ClipContent("two " + i)); },
            () => { for (int i = 0; i < 10; i++) Assert.True(Open().Entries.Count <= 80); });
        var both = Open();
        Assert.Equal(80, both.Entries.Count);
        Assert.All(both.Entries, entry => Assert.Equal(entry.Start, both.Read(entry.Id)!.Text));

        // One is turned off while the other still copies.
        Parallel.Invoke(
            () => { for (int i = 0; i < 40; i++) one.Add(new ClipContent("more " + i)); },
            () => { _settings[ClipSettings.Setting] = "0"; ClipboardHistory.Erase(_folder); });
        Assert.Empty(Files);
    }
}
