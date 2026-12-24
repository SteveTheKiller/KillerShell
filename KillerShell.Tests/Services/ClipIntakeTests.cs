using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// What gets into the clipboard history and what never does. The clipboard is a stand-in that notes each format it is asked
// for, because a private copy must not even be read.
public sealed class ClipIntakeTests : IDisposable
{
    private sealed class Clip(string owner = "notepad") : IClipboardHeld
    {
        private readonly Dictionary<string, byte[]?> _data = [];
        internal readonly List<string> Asked = [];

        public string Owner { get; } = owner;
        public IReadOnlyList<string> Formats => [.. _data.Keys];
        public byte[]? Read(string format, long most)
        {
            Asked.Add(format);
            return _data.TryGetValue(format, out byte[]? data) && data?.Length <= most ? data : null;
        }

        internal Clip With(string format, byte[]? data) { _data[format] = data; return this; }
        internal Clip Text(string text) => With(ClipFormats.Text, Encoding.Unicode.GetBytes(text + "\0"));
    }

    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "clip-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, string> _settings = [];
    private readonly ClipboardHistory _history;
    private readonly ClipIntake _intake;
    private DateTime _now = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private bool _allowed = true;

    public ClipIntakeTests()
    {
        var settings = new ClipSettings(name => _settings.TryGetValue(name, out var value) ? value : null, () => _allowed);
        _history = new ClipboardHistory(_folder, settings, () => _now, new ClipLimits(100, 10000, 1000, 10000));
        _intake = new ClipIntake(_history, settings, () => _now);
    }

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private string[] Texts => [.. _history.Entries.Select(entry => entry.Start)];

    private void Take(Clip clip) => _intake.Look(clip)?.Invoke();

    // Other programs can't copy or paste while it is open, and the disk can take a while.
    [Fact]
    public void NothingIsWrittenWhileTheClipboardIsOpen()
    {
        var then = _intake.Look(new Clip().Text("one"));
        Assert.Empty(_history.Entries);
        Assert.False(Directory.Exists(_folder));
        then!();
        Assert.Equal(["one"], Texts);
    }

    [Fact]
    public void TextGetsInWithItsFormats()
    {
        byte[] rich = Encoding.ASCII.GetBytes("{\\rtf1 hi}"), html = Encoding.UTF8.GetBytes("Version:0.9<b>hi</b>");
        Take(new Clip().Text("hi there").With(ClipFormats.Rich, [.. rich, 0, 0, 0]).With(ClipFormats.Html, [.. html, 0]).With("Csv", [1]));
        var content = _history.Read(Assert.Single(_history.Entries).Id)!;
        Assert.Equal("hi there", content.Text);
        Assert.Equal(rich, content.Rich);
        Assert.Equal(html, content.Html);
    }

    // Windows gives a program a little more memory than it asked for, and what is behind the text is anything.
    [Fact]
    public void TextEndsWhereItEnds()
    {
        Take(new Clip().With(ClipFormats.Text, Encoding.Unicode.GetBytes("one\0two")));
        Take(new Clip().With(ClipFormats.Text, Encoding.Unicode.GetBytes("no end")));
        Take(new Clip().With(ClipFormats.Text, [.. Encoding.Unicode.GetBytes("odd"), 65]));
        Assert.Equal(["odd", "no end", "one"], Texts);
    }

    public static TheoryData<string, byte[]?> PrivateMarks => new()
    {
        { "ExcludeClipboardContentFromMonitorProcessing", [1] },
        { "ExcludeClipboardContentFromMonitorProcessing", null },
        { "ExcludeClipboardContentFromMonitorProcessing", [] },
        { "CanIncludeInClipboardHistory", [0, 0, 0, 0] },
        { "CanIncludeInClipboardHistory", null },
        { "CanIncludeInClipboardHistory", [1] },
        { "Clipboard Viewer Ignore", [0] },
        { "CLIPBOARD VIEWER IGNORE", null },
    };

