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
            // The details view with date headings, both preview strips open and the folder tree showing.
            ["DetailsPaneOpenL"] = "1", ["DetailsPaneOpenR"] = "1", ["ResultsViewL"] = "2", ["ResultsViewR"] = "2",
            ["TreePanelOpen"] = "1", ["FoldersOnTop"] = "1",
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
        // Both panes start in the same folder, and the right one goes down into a folder inside it.
        string home = Folder("Home", "draft.md", "other.md");
        string trip = Folder(Path.Combine("Home", "Trip"), "beach.txt", "tower.txt");
        string site = Folder("Site", "index.txt", "two.txt");

        var left = (FilePane)window.FindName("LeftPane");
        window.FocusPane(left);
        window.GoToFolder(home);
        ShellWindowFixture.PumpUntil(() => left.Active.Results.Count == 3);

        window.SplitPane();
        var right = window.Pane;   // the new pane has the focus
        Assert.NotSame(left, right);
        window.GoToFolder(home);
        ShellWindowFixture.PumpUntil(() => right.Active.CurrentFolder == home && right.Active.Results.Any(row => row.FileName == "Trip"));

        // The file is picked with a click, which puts the focus back in the left pane.
        var picks = new List<string>();
        left.ResultsList.SelectionChanged += (_, e) => picks.Add(
            "+" + string.Join(",", e.AddedItems.OfType<SearchResult>().Select(r => r.FileName)) +
            " -" + string.Join(",", e.RemovedItems.OfType<SearchResult>().Select(r => r.FileName)) +
            (e.RemovedItems.Count > 0 ? " at " + new System.Diagnostics.StackTrace().ToString().Replace("\r\n", " | ").Substring(0, 1500) : ""));
        // A raised press focuses the pane but does not pick the row, which takes real mouse input, so the pick is set.
        Click(RowOf(left, "draft.md"), 1);
        left.ResultsList.SelectedItem = left.Active.Results.Single(r => r.FileName == "draft.md");
        ShellWindowFixture.PumpUntil(() => left.DetailsNameText.Text == "draft.md", diagnostic: () =>
            $"picked={(left.ResultsList.SelectedItem as SearchResult)?.FileName ?? "nothing"} strip='{left.DetailsNameText.Text}' empty={left.DetailsEmptyText.Visibility} focus={(window.Pane == left ? "left" : "right")} open={left.DetailsPaneOpen} picks=[{string.Join(" ; ", picks)}]");
        Assert.Same(left, window.Pane);
        Assert.NotEmpty(System.Windows.Data.CollectionViewSource.GetDefaultView(left.Active.Results).Groups?.Cast<object>() ?? Enumerable.Empty<object>());

        // Whatever unpicks the file or re-lists the folder says where it was called from.
        var trail = new List<string>();
        left.ResultsList.SelectionChanged += (_, e) =>
        {
            if (e.RemovedItems.OfType<SearchResult>().Any(r => r.FileName == "draft.md"))
                trail.Add("draft.md was unpicked at\n" + new System.Diagnostics.StackTrace());
        };
        left.Active.Results.CollectionChanged += (_, e) =>
        {
            if (e.Action == System.Collections.Specialized.NotifyCollectionChangedAction.Reset)
                trail.Add("the left listing was cleared at\n" + new System.Diagnostics.StackTrace());
        };
        string Trail() => trail.Count == 0 ? "" : "\n" + string.Join("\n", trail.Take(2));

        foreach (string folder in new[] { trip, site })
        {
            if (folder == trip)
            {
                // A double-click on a folder in the other pane, through the row itself.
                // The first press focuses the pane, which re-lists it, so the second goes to the row as it is now.
                Click(RowOf(right, "Trip"), 1);
                right.ResultsList.SelectedItem = right.Active.Results.Single(r => r.FileName == "Trip");
                Click(RowOf(right, "Trip"), 2);
            }
            else
            {
                window.FocusPane(right);
                window.GoToFolder(folder);
            }
            ShellWindowFixture.PumpUntil(() => right.Active.CurrentFolder == folder && right.Active.Results.Count == Directory.GetFiles(folder).Length);
            var waited = System.Diagnostics.Stopwatch.StartNew();
            ShellWindowFixture.PumpUntil(() => waited.ElapsedMilliseconds > 500);   // anything the move sets off has run
            string? picked = (left.ResultsList.SelectedItem as SearchResult)?.FileName;
            Assert.True(picked == "draft.md" && left.DetailsNameText.Text == "draft.md" && left.DetailsEmptyText.Visibility != Visibility.Visible,
                $"After the other pane went to {Path.GetFileName(folder)}, the left pane has {picked ?? "nothing"} picked and its strip shows '{left.DetailsNameText.Text}'.{Trail()}");
        }

        // A click back in the left pane finds the file still picked.
        left.RaiseEvent(Press(1));
        var back = System.Diagnostics.Stopwatch.StartNew();
        ShellWindowFixture.PumpUntil(() => back.ElapsedMilliseconds > 1000);
        Assert.Same(left, window.Pane);
        string? kept = (left.ResultsList.SelectedItem as SearchResult)?.FileName;
        Assert.True(kept == "draft.md" && left.DetailsNameText.Text == "draft.md" && left.DetailsEmptyText.Visibility != Visibility.Visible,
            $"Back in the left pane, {kept ?? "nothing"} is picked and its strip shows '{left.DetailsNameText.Text}'.{Trail()}");
    }

    /// <summary>A left-button press, the first or second of a double-click. WPF sets the click count only from real input.</summary>
    private static System.Windows.Input.MouseButtonEventArgs Press(int clicks, RoutedEvent? routed = null)
    {
        var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, System.Environment.TickCount, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = routed ?? UIElement.PreviewMouseDownEvent };
        typeof(System.Windows.Input.MouseButtonEventArgs).GetProperty("ClickCount")!.GetSetMethod(nonPublic: true)!.Invoke(press, [clicks]);
        return press;
    }

    /// <summary>
    /// One click on <paramref name="target"/> the way the mouse delivers it: the press tunnels down and bubbles back up as one
    /// event, so a handler that takes the preview keeps it from the row below, and then the release does the same.
    /// </summary>
    private static void Click(FrameworkElement target, int clicks)
    {
        foreach (var (preview, bubble) in new[] { (UIElement.PreviewMouseDownEvent, UIElement.MouseDownEvent), (UIElement.PreviewMouseUpEvent, UIElement.MouseUpEvent) })
        {
            var args = Press(clicks, preview);
            target.RaiseEvent(args);
            args.RoutedEvent = bubble;
            target.RaiseEvent(args);
        }
        var pause = System.Diagnostics.Stopwatch.StartNew();
        ShellWindowFixture.PumpUntil(() => pause.ElapsedMilliseconds > 100);   // what the click sets off runs before the next one
    }

    /// <summary>The row of <paramref name="name"/> in <paramref name="pane"/>'s list: the part of it that takes the clicks.</summary>
    private static FrameworkElement RowOf(FilePane pane, string name)
    {
        var row = pane.Active.Results.Single(r => r.FileName == name);
        FrameworkElement? found = null;
        ShellWindowFixture.PumpUntil(() =>
        {
            pane.ResultsList.ScrollIntoView(row);
            pane.ResultsList.UpdateLayout();
            found = pane.ResultsList.ItemContainerGenerator.ContainerFromItem(row) is DependencyObject item
                ? Below(item).OfType<System.Windows.Controls.Border>().FirstOrDefault(border => Equals(border.Tag, row.FilePath))
                : null;
            return found != null;
        });
        return found!;

        static IEnumerable<DependencyObject> Below(DependencyObject parent)
        {
            for (int i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = System.Windows.Media.VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var deeper in Below(child)) yield return deeper;
            }
        }
    }
}
