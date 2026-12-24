using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>An open branch of the folder tree has the picture of an open folder, in every pack that has one.</summary>
public sealed class OpenFolderTests
{
    [Fact]
    public Task AnOpenBranchHasAnOpenFolder() => RuntimeComponentProcess.Run(nameof(OpenFolderScenario), 60000);

    [Fact]
    public Task WithoutAPictureItKeepsTheClosedOne() => RuntimeComponentProcess.Run(nameof(NoOpenFolderScenario), 60000);
}

public static class OpenFolderScenario
{
    public static void Run() => OpenFolders.With(true, open =>
    {
        // The made-up PC of the demo mode: code has folders in it, traefik has none.
        var plain = new FolderNode(@"C:\Users\Demo\code", "code", mayHaveChildren: true);
        var closed = plain.Icon;
        Assert.Equal("folder_icon.png", OpenFolders.FileOf(closed));
        var heard = new List<string?>();
        plain.PropertyChanged += (_, e) => heard.Add(e.PropertyName);

        plain.IsExpanded = true;
        Assert.Same(open, plain.Icon);
        Assert.Contains(nameof(FolderNode.Icon), heard);
        plain.LoadChildrenAsync().Wait(0);
        Views.Pump(300);
        Assert.NotEmpty(plain.Children);
        Assert.Same(open, plain.Icon);

        heard.Clear();
        plain.IsExpanded = false;
        Assert.Same(closed, plain.Icon);
        Assert.Contains(nameof(FolderNode.Icon), heard);

        // Nothing in it, so nothing is open.
        var leaf = new FolderNode(@"C:\Users\Demo\code\homelab\traefik", "traefik", mayHaveChildren: true) { IsExpanded = true };
        heard.Clear();
        leaf.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
        leaf.LoadChildrenAsync().Wait(0);
        Views.Pump(300);
        Assert.Empty(leaf.Children);
        Assert.Same(closed, leaf.Icon);
        Assert.Contains(nameof(FolderNode.Icon), heard);

        // The last folder in it is deleted while it is open, and a new one is made.
        plain.IsExpanded = true;
        heard.Clear();
        plain.ReconcileChildrenAsync([], deep: false).Wait(0);
        Assert.Same(closed, plain.Icon);
        Assert.Contains(nameof(FolderNode.Icon), heard);
        heard.Clear();
        plain.ReconcileChildrenAsync([new FolderNode(@"C:\Users\Demo\code\new", "new", mayHaveChildren: false)], deep: false).Wait(0);
        Assert.Same(open, plain.Icon);
        Assert.Contains(nameof(FolderNode.Icon), heard);

        // Places with a picture of their own keep it.
        foreach (var (path, picture) in new[] { (@"C:\Users\Demo\Documents", "documents_folder_icon.png"), (@"C:\Users\Demo", "home_folder_icon.png"), (@"C:\", "drive_icon.png") })
        {
            var place = new FolderNode(path, path, mayHaveChildren: true) { IsExpanded = true };
            Assert.Equal(picture, OpenFolders.FileOf(place.Icon));
        }
    });
}

public static class NoOpenFolderScenario
{
    public static void Run() => OpenFolders.With(false, _ =>
    {
        var plain = new FolderNode(@"C:\Users\Demo\code", "code", mayHaveChildren: true) { IsExpanded = true };
        Assert.Equal("folder_icon.png", OpenFolders.FileOf(plain.Icon));
    });
}

internal static class OpenFolders
{
    /// <summary>Runs with a stand-in for the open folder, or with a pack that has none.</summary>
    internal static void With(bool drawn, Action<ImageSource> check)
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            FolderColors.Saved = _ => null;
            var open = BitmapSource.Create(1, 1, 96, 96, PixelFormats.Bgra32, null, new byte[4], 4);
            open.Freeze();
            var real = IconCache.Load;
            IconCache.Load = name => name.EndsWith("open_folder_icon", StringComparison.Ordinal) ? drawn ? open : null : real(name);
            MainWindow.DemoMode = true;
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            check(open);
        }
        finally
        {
            MainWindow.DemoMode = false;
            app.Shutdown();
        }
    }

    internal static string FileOf(ImageSource? picture) => Path.GetFileName(BinPictureScenario.FileOf(picture));
}
