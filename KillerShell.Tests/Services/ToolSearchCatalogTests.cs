using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>
/// The title bar's tool search: what people type has to bring up the right tool first, under the
/// names the app uses and the names Windows uses.
/// </summary>
public sealed class ToolSearchCatalogTests
{
    [Theory]
    [InlineData("task manager", "processes")]
    [InlineData("text editor", "newdoc")]
    [InlineData("storage analyzer", "storage")]
    [InlineData("taskmgr", "processes")]
    [InlineData("services", "processes")]
    [InlineData("regedit", "registry")]
    [InlineData("registry", "registry")]
    [InlineData("eventvwr", "eventviewer")]
    [InlineData("event", "eventviewer")]
    [InlineData("perfmon", "performance")]
    [InlineData("notepad", "newdoc")]
    [InlineData("disk space", "storage")]
    [InlineData("remote connections", "connections")]
    [InlineData("rdp", "connections")]
    [InlineData("ssh", "connections")]
    [InlineData("settings", "settings")]
    [InlineData("pc settings", "pcsettings")]
    [InlineData("control panel", "pcsettings")]
    [InlineData("power plan", "pcsettings")]
    [InlineData("windows update", "pcsettings")]
    [InlineData("uninstall", "pcsettings")]
    [InlineData("printers", "pcsettings")]
    [InlineData("storage", "storage")]
    [InlineData("theme", "theme")]
    [InlineData("about", "about")]
    [InlineData("dark mode", "theme")]
    public void TypingAToolsNameFindsItFirst(string query, string expected)
        => Assert.Equal(expected, ToolSearchCatalog.Find(query, English()).First().Id);

    [Fact]
    public void EnglishNamesFindAToolInAnotherLanguage()
        => Assert.Equal("storage", ToolSearchCatalog.Find("storage analyzer", Entries("de-DE")).First().Id);

    [Fact]
    public void AnEmptyBoxListsTheToolsAndNotTheWindowCommands()
    {
        var ids = ToolSearchCatalog.Find("  ", English()).Select(entry => entry.Id).ToList();
        Assert.Equal("processes", ids[0]);
        foreach (string id in new[] { "performance", "storage", "registry", "eventviewer", "newdoc" }) Assert.Contains(id, ids);
        Assert.DoesNotContain("theme", ids);
    }

    [Fact]
    public void NonsenseFindsNothing()
        => Assert.Empty(ToolSearchCatalog.Find("zzqx", English()));

    [Theory]
    [InlineData("", 0)]          // an empty box starts with it
    [InlineData("regedit", 1)]   // text that names another tool leaves it last
    [InlineData("zzqx", 0)]
    [InlineData("search for files", 0)]
    public void TheFileSearchIsListedOnceWhateverIsTyped(string query, int place)
    {
        var entries = English();
        var ids = ToolSearchCatalog.WithFileSearch(query, ToolSearchCatalog.Find(query, entries), entries)
            .Select(entry => entry.Id).ToList();
        Assert.Single(ids, ToolSearchCatalog.FileSearch);
        Assert.Equal(place, ids.IndexOf(ToolSearchCatalog.FileSearch));
    }

    [Fact]
    public void EveryEntryHasANameAndAnIdOfItsOwn()
    {
        var strings = Strings("en-US");
        foreach (var item in ToolSearchCatalog.Items) Assert.True(strings.ContainsKey(item.LabelKey), item.LabelKey);
        Assert.Equal(ToolSearchCatalog.Items.Length, ToolSearchCatalog.Items.Select(item => item.Id).Distinct().Count());
    }

    // Thai texts carry invisible marks between their words, for the line breaks. Nobody types those.
    [Fact]
    public void AThaiNameMatchesWithoutItsWordMarks()
    {
        static int Score(string typed, string name) =>
            CommandSearch.ScoreText(CommandSearch.Normalize(typed), CommandSearch.Normalize(name));

        Assert.True(Score("แก้ไขเอกสาร", "แก้ไขเอกสาร") > 0);
        Assert.Equal(Score("แก้ไขเอกสาร", "แก้ไขเอกสาร"), Score("แก้ไขเอกสาร", "แก้ไข\u200Bเอกสาร"));
    }

    private static List<ToolSearchEntry> English() => Entries("en-US");

    private static List<ToolSearchEntry> Entries(string locale)
    {
        var strings = Strings(locale);
        var english = Strings("en-US");
        return ToolSearchCatalog.Items
            .Select(item => new ToolSearchEntry(item.Id, item.Group, strings[item.LabelKey], english[item.LabelKey], item.Keywords))
            .ToList();
    }

    private static Dictionary<string, string> Strings(string locale)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir != null && !File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) dir = dir.Parent;
        XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
        return XDocument.Load(Path.Combine(dir!.FullName, "Strings", locale + ".xaml")).Root!.Elements()
            .Where(element => element.Attribute(x + "Key") != null)
            .ToDictionary(element => element.Attribute(x + "Key")!.Value, element => element.Value);
    }
}
