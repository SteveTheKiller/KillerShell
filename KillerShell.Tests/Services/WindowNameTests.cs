using System.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What a window is called in the taskbar, Alt+Tab and Win+Tab.</summary>
public sealed class WindowNameTests
{
    // An administrator window says so first, because a taskbar button cuts off the end.
    private const string Shell = "PowerShell Terminal", Admin = "Escalated: {0}";

    [Theory]
    [InlineData("Invoices", "File Browser", false, null, "Invoices")]
    [InlineData("Performance", "Performance Monitor", false, null, "Performance")]
    [InlineData("setlist.txt", "Text Editor", false, null, "setlist.txt")]
    [InlineData("code", Shell, true, null, "code - PowerShell Terminal")]
    [InlineData("Performance", "Performance Monitor", false, Admin, "Escalated: Performance")]
    [InlineData("code", Shell, true, Admin, "Escalated: code - PowerShell Terminal")]
    [InlineData("{1} {", "File Browser", false, Admin, "Escalated: {1} {")]
    public void SaysWhatTheTabShows(string shown, string kind, bool terminal, string? admin, string expected)
        => Assert.Equal(expected, WindowName.Of(shown, kind, terminal, admin));

    [Theory]
    [InlineData("")]
    [InlineData("  \t ")]
    [InlineData("\r\n\0")]
    public void ANameWithNothingInItIsTheKindOfTab(string shown)
    {
        Assert.Equal("Search Results", WindowName.Of(shown, "Search Results", false, null));
        Assert.Equal(Shell, WindowName.Of(shown, Shell, true, null));
    }

    [Fact]
    public void AProgramsTextStaysOneHarmlessLine()
    {
        Assert.Equal("one two three - " + Shell, WindowName.Of("one\r\ntwo\t\u001b\u0007 \u0085three\0", Shell, true, null));
        // Drawn as it is, this would end in exe.png.
        Assert.Equal("photo<U+202E>gnp.exe", WindowName.Of("photo\u202Egnp.exe", "File Browser", false, null));
        Assert.Equal("a b", WindowName.Of("a\u2028\u2029b", "File Browser", false, null));
    }

    [Fact]
    public void ALongNameIsCutAndKeepsTheRest()
    {
        string name = WindowName.Of(new string('x', 5000), Shell, true, Admin);
        Assert.StartsWith("Escalated: x", name);
        Assert.EndsWith("x... - " + Shell, name);
        Assert.True(name.Length < 200, "The name has " + name.Length + " characters.");

        // Never half of a character that takes two.
        for (int before = 90; before < 130; before++)
        {
            string cut = WindowName.Of(new string('x', before) + string.Concat(Enumerable.Repeat("\U0001F3B8", 40)), "File Browser", false, null);
            for (int i = 0; i < cut.Length; i++)
                if (char.IsSurrogate(cut[i])) Assert.True(char.IsSurrogatePair(cut, i++), "Half a character was left at " + before + ".");
        }
        Assert.Equal(new string('x', 100), WindowName.Of(new string('x', 100), "File Browser", false, null));
    }
}
