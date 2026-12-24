using System.Linq;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

/// <summary>Names that shortcuts, pinned commands, the taskbar's own cards and KillerMCP open Settings by. Whatever the sorting, they go on working.</summary>
public sealed class SettingsMapTests
{
    [Theory]
    [InlineData("general", "Str_Settings_General")]
    [InlineData("wifi", "Str_Perf_Network")]
    [InlineData("network", "Str_Perf_Network")]
    [InlineData("bluetooth", "Str_Pc_Bluetooth")]
    [InlineData("background", "Str_Set_Appearance")]
    [InlineData("colors", "Str_Set_Appearance")]
    [InlineData("animations", "Str_Set_Appearance")]
    [InlineData("taskbar", "Str_Settings_Taskbar")]
    [InlineData("taskbarlook", "Str_Settings_Taskbar")]
    [InlineData("clipboard", "Str_Settings_Taskbar")]
    [InlineData("notifications", "Str_Tray_Notifications")]
    [InlineData("time", "Str_Pc_Time")]
    [InlineData("clock", "Str_Pc_Time")]
    [InlineData("display", "Str_Pc_DisplayPage")]
    [InlineData("night", "Str_Pc_DisplayPage")]
    [InlineData("sound", "Str_Pc_Sound")]
    [InlineData("mouse", "Str_Pc_MouseTouchpad")]
    [InlineData("keyboard", "Str_Pc_Keyboard")]
    [InlineData("printers", "Str_Pc_Printers")]
    [InlineData("power", "Str_Pc_Power")]
    [InlineData("storage", "Str_Pc_Storage")]
    [InlineData("installed", "Str_Pc_Installed")]
    [InlineData("apps", "Str_Pc_DefaultApps")]
    [InlineData("associations", "Str_Pc_DefaultApps")]
    [InlineData("startup", "Str_Pc_StartupApps")]
    [InlineData("access", "Str_Pc_Access")]
    [InlineData("privacy", "Str_Pc_Privacy")]
    [InlineData("update", "Str_Pc_Update")]
    [InlineData("about", "Str_Pc_About")]
    public void EveryNameOpensItsPartOnTheRightPage(string name, string entry)
    {
        Assert.Equal(name, SettingsMap.Part(name)!.Id);
        Assert.Equal(entry, SettingsMap.EntryOf(name).NameKey);
    }

    [Theory]
    [InlineData("POWER", "power")]
    [InlineData("input", "mouse")]   // one page until it became two
    [InlineData("nonsense", null)]
    [InlineData("", null)]
    public void ANameIsForgiving(string name, string? part) => Assert.Equal(part, SettingsMap.Part(name)?.Id);

    [Fact]
    public void EveryPartIsOnOnePageAndEveryEntryLooksDifferent()
    {
        Assert.Equal(SettingsMap.Parts.Select(part => part.Id).OrderBy(id => id), SettingsMap.Entries.SelectMany(entry => entry.Parts).OrderBy(id => id));
        Assert.Equal(21, SettingsMap.Entries.Count());
        Assert.Equal(21, SettingsMap.Entries.Select(entry => entry.Glyph).Distinct().Count());
        Assert.Equal(21, SettingsMap.Entries.Select(entry => entry.NameKey).Distinct().Count());
    }
}
