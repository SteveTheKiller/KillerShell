using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>What KillerShell decides about the network by itself. Nothing here talks to a computer or maps a drive.</summary>
public sealed class WindowsNetworkTests
{
    [Theory]
    [InlineData(@"\\NAS", @"\\NAS")]
    [InlineData(@"\\NAS\", @"\\NAS")]
    [InlineData("//NAS", @"\\NAS")]
    [InlineData(@"\\192.168.1.20", @"\\192.168.1.20")]
    [InlineData(@"\\NAS\Music", null)]
    [InlineData(@"\\", null)]
    [InlineData(@"\\?", null)]
    [InlineData(@"\\.", null)]
    [InlineData(@"\\wsl.localhost", null)]
    [InlineData(@"\\wsl$\", null)]
    [InlineData("::{025A5937-A6BE-4686-A844-36FE4BEC8B6D}", null)]
    [InlineData(@"C:\", null)]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void AComputerIsANameWithNoShareAfterIt(string? path, string? computer) => Assert.Equal(computer, WindowsNetwork.ComputerOf(path));

    [Theory]
    [InlineData("Music", 0u, true)]
    [InlineData("Scratch", 0x40000000u, true)]    // a share that goes away with the next restart
    [InlineData("C$", 0x80000000u, false)]
    [InlineData("IPC$", 0x80000003u, false)]
    [InlineData("Backup$", 0u, false)]            // hidden by whoever shared it
    [InlineData("Printer", 1u, false)]
    public void OnlyFoldersSharedForPeopleAreListed(string name, uint type, bool shown) => Assert.Equal(shown, WindowsNetwork.IsForPeople(name, type));

    [Fact]
    public void TheHighestFreeLetterComesFirst()
    {
        var free = WindowsNetwork.FreeLetters([@"C:\", @"D:\", @"Z:\"], ["y"]);
        Assert.Equal("X:", free[0]);
        Assert.Equal("E:", free[free.Count - 1]);
        Assert.DoesNotContain("Y:", free);   // a mapping that will be back at the next sign-in
        Assert.Equal(20, free.Count);
    }

    [Theory]
    [InlineData(@"\\NAS\Music", @"\\NAS\Music")]
    [InlineData(@"\\NAS\Music\Live\2019", @"\\NAS\Music")]
    [InlineData(@"\\NAS", null)]
    [InlineData(@"C:\Music", null)]
    [InlineData(@"\\wsl.localhost\Ubuntu\home", null)]
    public void AFolderBelongsToItsShare(string path, string? share) => Assert.Equal(share, WindowsNetwork.ShareOf(path));

    [Theory]
    [InlineData(@"\\NAS\Music\Live", @"\\NAS\Music")]
    [InlineData(@"\\NAS\Music", @"\\NAS")]
    [InlineData(@"\\NAS", MainWindow.NetworkPlace)]
    [InlineData(@"\\wsl.localhost\Ubuntu", MainWindow.ThisPc)]
    [InlineData(@"C:\", MainWindow.ThisPc)]
    [InlineData(MainWindow.NetworkPlace, null)]
    public void UpFromAShareIsItsComputerAndThenTheNetwork(string folder, string? parent) => Assert.Equal(parent, MainWindow.ParentOf(folder));

    [Theory]
    [InlineData(5, true)]
    [InlineData(1326, true)]
    [InlineData(0, false)]
    [InlineData(53, false)]
    public void OnlyARefusalAsksForAnAccount(int error, bool asks) => Assert.Equal(asks, WindowsNetwork.NeedsSignIn(error));
}
