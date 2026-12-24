using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

// What the clipboard card lists, how it finds things, and when it may press Ctrl+V. No window and no clipboard.
public sealed class ClipListTests
{
    private static readonly CultureInfo American = CultureInfo.GetCultureInfo("en-US"), German = CultureInfo.GetCultureInfo("de-DE");
    private static readonly DateTime Now = new(2026, 12, 24, 14, 30, 0, DateTimeKind.Local);   // a Thursday

    private static ClipEntry Entry(string text, DateTime? copied = null, bool pinned = false)
        => new(text.GetHashCode().ToString(CultureInfo.InvariantCulture), (copied ?? Now).ToUniversalTime(), pinned, text.Substring(0, Math.Min(text.Length, ClipEntry.StartLength)), text.Length, 2 * text.Length, false);

    private static string[] Rows(string typed, bool pins, params ClipEntry[] entries)
        => [.. ClipList.Rows(entries, Now, American, key => key, typed, pins).Select(row => row.Heading ? "[" + row.Name + "]" : row.Name)];

    [Fact]
    public void EntriesStandUnderTheirDay()
    {
        ClipEntry[] entries =
        [
            Entry("one", Now.AddMinutes(-5)), Entry("two", Now.Date), Entry("three", Now.Date.AddMinutes(-1)),
            Entry("four", Now.AddDays(-3)), Entry("five", Now.AddDays(-7)), Entry("six", Now.AddDays(-29)),
        ];
        Assert.Equal(["[Str_DateGroup_Today]", "one", "two", "[Str_DateGroup_Yesterday]", "three", "[Str_DateGroup_ThisWeek]", "four", "[Str_DateGroup_LastWeek]", "five", "[Str_DateGroup_LastMonth]", "six"], Rows("", false, entries));
        Assert.Empty(Rows("", false));
    }

    [Fact]
    public void PinsAloneShowOnlyPins()
        => Assert.Equal(["[Str_DateGroup_Today]", "kept, Str_Launcher_Pinned"], Rows("", true, Entry("no"), Entry("kept", pinned: true)));   // read out as pinned

    [Theory]
    [InlineData("shell", "The blue Shell opens", "shell")]
    [InlineData("opens blue", "The blue Shell opens")]
    [InlineData("  BLUE  ", "The blue Shell opens")]
    [InlineData("10.20", "ssh 10.20.4.10")]
    [InlineData("\\srv", @"\\srv\share")]
    [InlineData("blue red")]
    public void EveryWordHasToBeInIt(string typed, params string[] found)
        => Assert.Equal(found, Rows(typed, false, Entry("The blue Shell opens"), Entry("shell"), Entry("ssh 10.20.4.10"), Entry(@"\\srv\share")).Skip(found.Length > 0 ? 1 : 0));

    // Only the first part of a long text is in memory. What was found further on by reading it comes in by its number.
    [Fact]
    public void WhatWasFoundFurtherOnShowsToo()
    {
        var entry = Entry(new string('x', 3000) + " end");
        Assert.Empty(ClipList.Rows([entry], Now, American, key => key, "end", false));
        Assert.Equal(2, ClipList.Rows([entry], Now, American, key => key, "end", false, new HashSet<string> { entry.Id }).Count);
        Assert.Equal([entry], ClipList.LookFurther([entry, Entry("the end"), Entry("short")], "end"));
        Assert.Empty(ClipList.LookFurther([entry], "xx"));
        Assert.Empty(ClipList.LookFurther([entry], " "));
    }

    [Theory]
    [InlineData(0, "2:30 PM", "14:30")]
    [InlineData(1, "2:30 PM", "14:30")]
    [InlineData(2, "Tue 2:30 PM", "Di 14:30")]
    [InlineData(6, "Fri 2:30 PM", "Fr 14:30")]
    [InlineData(7, "12/17/2026", "17.12.2026")]
    public void TheTimeSaysAsMuchAsItNeeds(int days, string american, string german)
    {
        Assert.Equal(american, ClipList.When(Now.AddDays(-days), Now, American).Replace('\u202F', ' '));
        Assert.Equal(german, ClipList.When(Now.AddDays(-days), Now, German));
    }

