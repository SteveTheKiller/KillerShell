using System.IO;
using System.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>
/// A drive, a computer or a share is listed like a folder but is never deleted, moved or renamed like one. The only whole place
/// used here for a real call is a share that doesn't exist, on this computer's own loopback address.
/// </summary>
public sealed class WholeDriveTests
{
    private const string NoSuchShare = @"\\127.0.0.1\ks-no-such-share";

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:")]
    [InlineData(@"C:\folder\..")]
    [InlineData(@"\\server")]
    [InlineData(@"\\server\")]
    [InlineData(@"\\server\share")]
    [InlineData(@"\\server\share\")]
    [InlineData(@"\\?\C:\")]
    public void ADriveAComputerAndAShareAreWhole(string path) => Assert.True(FileOps.IsWhole(path));

    [Theory]
    [InlineData(@"C:\folder")]
    [InlineData(@"C:\folder\")]
    [InlineData(@"\\server\share\folder")]
    [InlineData(@"\\?\C:\folder")]
    [InlineData("")]
    public void AFolderInsideOneIsNot(string path) => Assert.False(FileOps.IsWhole(path));

    [Fact]
    public void AWholeShareIsRefusedBeforeAnythingIsTouched()
    {
        var deleted = FileOps.Delete([NoSuchShare], _ => { }, CancellationToken.None);
        Assert.Equal(0, deleted.Succeeded);
        Assert.Equal((NoSuchShare, FileOps.WholeReason), Assert.Single(deleted.Failed));

        var moved = FileOps.CopyOrMove([NoSuchShare], Path.GetTempPath(), move: true, _ => ConflictChoice.Skip, _ => { }, CancellationToken.None);
        Assert.Equal((NoSuchShare, FileOps.WholeReason), Assert.Single(moved.Failed));

        Assert.Equal(FileOps.WholeReason, FileOps.Rename(NoSuchShare, "other"));
    }
}
