using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Invert selection from the folder's card and the tool search. With KILLERSHELL_UI_EVIDENCE set, the card is saved as a picture.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class InvertSelectionTests
{
    [Fact]
    public Task TheOtherFilesArePicked()
        => RuntimeComponentProcess.Run(nameof(InvertSelectionScenario), 90000);
}

public static class InvertSelectionScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string>
        {
            ["ResultsViewL"] = "2", ["DetailsPaneOpenL"] = "1", ["DetailsPanePositionL"] = "right",
        });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var list = pane.ResultsList;
        string folder = Path.Combine(fixture.Root, "Letters");
        Directory.CreateDirectory(folder);
        foreach (string name in new[] { "a", "b", "c", "d" }) File.WriteAllText(Path.Combine(folder, name + ".txt"), name);
        window.Width = 1100;
        window.Height = 640;
        window.GoToFolder(folder);
        ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 4);

        list.SelectedItems.Clear();
        OpenCard(pane);
        Assert.DoesNotContain("invert", Tiles(list.ContextMenu).Select(tile => (string)tile.CommandParameter));

        list.SelectedItem = pane.Active.Results.Single(row => row.FileName == "b.txt");
        OpenCard(pane);
        Show(window, list.ContextMenu, "invert-card");
        Tiles(list.ContextMenu).Single(tile => (string)tile.CommandParameter == "invert").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        ShellWindowFixture.PumpUntil(() => list.SelectedItems.Count == 3);
        Assert.Equal(["a.txt", "c.txt", "d.txt"], Picked());
        Assert.StartsWith("3", pane.DetailsNameText.Text);

        window.BuildToolSearchEntries().Single(entry => entry.Id == "invert").Run!();
        Assert.Equal(["b.txt"], Picked());
        Assert.Equal("b.txt", pane.DetailsNameText.Text);

        string[] Picked() => [.. list.SelectedItems.Cast<SearchResult>().Select(row => row.FileName).OrderBy(name => name, StringComparer.Ordinal)];
    }

    internal static IEnumerable<Button> Tiles(ContextMenu menu) => CardMenus.Commands(menu).OfType<Button>();

    internal static void OpenCard(FilePane pane)
    {
        // WPF constructs these event arguments internally when input opens a context menu.
        var constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        // A pointer position means empty space here, because nothing is under it.
        pane.ResultsList.RaiseEvent((ContextMenuEventArgs)constructor.Invoke([pane.ResultsList, true, 1d, 1d]));
    }

    private static void Show(Window window, ContextMenu menu, string name)
    {
        menu.PlacementTarget = window;
        menu.IsOpen = true;
        DateTime end = DateTime.UtcNow.AddMilliseconds(600);
        ShellWindowFixture.PumpUntil(() => DateTime.UtcNow > end);
        Views.Save(menu, name);
        menu.IsOpen = false;
    }
}
