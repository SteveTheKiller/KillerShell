using System.Collections.Generic;
using System.Linq;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

/// <summary>Settings' search, with a German KillerShell whose texts are written out here.</summary>
public sealed class SettingsFinderTests
{
    private static readonly Dictionary<string, (string German, string English)> Texts = new()
    {
        ["Str_Set_Appearance"] = ("Darstellung", "Appearance"), ["Str_Pc_NightLight"] = ("Nachtmodus", "Night light"), ["Str_Pc_DisplayPage"] = ("Bildschirm", "Display"),
        ["Str_Pc_Wifi"] = ("WLAN", "Wi-Fi"), ["Str_Pc_Colors"] = ("Farben", "Colors"), ["Str_Taskbar_PartClock"] = ("Uhr", "Clock"), ["Str_Pc_Time"] = ("Datum und Uhrzeit", "Date and time"),
    };
    private static string German(string key) => Texts.TryGetValue(key, out var text) ? text.German : "";
    private static string English(string key) => Texts.TryGetValue(key, out var text) ? text.English : "";

    private static readonly SettingsHit[] Settings =
    [
        new(SettingsMap.Part("display")!, "Bildwiederholrate", "Bildschirm"),
        new(SettingsMap.Part("night")!, "Nachtmodus einschalten", "Bildschirm"),
    ];

    private static SettingsHit First(string typed) => SettingsFinder.Find(typed, Settings, German, English)[0];

    [Theory]
    [InlineData("nacht", "night", "Nachtmodus")]          // in KillerShell's language
    [InlineData("night light", "night", "Nachtmodus")]    // in English
    [InlineData("wifi", "wifi", "WLAN")]                  // by the name it opens with
    [InlineData("wallpaper", "background", "")]           // by a word nobody sees
    [InlineData("folder color", "general", "")]           // as Icon color was called before
    [InlineData("darstellung", "background", "Darstellung")]   // a page of several parts, at its top
    [InlineData("wiederhol", "display", "Bildwiederholrate")]  // a single setting
    [InlineData("bildwiederhohlrate", "display", "Bildwiederholrate")]
    public void ThePageOrSettingMeantComesFirst(string typed, string part, string name)
    {
        var hit = First(typed);
        Assert.Equal((part, name), (hit.Part.Id, hit.Name));
    }

    [Fact]
    public void AHitSaysWhichPageItIsOn()
    {
        Assert.Equal("Bildschirm", First("nacht").Under);
        Assert.Equal("", First("bildschirm").Under);
        Assert.Equal("Datum und Uhrzeit", First("uhr").Under);
    }

    [Theory]
    [InlineData("")]
    [InlineData("  ")]
    [InlineData("qqqq")]
    public void NothingIsFoundForNothing(string typed) => Assert.Empty(SettingsFinder.Find(typed, Settings, German, English));

    [Fact]
    public void EveryPartIsFoundByEveryNameItOpensBy()
        => Assert.All(SettingsMap.Parts, part => Assert.Contains(part, SettingsFinder.Find(part.Id, [], German, English).Select(hit => hit.Part)));
}
