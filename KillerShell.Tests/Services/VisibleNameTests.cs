using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class VisibleNameTests
{
    [Fact]
    public void RightToLeftOverrideIsShownAsAnEscape()
    {
        Assert.Equal("invoice<U+202E>fdp.exe", VisibleName.Escape("invoice\u202Efdp.exe"));
    }

    [Fact]
    public void EveryBidiControlIsEscaped()
    {
        Assert.Equal("<U+202A><U+202B><U+202C><U+202D><U+2066><U+2067><U+2068><U+2069><U+200E><U+200F><U+061C>",
            VisibleName.Escape("\u202A\u202B\u202C\u202D\u2066\u2067\u2068\u2069\u200E\u200F\u061C"));
    }

    [Fact]
    public void OrdinaryNamesAreUnchanged()
    {
        Assert.Equal("Résumé 2026 (final).pdf", VisibleName.Escape("Résumé 2026 (final).pdf"));
        Assert.Equal("שלום.txt", VisibleName.Escape("שלום.txt"));
    }

    [Fact]
    public void ListingLabelsShowTheEscape()
    {
        Assert.Equal("invoice<U+202E>fdp.exe", Nicknames.Label(null, "invoice\u202Efdp.exe"));
    }

    [Fact]
    public void ConfirmListsShowTheEscape()
    {
        Assert.Equal(@"C:\x\a<U+202E>txt.exe" + System.Environment.NewLine + @"C:\x\b.txt",
            VisibleName.PathList(new[] { "C:\\x\\a\u202Etxt.exe", @"C:\x\b.txt", @"C:\x\c.txt" }, 2));
    }
}