    [Theory]
    [InlineData("one", "one")]
    [InlineData("  one  ", "one")]
    [InlineData("\r\n\r\n    if (a)\r\n    {\r\n        b();\r\n    }", "if (a)\n{\n    b();")]
    [InlineData("a\tb\0c", "a b c")]
    [InlineData("a\n\n\nb\n", "a\nb")]
    [InlineData("a\r\rb", "a\nb")]
    [InlineData("\tdeep\n\t\tdeeper", "deep\n    deeper")]
    public void APreviewHasThreeLinesWithoutTheirCommonIndent(string text, string expected) => Assert.Equal(expected, ClipList.Preview(text));

    // Copied by mistake, or on purpose: there is something to see and to choose.
    [Fact]
    public void AnEntryOfOnlySpacesCanBeSeen()
    {
        Assert.Equal("\u00B7\u00B7\u2192\u21B5", ClipList.Preview("  \t\r\n"));
        Assert.Equal(20, ClipList.Preview(new string(' ', 500)).Length);
    }

    [Fact]
    public void ALongLineIsCutBeforeItIsLaidOut()
        => Assert.Equal(ClipList.LongestLine, ClipList.Preview(new string('x', 2000)).Length);

    [Fact]
    public void AScreenReaderHearsOneLine() => Assert.Equal("if (a) { b();", new ClipRow(Entry("if (a)\n{\n  b();\n}"), "", key => key).Name);

    // ── Files and pictures ──────────────────────────────────────────────────────────────────────

    private static string Words(string key) => key switch { "Str_Clip_Gone" => "Not found: {0}", "Str_Pc_Picture" => "Picture", "Str_Launcher_Pinned" => "Pinned", _ => key };

    private static ClipEntry Files(params string[] paths) => Entry(string.Join("\n", paths)) with { Kind = ClipKind.Files };
    private static ClipEntry Picture(string file = "") => Entry(file) with { Kind = ClipKind.Picture, Look = new ClipLook(1920, 1080, []) };

    private static ClipRow Row(ClipEntry entry, params string[] gone) => new(entry, "", Words, new HashSet<string>(gone, StringComparer.OrdinalIgnoreCase));

    /// <summary>Without the marks that keep each name in its own direction.</summary>
    private static string Bare(string text) => text.Replace("\u200E", "").Replace("\u200F", "");

