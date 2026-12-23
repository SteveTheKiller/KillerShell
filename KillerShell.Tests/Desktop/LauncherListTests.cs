using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What the KillerShell menu lists, finds, pins and remembers.</summary>
public sealed class LauncherListTests
{
    private static readonly InstalledApp
        Calculator = new("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Calculator", ""),
        Word = new("Microsoft.Office.WINWORD.EXE.15", "Word", @"C:\Program Files\Microsoft Office\root\Office16\WINWORD.EXE"),
        WordPad = new(@"{6D809377-6AF0-444B-8957-A3773F02200E}\Windows NT\Accessories\wordpad.exe", "WordPad", @"C:\Program Files\Windows NT\Accessories\wordpad.exe"),
        Manual = new(@"C:\Word\manual.html", "Word Manual", @"C:\Word\manual.html"),
        Site = new("https://example.com/", "Word on the Web", "https://example.com/"),
        Zip = new(@"{6D809377-6AF0-444B-8957-A3773F02200E}\7-Zip\7zFM.exe", "7-Zip File Manager", @"C:\Program Files\7-Zip\7zFM.exe"),
        Editor = new("Contoso.Editeur", "Éditeur", @"C:\Contoso\editeur.exe"),
        Cmd = new(@"{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}\cmd.exe", "Command Prompt", @"C:\Windows\System32\cmd.exe");

    private static readonly InstalledApp[] Apps = [WordPad, Word, Calculator, Manual, Site, Zip, Editor, Cmd];
    private static readonly LauncherTool[] Tools =
    [
        new("processes", "Prozesse", "Processes/Services", "task manager taskmgr", 0xE9D9, "--processes"),
        new("eventviewer", "Ereignisanzeige", "Event Viewer", "eventvwr event logs", 0xE7BA, "--eventviewer"),
    ];

    private static string[] Find(string query, params string[] recent)
        => [.. LauncherList.Find(query, Apps, Tools, recent).Select(row => row.Name)];

    [Fact]
    public void EveryAppIsListedUnderItsFirstLetterWithNumbersFirst()
    {
        var rows = LauncherList.All(Apps, []).Select(row => row.Heading ? "[" + row.Name + "]" : row.Name);
        Assert.Equal(
        [
            "[#]", "7-Zip File Manager", "[C]", "Calculator", "Command Prompt", "[E]", "Éditeur",
            "[W]", "Word", "Word Manual", "Word on the Web", "WordPad",
        ], rows);
    }

    [Fact]
    public void RecentAppsComeFirstNewestAtTheTopAndLeaveOutWhatIsGone()
    {
        var rows = LauncherList.All(Apps, [Word.Id, "Uninstalled.App", Calculator.Id], "Recent").Take(4).Select(row => row.Name);
        Assert.Equal(["Recent", "Word", "Calculator", "#"], rows);
    }

    [Fact]
    public void TheOtherKillerAppsAreFoundOnceEachAndNothingThatOnlySoundsLikeOne()
    {
        InstalledApp App(string name, string id) => new(id, name, @"C:\Contoso\" + id + ".exe");
        InstalledApp notes = App("KillerNotes", "notes"), calendar = App("Killendar", "calendar"), pdf = App("KillerPDF", "pdf"), fromStore = App("KillerPDF", "store");
        Assert.Equal([calendar, notes, pdf], LauncherList.Family(
            [Word, pdf, App("KILL KNIGHT", "game"), notes, App("KillerShell", "this"), App("KillerPDF Help", "help"), App("Killer Control Center", "network"), fromStore, calendar]));
        Assert.Empty(LauncherList.Family(Apps));
    }

    [Fact]
    public void ProgramsComeBeforeTheirManualsAndWebPages()
    {
        var found = Find("word");
        Assert.Equal(["Word", "WordPad"], found.Take(2));
        Assert.Equal(["Word Manual", "Word on the Web"], found.Skip(2).OrderBy(name => name));
    }

    [Theory]
    [InlineData("winword", "Word")]   // the program's file
    [InlineData("cmd", "Command Prompt")]
    [InlineData("editeur", "Éditeur")]
    [InlineData("calcualtor", "Calculator")]   // a slip
    [InlineData("task manager", "Prozesse")]   // another name for the tool
    [InlineData("event viewer", "Ereignisanzeige")]   // its English name
    [InlineData("ereignis", "Ereignisanzeige")]
    public void TheBestMatchIsFirst(string query, string name) => Assert.Equal(name, Find(query).First());

    [Fact]
    public void OfTwoCloseMatchesTheOneUsedLastComesFirst()
    {
        Assert.Equal("Calculator", Find("c").First());
        Assert.Equal("Command Prompt", Find("c", Cmd.Id).First());
    }

    [Fact]
    public void AToolOfOursComesBeforeTheWindowsOneOfTheSameNameUntilThatOneIsUsed()
    {
        var theirs = new InstalledApp(@"{F38BF404-1D43-42F2-9305-67DE0B28FC23}\regedit.exe", "Registry Editor", @"C:\Windows\regedit.exe");
        var ours = new LauncherTool("registry", "Registry Editor", "Registry Editor", "regedit", 0xE74C, "--registry");
        Assert.Equal([ours, null], LauncherList.Find("regist", [theirs], [ours], []).Select(row => row.Tool));
        Assert.Equal([null, ours], LauncherList.Find("regist", [theirs], [ours], [theirs.Id]).Select(row => row.Tool));
    }

    [Fact]
    public void NothingIsFoundForNonsenseOrForNothing()
    {
        Assert.Empty(Find("qqqzzz"));
        Assert.Empty(Find("  "));
    }

    [Fact]
    public void TheListOfRecentAppsIsShortAndHoldsEachOnce()
    {
        string? saved = null;
        foreach (string id in new[] { "a", "b", "c", "d", "e", "f", "b" }) saved = LauncherList.Remember(saved, id);
        Assert.Equal(["b", "f", "e", "d", "c"], LauncherList.Recent(saved));
        Assert.Empty(LauncherList.Recent(null));
    }

    /// <summary>A window says which file it runs from, so a program without an id of its own is pinned to the bar by that.</summary>
    [Fact]
    public void AProgramPinnedToTheBarMatchesItsOwnWindows()
    {
        Assert.Equal(TaskApp.IdFrom("", "", Zip.Target), Zip.OnBar.Id);
        Assert.Equal(Word.Id, Word.OnBar.Id);
        Assert.Equal(Calculator.Id, Calculator.OnBar.Id);
    }

    [Theory]
    [InlineData(true, @"C:\Contoso\editeur.exe")]
    [InlineData(true, @"C:\Windows\System32\compmgmt.msc")]
    [InlineData(false, "")]   // a Store app
    [InlineData(false, "steam://rungameid/1")]
    [InlineData(false, "::{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}")]
    [InlineData(false, @"C:\Word\manual.html")]
    public void OnlyAProgramFileOpensAsAdministrator(bool can, string target)
        => Assert.Equal(can, new InstalledApp("x", "x", target).IsProgramFile);
}