    [Theory]
    [MemberData(nameof(PrivateMarks))]
    public void APrivateCopyIsNotEvenRead(string mark, byte[]? value)
    {
        var clip = new Clip().Text("hunter2").With(ClipFormats.Html, [1]).With("PNG", Png).With(ClipFormats.Dib, Bitmap).With(ClipFormats.Files, Drop(@"C:\a.txt")).With(mark, value);
        Take(clip);
        Assert.Empty(_history.Entries);
        Assert.False(Directory.Exists(_folder));
        Assert.DoesNotContain(clip.Asked, format => format != "CanIncludeInClipboardHistory");
    }

    [Fact]
    public void ACopyThatAsksToBeKeptIsKept()
    {
        Take(new Clip().Text("keep me").With("CanIncludeInClipboardHistory", [1, 0, 0, 0]).With("CanUploadToCloudClipboard", [0, 0, 0, 0]));
        Assert.Equal(["keep me"], Texts);
    }

    [Theory]
    [InlineData("mstsc")]
    [InlineData("MSTSC")]
    [InlineData("rdpclip")]
    [InlineData("msrdc")]
    public void WhatComesOverRemoteDesktopStaysOutUntilItIsLetIn(string owner)
    {
        var clip = new Clip(owner).Text("from over there");
        Take(clip);
        Assert.Empty(_history.Entries);
        Assert.Empty(clip.Asked);
        _settings[ClipSettings.RemoteSetting] = "1";
        Take(clip);
        Assert.Equal(["from over there"], Texts);
        // The marks count there too.
        Take(new Clip(owner).Text("secret").With("Clipboard Viewer Ignore", null));
        Assert.Single(_history.Entries);
    }

    [Fact]
    public void NothingIsReadWhileItIsOffOrForbidden()
    {
        var clip = new Clip().Text("x");
        _settings[ClipSettings.Setting] = "0";
        Take(clip);
        _settings.Clear();
        _allowed = false;
        Take(clip);
        Assert.Empty(clip.Asked);
        _allowed = true;
        Assert.Empty(_history.Entries);
    }

    // ── Pictures and files ──────────────────────────────────────────────────────────────────────

    private static readonly byte[] Png = ClipPictureTests.Png(40, 20, (_, _) => 0xFF336699);

    /// <summary>A bitmap of 40,000 bytes, which is far more than an entry of this history may have.</summary>
    private static byte[] Bitmap => ClipPicture.ToDib(ClipPictureTests.Png(100, 100, (_, _) => 0xFF112233))!;

    private static byte[] Drop(params string[] paths) => ClipDrop.Of(paths);

    private ClipEntry Only => Assert.Single(_history.Entries);

    // As KillerShot copies a picture: in several forms, with its path and as a file.
    [Fact]
    public void ACaptureIsOneEntryThatKnowsItsFile()
    {
        var clip = new Clip("KillerShot").With("PNG", [.. Png, 0, 0, 0]).With(ClipFormats.Dib, Bitmap).Text(@"C:\Shots\one.png").With(ClipFormats.Files, Drop(@"C:\Shots\one.png"));
        Take(clip);
        Assert.Equal((ClipKind.Picture, @"C:\Shots\one.png"), (Only.Kind, Only.Start));
        Assert.Equal(Png, _history.Read(Only.Id)!.Picture);
        Assert.DoesNotContain(ClipFormats.Dib, clip.Asked);   // a program can take a second to make each form
        Take(clip);
        Assert.Single(_history.Entries);
    }

