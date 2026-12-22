using System;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Features.About;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

// How KillerShell uses the kit's updater. The updater itself is tested in KillerUI.
[Collection("UpdateRelaunchArgument")]
public sealed class SelfFinishingUpdateTests
{
    [Fact]
    public void KillerShellFinishesItsOwnUpdates()
        => Assert.True(UpdateService.Target().FinishesItself);

    [Fact]
    public void TheUpdatedAppIsOpenedWithTheArgumentThatSkipsTheTrayWake()
    {
        try
        {
            TrayWake.UseForUpdateRelaunch();
            Assert.Equal("\"--no-tray-wake\"", new UpdateComputer().NormalArguments);
            Assert.False(TrayWake.IsPlainLaunch(["--no-tray-wake"]));
        }
        finally { UpdateService.RelaunchArgument = ""; }
    }

    [Fact]
    public void AFailedUpdatesIdIsNotOpenedAsAPath()
    {
        const string id = "0123456789abcdef0123456789abcdef";
        Assert.Equal([@"C:\Folder"], KillerShell.Shell.MainWindow.PathsIn(["--update-failed", id, @"C:\Folder"]));
    }

    [Fact]
    public void ValuesOfOtherSwitchesAreStillSkippedAndPathsKept()
        => Assert.Equal([@"C:\One", @"C:\Two.txt"], KillerShell.Shell.MainWindow.PathsIn(
            ["--new-window", @"C:\One", "--shell", "pwsh", "--cwd", @"C:\Work", "--terminal-profile", "x", "", "/demo", @"C:\Two.txt"]));
}
