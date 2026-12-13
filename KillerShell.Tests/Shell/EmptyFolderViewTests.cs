using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>A folder that was empty when it opened lays out the files that arrive later like any other folder.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class EmptyFolderViewTests
{
    [Fact]
    public Task FilesThatArriveLaterFillTheRow()
        => RuntimeComponentProcess.Run(nameof(EmptyFolderViewScenario), 60000);
}

public static class EmptyFolderViewScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "1" });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        window.Width = 1100;
        window.Height = 640;
        string empty = Path.Combine(fixture.Root, "Empty");
        Directory.CreateDirectory(empty);
        window.GoToFolder(empty);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == empty && pane.Active.StatusKey == "Str_Status_Listed");
        Views.Pump(500);

        File.WriteAllText(Path.Combine(empty, "First.txt"), "1");
        File.WriteAllText(Path.Combine(empty, "Second.txt"), "2");
        ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 2);
        Views.Pump(500);
        Point[] places = Places(pane);
        Assert.Equal(places[0].Y, places[1].Y);
        Assert.NotEqual(places[0].X, places[1].X);

        // Details view still has its date heading, and the icons come back without it.
        window.ViewDetails_Click(window, new RoutedEventArgs());
        Views.Pump(500);
        Assert.True(pane.ResultsList.IsGrouping);
        Assert.Single(pane.ResultsList.GroupStyle);
        window.ViewIcons_Click(window, new RoutedEventArgs());
        Views.Pump(500);
        places = Places(pane);
        Assert.Equal(places[0].Y, places[1].Y);
    }

    private static Point[] Places(FilePane pane)
        => [.. Enumerable.Range(0, 2).Select(i => ((FrameworkElement)pane.ResultsList.ItemContainerGenerator.ContainerFromIndex(i)).TranslatePoint(new Point(), pane.ResultsList))];
}
