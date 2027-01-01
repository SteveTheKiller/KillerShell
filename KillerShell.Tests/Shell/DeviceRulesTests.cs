using System.Linq;
using System.Reflection;
using System.Windows;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

/// <summary>What the window decides about a phone or camera by itself. Nothing here talks to one.</summary>
public sealed class DeviceRulesTests
{
    private const string Photo = @":Device:\Phone\Internal storage\DCIM\IMG_1.jpg";

    [Theory]
    [InlineData(@":Device:\Phone\Internal storage\DCIM", @":Device:\Phone\Internal storage")]
    [InlineData(@":Device:\Phone\Internal storage", @":Device:\Phone")]
    [InlineData(@":Device:\Phone", MainWindow.ThisPc)]
    public void UpClimbsTheDeviceAndThenReachesThisPc(string folder, string parent) => Assert.Equal(parent, MainWindow.ParentOf(folder));

    [Theory]
    [InlineData(@"Phone\Internal storage\DCIM", @":Device:\Phone\Internal storage\DCIM")]   // what the address row shows
    [InlineData("phone", @":Device:\Phone")]
    [InlineData("Holiday", @":Device:\Phone\Internal storage\DCIM\Holiday")]
    [InlineData("Holiday/Beach/", @":Device:\Phone\Internal storage\DCIM\Holiday\Beach")]
    [InlineData("..", @":Device:\Phone\Internal storage")]
    [InlineData(@"..\..\SD card", @":Device:\Phone\SD card")]
    [InlineData(@"\SD card", @":Device:\Phone\SD card")]
    [InlineData(@"..\..\..", MainWindow.ThisPc)]
    [InlineData(@"C:\Windows", @"C:\Windows")]
    [InlineData(@"\\NAS\Music", @"\\NAS\Music")]
    public void AnAddressTypedOnADeviceIsOnTheDevice(string typed, string folder)
        => Assert.Equal(folder, AddressTarget.ResolveTyped(typed, @":Device:\Phone\Internal storage\DCIM"));

    [Fact]
    public void ADeviceIsAPlaceThatIsListedAndNeverLookedForOnDisk()
    {
        Assert.True(MainWindow.IsPlaceSentinel(@":Device:\Phone"));
        Assert.True(MainWindow.IsListingOnly(@":Device:\Phone\Internal storage\DCIM"));
        Assert.False(MainWindow.IsPlaceSentinel(@"C:\Device\Phone"));
    }

    [Fact]
    public void ARowShowsThePathWithoutTheMarkerInFront()
        => Assert.Equal(@"Phone\Internal storage\DCIM\IMG_1.jpg", new SearchResult { FilePath = Photo }.ShownPath);

    [Theory]
    [InlineData(Photo)]
    [InlineData(@":Device:\Phone\Internal storage\DCIM\clip.mp4")]
    public void NothingIsReadFromTheDeviceToDrawARow(string file)
    {
        Assert.False(IconCache.IsPhoto(file, false));
        Assert.False(FileThumbnails.Wanted(file, false, 256));
    }

    /// <summary>Every command the file list has, so a new one is refused on a device until somebody decides otherwise.</summary>
    [Fact]
    public void OnlyCommandsThatGoThroughTheDeviceRunOnOne()
    {
        string[] commands = [.. typeof(MainWindow).GetMethods(BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)
            .Where(method => method.Name.StartsWith("Menu") && method.Name.EndsWith("_Click")
                             && method.GetParameters().Select(each => each.ParameterType).SequenceEqual([typeof(object), typeof(RoutedEventArgs)]))
            .Select(method => method.Name)];
        Assert.Contains("MenuCut_Click", commands);
        Assert.Contains("MenuCopyHash_Click", commands);
        Assert.Equal(
            ["MenuCopyFolder_Click", "MenuCopyName_Click", "MenuCopyPath_Click", "MenuCopy_Click", "MenuDelete_Click", "MenuNewFolder_Click", "MenuOpenNewTab_Click", "MenuOpenShift_Click", "MenuOpen_Click", "MenuPaste_Click", "MenuRename_Click"],
            commands.Where(MainWindow.WorksOnDevice).OrderBy(name => name, System.StringComparer.Ordinal));
    }

    [Fact]
    public void DevicePathsSurviveTheClipboardAndNothingElseIsTakenForThem()
    {
        Assert.Equal([Photo], MainWindow.DevicePathsIn(MainWindow.DeviceData([Photo])));
        Assert.Empty(MainWindow.DevicePathsIn(MainWindow.DeviceData([@"C:\Windows", @":Device:\Phone"])));
        Assert.Empty(MainWindow.DevicePathsIn(new DataObject(DataFormats.FileDrop, new[] { @"C:\Windows" })));
        Assert.Empty(MainWindow.DevicePathsIn(null));
    }
}
