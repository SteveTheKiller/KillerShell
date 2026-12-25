using System.Collections.Generic;
using System.Threading.Tasks;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>An open branch of the folder tree has the picture of an open folder, in the color picked.</summary>
public sealed class OpenFolderTests
{
    [Fact]
    public Task AnOpenBranchHasAnOpenFolder() => RuntimeComponentProcess.Run(nameof(OpenFolderScenario), 60000);
}

public static class OpenFolderScenario
{
    private const string Closed = "blue_folder_icon", Open = "blue_open_folder_icon";

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            FolderColors.Saved = _ => "Blue";
            MainWindow.DemoMode = true;
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);

            // The made-up PC of the demo mode: code has folders in it, traefik has none.
            var plain = new FolderNode(@"C:\Users\Demo\code", "code", mayHaveChildren: true);
            Assert.Equal(Closed, PictureName.Of(plain.Icon));
            var heard = new List<string?>();
            plain.PropertyChanged += (_, e) => heard.Add(e.PropertyName);

            plain.IsExpanded = true;
            Assert.Equal(Open, PictureName.Of(plain.Icon));
            Assert.Contains(nameof(FolderNode.Icon), heard);
            plain.LoadChildrenAsync().Wait(0);
            Views.Pump(300);
            Assert.NotEmpty(plain.Children);
            Assert.Equal(Open, PictureName.Of(plain.Icon));

            heard.Clear();
            plain.IsExpanded = false;
            Assert.Equal(Closed, PictureName.Of(plain.Icon));
            Assert.Contains(nameof(FolderNode.Icon), heard);

            // Nothing in it, so nothing is open.
            var leaf = new FolderNode(@"C:\Users\Demo\code\homelab\traefik", "traefik", mayHaveChildren: true) { IsExpanded = true };
            heard.Clear();
            leaf.PropertyChanged += (_, e) => heard.Add(e.PropertyName);
            leaf.LoadChildrenAsync().Wait(0);
            Views.Pump(300);
            Assert.Empty(leaf.Children);
            Assert.Equal(Closed, PictureName.Of(leaf.Icon));
            Assert.Contains(nameof(FolderNode.Icon), heard);

            // The last folder in it is deleted while it is open, and a new one is made.
            plain.IsExpanded = true;
            heard.Clear();
            plain.ReconcileChildrenAsync([], deep: false).Wait(0);
            Assert.Equal(Closed, PictureName.Of(plain.Icon));
            Assert.Contains(nameof(FolderNode.Icon), heard);
            heard.Clear();
            plain.ReconcileChildrenAsync([new FolderNode(@"C:\Users\Demo\code\new", "new", mayHaveChildren: false)], deep: false).Wait(0);
            Assert.Equal(Open, PictureName.Of(plain.Icon));
            Assert.Contains(nameof(FolderNode.Icon), heard);

            // Places with a picture of their own keep it.
            foreach (var (path, picture) in new[] { (@"C:\Users\Demo\Documents", "blue_documents_folder_icon"), (@"C:\Users\Demo", "blue_home_folder_icon"), (@"C:\", "drive_icon") })
            {
                var place = new FolderNode(path, path, mayHaveChildren: true) { IsExpanded = true };
                Assert.Equal(picture, PictureName.Of(place.Icon));
            }

            // 98SE has a drawing of its own.
            ThemeManager.LoadDict(Theme.SE98, Accent.Blue);
            Assert.Equal("98/open_folder_icon", PictureName.Of(plain.Icon));
            plain.IsExpanded = false;
            Assert.Equal("98/folder_icon", PictureName.Of(plain.Icon));
        }
        finally
        {
            MainWindow.DemoMode = false;
            app.Shutdown();
        }
    }
}
