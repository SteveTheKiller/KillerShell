using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public class FolderToTabTests
{
    /// <summary>Only Explorer's folder verb (a new window and one folder) goes to a window that is already open.</summary>
    [Fact]
    public void OnlyAFolderFromExplorerGoesToAnOpenWindow()
    {
        Assert.Equal(@"C:\Windows", FolderToTab.FolderOf(["--new-window", @"C:\Windows\."]));
        Assert.Equal(@"C:\", FolderToTab.FolderOf(["--new-window", @"C:\."]));
        Assert.Null(FolderToTab.FolderOf([@"C:\Windows\."]));                       // the session's own start
        Assert.Null(FolderToTab.FolderOf(["--new-window"]));                       // Ctrl+N
        Assert.Null(FolderToTab.FolderOf(["--new-window", "--cwd", @"C:\Windows"])); // a torn-out tab
        Assert.Null(FolderToTab.FolderOf(["--new-window", "--edit", @"C:\Windows\win.ini"]));
        Assert.Null(FolderToTab.FolderOf(["--new-window", @"C:\Windows", @"C:\Users"]));
        Assert.Null(FolderToTab.FolderOf(["--new-window", @"C:\NoSuchFolder\."]));
    }

    [Fact]
    public void TheFolderGoesOverAsATab()
        => Assert.Equal("--cwd \"C:\\Program Files\"", FolderToTab.Handoff(@"C:\Program Files"));
}
