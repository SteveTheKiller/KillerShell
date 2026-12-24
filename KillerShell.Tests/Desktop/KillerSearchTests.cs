using System.Globalization;
using System.Linq;
using KillerShell.Desktop;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What the Killer menu finds for what is typed, and in what order.</summary>
public sealed class KillerSearchTests
{
    private static readonly InstalledApp
        Notepad = new(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\notepad.exe", "Notepad", @"C:\Windows\System32\notepad.exe"),
        Displays = new("Contoso.DisplayTuner", "Display Tuner", @"C:\Contoso\tuner.exe");

    private static readonly LauncherTool[] Tools =
    [
        new("processes", "Processes", "Processes", "task manager", 0xE9D9, "--processes"),
        .. KillerSearch.Pages(key => key),
    ];

    private static readonly LauncherTool[] Commands =
    [
        new(KillerSearch.Power + PowerAction.Restart, "Restart", "Restart", "reboot", 0xE777, ""),
        new(KillerSearch.Power + PowerAction.Lock, "Sperren", "Lock", "", 0xE72E, ""),
    ];

    private static LauncherRow[] Find(string typed)
        => [.. KillerSearch.Find(typed, [Notepad, Displays], Tools, Commands, [], "Run...", CultureInfo.GetCultureInfo("en-US"))];

    [Fact]
    public void ASumComesFirstAndSaysWhatItMakes()
    {
        var first = Find("6*7")[0];
        Assert.Equal(("= 42", KillerSearch.Sum, "42"), (first.Name, first.Tool!.Id, first.Tool.Arguments));
    }

    [Fact]
    public void ASettingsPageIsFoundAndOpensThatPage()
    {
        var page = Find("display").Select(row => row.Tool).First(tool => tool?.Id == "pc:display");
        Assert.Equal("--pcsettings:display", page!.Arguments);
        Assert.Equal("pc:display", Find("resolution")[0].Tool?.Id);
        Assert.Equal("pc:bluetooth", Find("headphones")[0].Tool?.Id);
    }

    [Fact]
    public void EverySettingsPageCanBeFound()
        => Assert.Equal(SettingsMap.Parts.Where(part => !part.Own).Select(part => part.Id).OrderBy(id => id),
            KillerSearch.Pages(key => key).Select(page => page.Id.Substring("pc:".Length)).OrderBy(id => id));

    [Theory]
    [InlineData("restart", "Restart")]
    [InlineData("reboot", "Restart")]
    [InlineData("sperren", "Sperren")]
    [InlineData("lock", "Sperren")]
    public void APowerCommandComesFirstForItsWholeName(string typed, string name) => Assert.Equal(name, Find(typed)[0].Name);

    [Fact]
    public void APowerCommandStartedComesAfterEverythingElse()
    {
        var rows = Find("rest");
        Assert.True(rows.Length > 1);
        Assert.Equal("Restart", rows[rows.Length - 1].Name);
    }

    [Theory]
    [InlineData("r")]
    [InlineData("res")]
    [InlineData("rstart")]
    [InlineData("lokc")]
    public void AFewLettersOrASlipNeverOfferToRestart(string typed) => Assert.DoesNotContain(Find(typed), row => row.Tool?.Id.StartsWith(KillerSearch.Power) == true);

    [Fact]
    public void WhatNothingMatchesGoesToTheRunBox()
    {
        var only = Assert.Single(Find(@"C:\nothing here"));
        Assert.Equal(("Run...", "run", @"C:\nothing here"), (only.Name, only.Tool!.Id, only.Tool.Arguments));
        Assert.Empty(Find("  "));
    }

    [Fact]
    public void FilesComeAfterTheAppsUnderTheirOwnHeading()
    {
        var rows = KillerSearch.WithFiles(Find("notepad"), [@"C:\Docs\notepad tips.txt"], "Files");
        Assert.Equal(["Notepad", "Files", "notepad tips.txt"], rows.Select(row => row.Name));
        Assert.Equal((true, false), (rows[1].Heading, rows[2].Heading));
        Assert.Equal((@"C:\Docs\notepad tips.txt", @"C:\Docs"), (rows[2].File, rows[2].Detail));
    }

    [Fact]
    public void WhenOnlyFilesMatchTheyComeBeforeTheRunBox()
        => Assert.Equal(["Files", "budget.ods", "Run..."], KillerSearch.WithFiles(Find("budget"), [@"C:\Docs\budget.ods"], "Files").Select(row => row.Name));

    [Theory]
    [InlineData("budget", "\"budget*\"")]
    [InlineData("  tax  2026 ", "\"tax*\" AND \"2026*\"")]
    [InlineData("it's \"odd\"", "\"it*\" AND \"s*\" AND \"odd*\"")]   // nothing typed can end the quotes
    [InlineData("a", null)]   // half the computer
    [InlineData("'\"", null)]
    public void TheIndexIsAskedForNamesWithEveryWord(string typed, string? asked) => Assert.Equal(asked, FileIndex.Words(typed));

    [Fact]
    public void RecentFilesLeaveOutWhatIsGoneRepeatedOrOnAnotherComputer()
    {
        string?[] links = [@"C:\Docs\a.txt", null, @"\\server\share\b.txt", @"c:\docs\A.TXT", @"C:\Gone\c.txt", @"C:\Docs\d.txt", @"C:\Docs\e.txt"];
        Assert.Equal([@"C:\Docs\a.txt", @"C:\Docs\d.txt"], RecentFiles.Pick(links, path => !path.Contains("Gone"), most: 2));
    }

    [Theory]
    [InlineData(1920, 1080, 1.0, 960, 648)]   // half the screen
    [InlineData(1366, 768, 1.0, 683, 460)]
    [InlineData(1024, 768, 1.0, 640, 460)]   // never too narrow for its own buttons
    [InlineData(3440, 1440, 1.0, 1200, 864)]   // nor a whole ultrawide of empty rows
    [InlineData(3840, 2160, 2.0, 1920, 1296)]
    public void TheMenuTakesTheMiddleOfTheScreen(int wide, int high, double scale, int width, int height)
    {
        var screen = new DesktopNative.Rect { Left = 100, Top = 50, Right = 100 + wide, Bottom = 50 + high };
        var place = KillerSearch.Place(screen, scale, wanted: 5000);
        Assert.Equal((width, height), (place.Width, place.Height));
        Assert.Equal((100 + (wide - width) / 2, 50 + (high - height) / 2), (place.Left, place.Top));
    }

    [Fact]
    public void AMenuWithLittleInItIsShorter()
        => Assert.Equal(400, KillerSearch.Place(new DesktopNative.Rect { Right = 1920, Bottom = 1080 }, 1, wanted: 400).Height);

    [Theory]
    [InlineData(2560, 1.0, 928, 928)]
    [InlineData(3840, 2.0, 928, 1856)]
    [InlineData(1600, 1.0, 928, 800)]   // still no more than half the screen
    [InlineData(2560, 1.0, 328, 640)]   // nor too narrow for its own buttons
    public void AMenuWithFewTilesIsNarrower(int screen, double scale, double most, int width)
    {
        var place = KillerSearch.Place(new DesktopNative.Rect { Right = screen, Bottom = 1440 }, scale, 400, most);
        Assert.Equal((width, (screen - width) / 2), (place.Width, place.Left));
    }

    [Theory]
    // Groups that come out about as tall as each other keep equal shares, as they always had.
    [InlineData(7, "4,6,6", "2,2,2")]
    [InlineData(9, "7,10,8", "3,3,3")]
    // One window beside ten pins gets one tile's width, and the pins get the rest.
    [InlineData(7, "1,10", "1,5")]
    [InlineData(9, "1,10", "1,5")]
    [InlineData(11, "1,10", "1,5")]   // two rows, and not one long strip across a big screen
    [InlineData(7, "20,3", "5,1")]
    [InlineData(7, "2,12,8", "1,3,2")]
    [InlineData(9, "7,3,3", "4,2,2")]
    [InlineData(7, "1,30", "1,6")]
    // A few tiles stand in one row.
    [InlineData(7, "1,3", "1,3")]
    [InlineData(7, "3", "3")]
    [InlineData(11, "1,1", "1,1")]
    [InlineData(6, "1,1,1", "1,1,1")]
    public void AGroupTakesTheWidthItsTilesNeed(int across, string tiles, string expected)
        => Assert.Equal(Numbers(expected), KillerSearch.Share(Numbers(tiles), [.. Numbers(tiles).Select(_ => 1)], across));

    [Fact]
    public void NoGroupHasRoomForTilesItDoesNotHave()
    {
        for (int across = 6; across <= 11; across++)
            for (int windows = 1; windows <= 20; windows++)
                for (int pins = 1; pins <= 30; pins++)
                    for (int files = 0; files <= 8; files++)
                    {
                        int[] tiles = files == 0 ? [windows, pins] : [windows, pins, files];
                        int[] shares = KillerSearch.Share(tiles, [.. tiles.Select(_ => 1)], across);
                        string which = $"{windows} windows, {pins} pins and {files} files in a menu {across} tiles wide got {string.Join(", ", shares)}.";
                        Assert.True(shares.Sum() <= across, "Wider than the menu: " + which);
                        Assert.True(tiles.Zip(shares, (many, wide) => many >= wide).All(full => full), "An empty column: " + which);
                    }
    }

    [Theory]
    [InlineData(7, "1,10", "2,1", "2,5")]
    [InlineData(6, "1,2,1", "2,2,2", "2,2,2")]   // no pins yet: the words that say how to pin take two
    [InlineData(6, "1,20,8", "2,2,2", "2,2,2")]
    public void AGroupIsNeverNarrowerThanItsHeading(int across, string tiles, string least, string expected)
        => Assert.Equal(Numbers(expected), KillerSearch.Share(Numbers(tiles), Numbers(least), across));

    private static int[] Numbers(string list) => [.. list.Split(',').Select(int.Parse)];
}
