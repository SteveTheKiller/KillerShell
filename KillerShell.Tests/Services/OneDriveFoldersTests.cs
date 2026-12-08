using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// The file dialog lists a OneDrive folder only while Explorer pins it in its navigation pane. KillerShell
// runs on .NET Framework, so its copy compares folders with its own trailing-separator trim.
public sealed class OneDriveFoldersTests
{
    [Theory]
    [InlineData(@"C:\Users\me\OneDrive", @"C:\Users\me\OneDrive\")]
    [InlineData(@"C:\Users\me\OneDrive", @"c:\users\ME\onedrive")]
    [InlineData(@"C:\", @"C:\")]
    [InlineData(@"C:\Users\me\OneDrive/", @"C:\Users\me\OneDrive")]
    public void TheSameFolderMatchesWithOrWithoutItsTrailingSeparatorAndInAnyCase(string a, string b)
    {
        Assert.True(OneDriveFolders.SameFolder(a, b));
    }

    [Theory]
    [InlineData(@"C:\Users\me\OneDrive", @"C:\Users\me\OneDrive - Work")]
    [InlineData(@"C:\", @"C:")]
    [InlineData(@"C:\Users\me\OneDrive", @"C:\Users\me\OneDrive\\")]
    public void DifferentFoldersDoNotMatch(string a, string b)
    {
        Assert.False(OneDriveFolders.SameFolder(a, b));
    }

    [Fact]
    public void OnlyAccountFoldersExplorerPinsAreShownOnceEachInAccountOrder()
    {
        var shown = OneDriveFolders.Shown(
            new[] { @"C:\Users\me\OneDrive - Work", @"C:\Users\me\OneDrive", @"C:\Users\me\OneDrive\", @"C:\Users\me\OneDrive - Old" },
            new[]
            {
                (@"C:\Users\me\OneDrive\", true),
                (@"C:\Users\me\OneDrive - Work", true),
                (@"C:\Users\me\OneDrive - Old", false),
            });
        Assert.Equal(new[] { @"C:\Users\me\OneDrive - Work", @"C:\Users\me\OneDrive" }, shown);
    }
}
