using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>A file picked in one pane, with its preview open, stays picked while another pane moves from folder to folder.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class DetailsAcrossPanesTests
{
    [Fact]
    public Task AnotherPaneChangingFolderLeavesThePreviewAlone()
        => RuntimeComponentProcess.Run(nameof(DetailsAcrossPanesScenario), 90000);
}

public static class DetailsAcrossPanesScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string>
        {
            ["DetailsPaneOpenL"] = "1", ["ResultsViewL"] = "2", ["ResultsViewR"] = "2",   // the details view, with date headings
        });
        var window = fixture.Window;
        window.Width = 1400;
        window.Height = 800;
        string Folder(string name, params string[] files)
        {
            string path = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(path);
            foreach (string file in files) File.WriteAllText(Path.Combine(path, file), "# " + file);
            return path;
        }
        string notes = Folder("Notes", "draft.md", "other.md");
        string pictures = Folder("Pictures", "one.txt");
        string site = Folder("Site", "index.txt", "two.txt");

        var left = (FilePane)window.FindName("LeftPane");
        window.FocusPane(left);
        window.GoToFolder(notes);
        ShellWindowFixture.PumpUntil(() => left.Active.Results.Count == 2);
        left.ResultsList.SelectedItem = left.Active.Results.Single(row => row.FileName == "draft.md");
        ShellWindowFixture.PumpUntil(() => left.DetailsNameText.Text == "draft.md");
        Assert.NotEmpty(System.Windows.Data.CollectionViewSource.GetDefaultView(left.Active.Results).Groups?.Cast<object>() ?? Enumerable.Empty<object>());

        window.SplitPane();
        var right = window.Pane;   // the new pane has the focus
        Assert.NotSame(left, right);
        foreach (string folder in new[] { pictures, site })
        {
            window.FocusPane(right);
            window.GoToFolder(folder);
            ShellWindowFixture.PumpUntil(() => right.Active.CurrentFolder == folder && right.Active.Results.Count == Directory.GetFiles(folder).Length);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            ShellWindowFixture.PumpUntil(() => waited.ElapsedMilliseconds > 500);   // anything the move sets off has run
            string? picked = (left.ResultsList.SelectedItem as SearchResult)?.FileName;
            Assert.True(picked == "draft.md" && left.DetailsNameText.Text == "draft.md" && left.DetailsEmptyText.Visibility != Visibility.Visible,
                $"After the other pane went to {Path.GetFileName(folder)}, the left pane has {picked ?? "nothing"} picked and its strip shows '{left.DetailsNameText.Text}'.");
        }

        // A click back in the left pane finds the file still picked.
        left.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.PreviewMouseDownEvent });
        var back = System.Diagnostics.Stopwatch.StartNew();
        ShellWindowFixture.PumpUntil(() => back.ElapsedMilliseconds > 1000);
        Assert.Same(left, window.Pane);
        string? kept = (left.ResultsList.SelectedItem as SearchResult)?.FileName;
        Assert.True(kept == "draft.md" && left.DetailsNameText.Text == "draft.md" && left.DetailsEmptyText.Visibility != Visibility.Visible,
            $"Back in the left pane, {kept ?? "nothing"} is picked and its strip shows '{left.DetailsNameText.Text}'.");
    }
}
