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
        var clip = new Clip().Text("hunter2").With(ClipFormats.Html, [1]).With(mark, value);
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

    [Fact]
    public void FilesAndPicturesAreNotTextEvenWhenTheirPathIs()
    {
        // As KillerShot copies a picture: in several forms, with its path and as a file.
        Take(new Clip("KillerShot").With("PNG", [1]).With(ClipFormats.Files, [1]).Text(@"C:\Shots\one.png"));
        Take(new Clip().With("PNG", [1]).With("#2", [1]));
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

    [Fact]
    public void ANoteThatIsNoNumberDoesNothing()
    {
        Take(new Clip().Text("one"));
        Take(new Clip().Text("two").With(ClipFormats.Own, [1, 2, 3]));
        Assert.Equal(["one"], Texts);
    }
}