    [Fact]
    public void ABitmapIsKeptAsPngWhichTheLimitGoesBy()
    {
        Take(new Clip("explorer").With("#2", null).With(ClipFormats.Dib, Bitmap).With("#17", [1]));
        Assert.Equal((ClipKind.Picture, "", 100, 100), (Only.Kind, Only.Start, Only.Look!.Width, Only.Look.Height));
        Assert.InRange(_history.Read(Only.Id)!.Picture!.Length, 50, 999);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void APngThatCannotBeReadLeavesTheBitmap(bool rendered)
    {
        Take(new Clip().With("PNG", rendered ? [1, 2, 3] : null).With(ClipFormats.Dib, Bitmap));
        Assert.Equal(100, Only.Look!.Width);
    }

    [Fact]
    public void ADamagedPictureIsNothing()
    {
        Take(new Clip("paint").Text("before"));
        Take(new Clip("paint").With(ClipFormats.Dib, [1, 2, 3]));
        Take(new Clip("paint").With("PNG", [1]));
        Take(new Clip("paint"));
        Assert.Equal(["before"], Texts);   // that program emptied the clipboard, but not after this copy
    }

    // Excel and Word give a picture of the cells and the words too.
    [Fact]
    public void WordsWinOverTheirPicture()
    {
        var clip = new Clip("EXCEL").Text("1\t2\r\n").With("PNG", Png).With(ClipFormats.Dib, Bitmap).With(ClipFormats.Html, [65]);
        Take(clip);
        Assert.Equal((ClipKind.Text, "1\t2\r\n", true), (Only.Kind, Only.Start, Only.Formatted));
        Assert.DoesNotContain("PNG", clip.Asked);
        Assert.DoesNotContain(ClipFormats.Dib, clip.Asked);
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \r\n")]
    public void APictureWithNoRealWordsIsAPicture(string words)
    {
        Take(new Clip("WINWORD").Text("before"));
        Take(new Clip("WINWORD").Text(words).With("PNG", Png));
        Assert.Equal([ClipKind.Picture, ClipKind.Text], _history.Entries.Select(entry => entry.Kind));
        Take(new Clip("other").Text(words).With("PNG", [1]));
        Assert.Equal(words.Length > 0 ? 3 : 2, _history.Entries.Count);   // spaces are something to keep when there is no picture after all
    }

    [Fact]
    public void FilesAreTheirPathsAlsoWhenTheyWereCut()
    {
        var clip = new Clip("explorer").With("Shell IDList Array", [1]).With("Preferred DropEffect", [2, 0, 0, 0]).With(ClipFormats.Files, Drop(@"C:\a.txt", @"D:\b"));
        Take(clip);
        Assert.Equal(ClipKind.Files, Only.Kind);
        Assert.Equal([@"C:\a.txt", @"D:\b"], Only.Files);
        Assert.Equal([ClipFormats.Files], clip.Asked);
        // Several files with a picture are the files. One file with words is the file.
        Take(new Clip().With("PNG", Png).With(ClipFormats.Files, Drop(@"C:\1.png", @"C:\2.png")));
        Take(new Clip().Text("words").With(ClipFormats.Files, Drop(@"C:\3.txt")));
        Assert.Equal([ClipKind.Files, ClipKind.Files, ClipKind.Files], _history.Entries.Select(entry => entry.Kind));
        // A list with nothing in it, as for something that is no file, leaves the words.
        Take(new Clip().Text("words").With(ClipFormats.Files, Drop()));
        Assert.Equal("words", _history.Entries[0].Start);
    }

    // What it can't keep isn't a program that cleans up after itself.
    [Fact]
    public void AnythingElseIsLeftAlone()
    {
        Take(new Clip("app").Text("one"));
        Take(new Clip("app").With("App Private Data", [1]).With("#3", [1]));
        Assert.Equal(["one"], Texts);
        Take(new Clip("app"));
        Assert.Equal(["one"], Texts);
    }

    [Fact]
    public void APictureAndFilesGoWhenTheirProgramEmptiesTheClipboard()
    {
        Take(new Clip("keeper").With("PNG", Png));
        Take(new Clip("keeper"));
        Assert.Empty(_history.Entries);
        // As a cut file does, once it is pasted: it isn't where it was.
        Take(new Clip("explorer").With(ClipFormats.Files, Drop(@"C:\a.txt")));
        Take(new Clip("explorer"));
        Assert.Empty(_history.Entries);
    }

    [Fact]
    public void OneThatIsTooBigIsNotReadWhole()
    {
        Take(new Clip().Text(new string('x', 501)));
        Assert.Empty(_history.Entries);
        Take(new Clip().Text(new string('x', 400)).With(ClipFormats.Html, new byte[300]));
        Assert.False(Assert.Single(_history.Entries).Formatted);
    }

    // ── Programs that clean up after themselves ─────────────────────────────────────────────────

    [Theory]
    [InlineData("keeper", "keeper", 30, false)]
    [InlineData("keeper", "keeper", 120, false)]
    [InlineData("keeper", "keeper", 121, true)]
    [InlineData("keeper", "", 30, false)]     // Windows doesn't always say who it was
    [InlineData("", "keeper", 30, false)]
    [InlineData("keeper", "notepad", 30, true)]
    public void AnEntryGoesWhenItsProgramEmptiesTheClipboard(string copied, string emptied, int seconds, bool stays)
    {
        Take(new Clip().Text("before"));
        Take(new Clip(copied).Text("hunter2"));
        _now += TimeSpan.FromSeconds(seconds);
        Take(new Clip(emptied));
        Assert.Equal(stays ? ["hunter2", "before"] : ["before"], Texts);
        Take(new Clip(emptied));
        Assert.Contains("before", Texts);
    }

    [Fact]
    public void AnEmptyTextEmptiesItToo()
    {
        Take(new Clip("chrome").Text("hunter2"));
        Take(new Clip("chrome").Text(""));
        Assert.Empty(_history.Entries);
    }

    [Fact]
    public void OnlyTheLastCopyIsCleanedUp()
    {
        Take(new Clip("keeper").Text("one"));
        Take(new Clip("keeper").Text("two").With("Clipboard Viewer Ignore", null));
        Take(new Clip("keeper"));
        Assert.Equal(["one"], Texts);

        // A pin is something the user said to keep.
        Take(new Clip("keeper").Text("one"));
        _history.Pin(_history.Entries[0].Id, true);
        Take(new Clip("keeper"));
        Assert.Equal(["one"], Texts);
    }

    // ── What KillerShell puts there itself ──────────────────────────────────────────────────────

    [Fact]
    public void AnEntryPastedFromHereOnlyMovesUp()
    {
        Take(new Clip("winword").Text("one").With(ClipFormats.Rich, [1, 2, 3]));
        Take(new Clip().Text("two"));
        string id = _history.Entries[1].Id;
        var written = ClipIntake.ToWrite(id, _history.Read(id)!, plain: true);
        Assert.Equal([ClipFormats.Text, ClipFormats.Own], written.Select(part => part.Format));
        var clip = new Clip("KillerShell");
        foreach (var (format, data) in written) clip.With(format, data);
        Take(clip);
        Assert.Equal(["one", "two"], Texts);
        Assert.True(_history.Entries[0].Formatted);
        Assert.Equal([ClipFormats.Own], clip.Asked);

        var whole = ClipIntake.ToWrite(id, _history.Read(id)!, plain: false);
        Assert.Equal([ClipFormats.Text, ClipFormats.Rich, ClipFormats.Own], whole.Select(part => part.Format));
        Assert.Equal("one\0", Encoding.Unicode.GetString(whole[0].Data));
        Assert.Equal([1, 2, 3, 0], whole[1].Data);
    }

    private (string Format, byte[] Data)[] Written(bool plain, params string[] gone)
        => [.. ClipIntake.ToWrite(Only.Id, _history.Read(Only.Id)!, plain, gone.Contains)];

    private static string TextIn(byte[] data) => Encoding.Unicode.GetString(data);

    [Fact]
    public void FilesComeBackAsACopy()
    {
        Take(new Clip("explorer").With("Preferred DropEffect", [2, 0, 0, 0]).With(ClipFormats.Files, Drop(@"C:\a.txt", @"D:\b")));
        var written = Written(plain: false);
        Assert.Equal([ClipFormats.Files, "Preferred DropEffect", ClipFormats.Own], written.Select(part => part.Format));
        Assert.Equal([@"C:\a.txt", @"D:\b"], ClipDrop.Paths(written[0].Data));
        Assert.Equal([1, 0, 0, 0], written[1].Data);   // they were cut, and days later nothing may move
        // One that isn't there any more would keep Explorer from pasting the others.
        Assert.Equal([@"D:\b"], ClipDrop.Paths(Written(plain: false, @"C:\a.txt")[0].Data));
        var plain = Written(plain: true, @"C:\a.txt");
        Assert.Equal([ClipFormats.Text, ClipFormats.Own], plain.Select(part => part.Format));
        Assert.Equal("C:\\a.txt\r\nD:\\b\0", TextIn(plain[0].Data));
    }

    [Fact]
    public void ACaptureComesBackInAllItsForms()
    {
        Take(new Clip("KillerShot").With("PNG", Png).Text(@"C:\one.png").With(ClipFormats.Files, Drop(@"C:\one.png")));
        var written = Written(plain: false);
        Assert.Equal(["PNG", ClipFormats.Dib, ClipFormats.Text, ClipFormats.Files, "Preferred DropEffect", ClipFormats.Own], written.Select(part => part.Format));
        Assert.Equal(Png, written[0].Data);
        Assert.Equal([40, 40, 20], [BitConverter.ToInt32(written[1].Data, 0), BitConverter.ToInt32(written[1].Data, 4), BitConverter.ToInt32(written[1].Data, 8)]);
        Assert.Equal("C:\\one.png\0", TextIn(written[2].Data));
        Assert.Equal([@"C:\one.png"], ClipDrop.Paths(written[3].Data));
        // Without its file it is still a picture.
        Assert.Equal(["PNG", ClipFormats.Dib, ClipFormats.Own], Written(plain: false, @"C:\one.png").Select(part => part.Format));
        Assert.Equal([ClipFormats.Text, ClipFormats.Own], Written(plain: true).Select(part => part.Format));
        // Put there by KillerShell it only moves up.
        var clip = new Clip("KillerShell");
        foreach (var (format, data) in written) clip.With(format, data);
        Take(clip);
        Assert.Equal(ClipKind.Picture, Only.Kind);
        Assert.Equal([ClipFormats.Own], clip.Asked);
    }

    // By any other number or name, no other program would find them. Asking for the number opens no clipboard.
    [Theory]
    [InlineData(ClipFormats.Text, 13)]
    [InlineData(ClipFormats.Files, 15)]
    [InlineData(ClipFormats.Dib, 8)]
    public void WindowsHasItsOwnNumbersForSome(string format, int number)
    {
        Assert.Equal((uint)number, WindowsClipboard.NumberOf(format));
        Assert.Equal(format, WindowsClipboard.NameOf((uint)number));
        Assert.InRange(WindowsClipboard.NumberOf(ClipFormats.Png), 0xC000u, 0xFFFFu);
        Assert.Equal(ClipFormats.Png, WindowsClipboard.NameOf(WindowsClipboard.NumberOf(ClipFormats.Png)));
        Assert.Equal("#2", WindowsClipboard.NameOf(2));   // a handle and no memory, which can't be read as bytes
    }

    [Fact]
    public void ANoteThatIsNoNumberDoesNothing()
    {
        Take(new Clip().Text("one"));
        Take(new Clip().Text("two").With(ClipFormats.Own, [1, 2, 3]));
        Assert.Equal(["one"], Texts);
    }
}
