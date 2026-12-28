using System;
using System.IO;
using System.Threading.Tasks;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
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

    // What Windows starts for a file: a double-click, "Open with" and its list of apps all run KillerShell.exe "<file>".
    // It used to come up as a second window with every tab of the first.
    [Fact]
    public void AFileFromWindowsGoesToTheOpenWindow()
        => Assert.Equal((true, "--edit \"C:\\Windows\\win.ini\"", 0), Start([@"C:\Windows\win.ini"], open: true));

    // The right-click entry "Open in KillerShell", and several things dropped on the app's icon.
    [Fact]
    public void ABareFolderAndSeveralPathsGoThereToo()
    {
        Assert.Equal((true, "--cwd \"C:\\Windows\"", 0), Start([@"C:\Windows\."], open: true));
        Assert.Equal((true, "--edit \"C:\\Windows\\win.ini\"|waits --cwd \"C:\\Users\"", 0), Start([@"C:\Windows\win.ini", @"C:\Users"], open: true));
    }

    // A window hidden in the notification area holds the tabs as well, so it is brought back and takes the file.
    [Fact]
    public void AHiddenWindowComesBackForAFile()
        => Assert.Equal((true, "--edit \"C:\\Windows\\win.ini\"", 1), Start([@"C:\Windows\win.ini"], open: false, hidden: true));

    [Fact]
    public void WithNoWindowTheLaunchGoesOnByItself()
        => Assert.Equal((false, "", 1), Start([@"C:\Windows\win.ini"], open: false));

    [Theory]
    [InlineData]                                                       // the taskbar or Start icon
    [InlineData("--new-window")]                                       // Ctrl+N
    [InlineData("--new-window", "--edit", @"C:\Windows\win.ini")]      // a torn-out document
    [InlineData("--demo", @"C:\Windows\win.ini")]
    [InlineData("--no-tray-wake")]                                     // after an update
    [InlineData(@"C:\NoSuchFile.txt")]
    public void NothingElseGoesOver(params string[] args) => Assert.Equal((false, "", 0), Start(args, open: true));

    [Fact]
    public void TheTerminalVerbGoesThereToo()
        => Assert.Equal((true, "--shell \"pwsh\" --cwd \"C:\\Windows\"", 0), Start(["--shell", "pwsh", "--cwd", @"C:\Windows\."], open: true));

    [Fact]
    public void AnAdministratorLaunchKeepsItsOwnWindow()
        => Assert.False(FolderToTab.TryHandOver([@"C:\Windows\win.ini"], elevated: true, (_, _) => true, () => true));

    private static (bool Taken, string Sent, int Woken) Start(string[] args, bool open, bool hidden = false)
    {
        var sent = new System.Collections.Generic.List<string>();
        int woken = 0;
        bool taken = FolderToTab.TryHandOver(args, elevated: false,
            (tab, patient) => { if (open) sent.Add(patient ? "waits " + tab : tab); return open; },
            () => { woken++; return open = hidden; });
        return (taken, string.Join("|", sent), woken);
    }

    [Fact]
    public void TheFolderGoesOverAsATab()
        => Assert.Equal("--cwd \"C:\\Program Files\"", FolderToTab.Handoff(@"C:\Program Files"));

    // Drawing waits for the graphics driver. When the driver hangs, a window that is already open can still take the folder.
    [Fact]
    public Task ALaunchThatHandsOverNeverStartsDrawing() => RuntimeComponentProcess.Run(nameof(HandOverScenario));

    [Fact]
    public void TheOpenWindowIsAskedBeforeAnythingIsDrawn()
    {
        string root = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(root, "KillerShell.csproj"))) root = Path.GetDirectoryName(root)!;
        string app = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));
        int draws = app.IndexOf("AppMainWindow.PublishGrainTile()", StringComparison.Ordinal);
        Assert.InRange(app.IndexOf("Services.TrayWake.ComesForward(e.Args)", StringComparison.Ordinal), 0, draws);
        Assert.InRange(app.IndexOf("Services.FolderToTab.TryHandOver(e.Args)", StringComparison.Ordinal), 0, draws);
    }
}