    [Fact]
    public void FilesShowTheirNamesAndTheFolderTheyShare()
    {
        var one = Row(Files(@"C:\Reports\Plan.docx"));
        Assert.Equal(("Plan.docx", @"C:\Reports"), (Bare(one.Lines), Bare(one.Detail)));
        Assert.Equal(@"Plan.docx, C:\Reports", Bare(one.Name));
        var three = Row(Files(@"C:\R\a", @"C:\R\b", @"c:\r\c"));
        Assert.Equal(("a\nb\nc", @"C:\R"), (Bare(three.Lines), Bare(three.Detail)));
        Assert.Equal("a\nb\n+3", Bare(Row(Files(@"C:\R\a", @"C:\R\b", @"C:\R\c", @"C:\R\d", @"C:\R\e")).Lines));
        // There can be more of them than are in memory, and then nobody knows how many.
        var many = Files(@"C:\R\a", @"C:\R\b", @"C:\R\c", @"C:\R\d");
        Assert.Equal("a\nb\n\u2026", Bare(Row(many with { Length = many.Length + 5000 }).Lines));
        Assert.Equal("", Row(Files(@"C:\R\a", @"D:\R\a")).Detail);
        Assert.Equal((@"D:\", ""), (Bare(Row(Files(@"D:\")).Lines), Row(Files(@"D:\")).Detail));
    }

    /// <summary>Any program can put anything on the clipboard as a path.</summary>
    [Theory]
    [InlineData(@"\\")]
    [InlineData(@"\\server")]
    [InlineData(@"\\server\")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\?\C:\a.txt")]
    [InlineData(@"\\?\")]
    [InlineData(@"\\.\pipe\a")]
    [InlineData("C:")]
    [InlineData(@"C:\a:b:c")]
    [InlineData("a.txt")]
    [InlineData(" ")]
    [InlineData(@"\")]
    [InlineData("http://example.com/a?b=*")]
    [InlineData("C:\\a\\..\\..\\..\\b")]
    public void AnOddPathIsShownAsItIs(string path)
    {
        foreach (string odd in new[] { path, path + new string('x', 400) })
            foreach (var entry in new[] { Files(odd), Files(odd, @"C:\b"), Picture(odd) })
            {
                Assert.NotEqual("", Row(entry).Lines);
                Assert.NotEqual("", Row(entry, odd).Name);
            }
    }

    [Fact]
    public void ARowSaysWhichFilesAreGone()
    {
        Assert.Equal(@"Not found: C:\R\a", Bare(Row(Files(@"C:\R\a"), @"c:\r\A").Detail));
        var some = Row(Files(@"C:\R\a", @"C:\R\b", @"C:\R\c"), @"C:\R\c", @"C:\R\a", @"C:\other");
        Assert.Equal("Not found: a, c", Bare(some.Detail));
        Assert.Contains("Not found: a, c", Bare(some.Name));
        Assert.NotEqual(Row(Files(@"C:\R\a")).Glyph, some.Glyph);
        // A picture is all there without its file.
        Assert.DoesNotContain("Not found", Row(Picture(@"C:\one.png"), @"C:\one.png").Name);
    }

    [Fact]
    public void APictureSaysHowBigItIs()
    {
        Assert.Equal(("Picture", "1920 \u00D7 1080", "Picture, 1920 \u00D7 1080"), (Row(Picture()).Lines, Row(Picture()).Detail, Row(Picture()).Name));
        var shot = Row(Picture(@"C:\Shots\one.png") with { Pinned = true });
        Assert.Equal(("one.png", "1920 \u00D7 1080", "Picture, one.png, 1920 \u00D7 1080, Pinned"), (Bare(shot.Lines), shot.Detail, Bare(shot.Name)));
        Assert.Equal(4, new[] { Entry("a"), Files(@"C:\a"), Picture(), Entry("a", pinned: true) }.Select(entry => Row(entry).Glyph).Distinct().Count());
        Assert.Null(Row(Picture()).Look);   // nothing that can be shown is no reason to fail
        Assert.Null(Row(Entry("a")).Look);
    }

    [Theory]
    [InlineData("picture", "Picture, 1920 \u00D7 1080", "Picture, one.png, 1920 \u00D7 1080")]
    [InlineData("1080 shots", "Picture, one.png, 1920 \u00D7 1080")]
    [InlineData("plan reports", "Plan.docx, C:\\Reports")]
    public void TheyAreFoundByWhatTheyAreAndByTheirPath(string typed, params string[] found)
        => Assert.Equal(found, ClipList.Rows([Picture(), Files(@"C:\Reports\Plan.docx"), Picture(@"C:\Shots\one.png"), Entry("words")], Now, American, Words, typed, false).Skip(1).Select(row => Bare(row.Name)));

    // ── Pressing Ctrl+V ─────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(0, 0, true)]
    [InlineData(3, 0, true)]     // Enter is still down
    [InlineData(0, 5, true)]     // the window isn't back in front yet
    [InlineData(9999, 0, false)]
    [InlineData(0, 9999, false)]
    public async Task ItWaitsForTheKeysAndTheWindow(int keys, int window, bool pressed)
    {
        int sent = 0, turns = 0;
        Assert.Equal(pressed, await ClipPaste.Into(() => keys-- > 0, () => window-- <= 0, () => sent++, () => { turns++; return Task.CompletedTask; }));
        Assert.Equal(pressed ? 1 : 0, sent);
        Assert.InRange(turns, 0, 200);
    }
}
