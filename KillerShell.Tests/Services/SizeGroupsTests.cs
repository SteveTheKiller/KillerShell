using System.Globalization;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The size groups are Explorer's: empty, then under 16 KB, 1 MB, 128 MB, 1 GB, 4 GB and over.</summary>
public sealed class SizeGroupsTests
{
    private const long KB = 1024, MB = 1024 * KB, GB = 1024 * MB;

    [Theory]
    [InlineData(0, SizeGroups.Empty)]
    [InlineData(1, SizeGroups.Tiny)]
    [InlineData(16 * KB - 1, SizeGroups.Tiny)]
    [InlineData(16 * KB, SizeGroups.Small)]
    [InlineData(MB, SizeGroups.Medium)]
    [InlineData(128 * MB, SizeGroups.Large)]
    [InlineData(GB, SizeGroups.Huge)]
    [InlineData(4 * GB, SizeGroups.Gigantic)]
    public void AFileLandsInItsGroup(long bytes, int expected)
        => Assert.Equal(expected, new SearchResult { FilePath = @"C:\a\b.bin", SizeBytes = bytes }.SizeGroup);

    [Fact]
    public void AFolderHasNoSizeToGroupBy()
        => Assert.Equal(GroupKeys.Unspecified, new SearchResult { FilePath = @"C:\a\b", IsDirectory = true }.SizeGroup);

    [Fact]
    public void ATypeGroupIsHeadedByTheTypeItself()
    {
        object heading = new GroupNameConverter().Convert("PDF Document", typeof(string), null!, CultureInfo.InvariantCulture);
        Assert.Contains("PDF Document", (string)heading);
    }

    [Fact]
    public void NoKeyIsSharedBetweenDatesAndSizes()
    {
        for (int key = SizeGroups.Empty; key <= SizeGroups.Gigantic; key++)
            Assert.StartsWith("Str_SizeGroup_", GroupKeys.ResourceKey(key));
        for (int key = DateGroups.Today; key <= DateGroups.LongAgo; key++)
            Assert.StartsWith("Str_DateGroup_", GroupKeys.ResourceKey(key));
        Assert.Equal("Str_Group_Unspecified", GroupKeys.ResourceKey(GroupKeys.Unspecified));
    }
}
