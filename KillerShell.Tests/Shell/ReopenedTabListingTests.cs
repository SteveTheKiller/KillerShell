using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>A tab brought back with Ctrl+Shift+T has its files again, also those in an archive. One whose folder is gone says so.</summary>
[Trait("Category", "Window")]
public sealed class ReopenedTabListingTests
{
    [Fact]
    public Task AReopenedTabListsItsFilesOrSaysWhyNot() => RuntimeComponentProcess.Run(nameof(ReopenedTabListingScenario));
}

public static class ReopenedTabListingScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        string gone = Directory.CreateDirectory(Path.Combine(fixture.Root, "Gone")).FullName;
        string zip = Path.Combine(fixture.Root, "songs.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var text = new StreamWriter(archive.CreateEntry("set list.txt").Open())) text.Write("one");
        var pane = Thumbs.Open(fixture, fixture.Root);

        var closed = Open(KillerShell.Services.ArchiveProvider.Combine(zip, ""));
        ShellWindowFixture.PumpUntil(() => Lists(closed, "set list.txt"));
        var back = CloseAndReopen(closed);
        ShellWindowFixture.PumpUntil(() => Lists(back, "set list.txt"), diagnostic: () => back.CurrentFolder + ", rows " + back.Results.Count + ", " + back.StatusKey);

        closed = Open(gone);
        ShellWindowFixture.PumpUntil(() => closed.StatusKey == "Str_Status_Listed");
        back = CloseAndReopen(closed, () => Directory.Delete(gone));
        ShellWindowFixture.PumpUntil(() => back.StatusKey == "Str_Status_BadPath", diagnostic: () => back.CurrentFolder + ", " + back.StatusKey);

        // The tabs of the last session. Only the first is listed then, and the others when one goes to them.
        closed = Open(KillerShell.Services.ArchiveProvider.Combine(zip, ""));
        string saved = (string)TitlePathInputScenario.Invoke(window, "SerializeTabs", new System.Collections.Generic.List<SearchTab> { pane.Tabs[0], closed })!;
        int before = pane.Tabs.Count;
        TitlePathInputScenario.Invoke(window, "RestoreTabsInPane", pane, saved);
        Assert.Equal(before + 2, pane.Tabs.Count);
        var last = pane.Tabs[before + 1];
        Assert.Empty(last.Results);
        TitlePathInputScenario.Invoke(window, "ActivateTab", last, true);
        ShellWindowFixture.PumpUntil(() => Lists(last, "set list.txt"), diagnostic: () => last.CurrentFolder + ", rows " + last.Results.Count + ", " + last.StatusKey);

        SearchTab Open(string folder)
        {
            window.NewTab_Click(window, new System.Windows.RoutedEventArgs());
            window.GoToFolder(folder);
            ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == folder);
            return pane.Active;
        }
        SearchTab CloseAndReopen(SearchTab tab, System.Action? between = null)
        {
            window.CloseTab(tab);
            ShellWindowFixture.PumpUntil(() => !pane.Tabs.Contains(tab));
            between?.Invoke();
            window.ReopenClosedTab();
            Assert.NotSame(tab, pane.Active);
            Assert.Equal(tab.CurrentFolder, pane.Active.CurrentFolder);
            return pane.Active;
        }
        static bool Lists(SearchTab tab, string name) => tab.Results.Any(row => row.FileName == name);
    }
}
