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
    public void AScreenReaderHearsOneLine() => Assert.Equal("if (a) { b();", new ClipRow(Entry("if (a)\n{\n  b();\n}"), "", "").Name);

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
