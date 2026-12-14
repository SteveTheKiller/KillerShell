using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Tests.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// The columns read out of the files and the type and size headings, in a real window with real files and the real
/// helper process. With KILLERSHELL_UI_EVIDENCE set, each state is saved as a picture.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class ColumnsAndGroupsTests
{
    [Fact]
    public Task ColumnsFillSortAndGroupFromTheHeaderMenu()
        => RuntimeComponentProcess.Run(nameof(ColumnsAndGroupsScenario), 180000);
}

public static class ColumnsAndGroupsScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "Trip")).FullName;
        Directory.CreateDirectory(Path.Combine(folder, "Older"));
        Media.Photo(Path.Combine(folder, "Beach.jpg"), width: 1600, height: 1200);
        Media.Photo(Path.Combine(folder, "Tower.jpg"), orientation: 6, width: 800, height: 600);
        Media.Song(Path.Combine(folder, "Anthem.mp3"), "The Test Tones");
        File.WriteAllText(Path.Combine(folder, "Notes.txt"), "packing list");
        File.WriteAllBytes(Path.Combine(folder, "Map.pdf"), new byte[3 * 1024 * 1024]);
        File.WriteAllBytes(Path.Combine(folder, "Empty.txt"), []);

        var pane = Thumbs.Open(fixture, folder);
        window.Width = 1500;
        window.Height = 640;
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Views.Pump(300);
        var view = pane.ViewState;
        Assert.False(view.ShowsFacts);
        Assert.All(pane.Active.Results, row => Assert.True(row.FactsUnread, row.FileName + " was read with no column showing"));

        // The columns come from the menu on the headings.
        var menu = Menu(fixture, pane);
        foreach (string key in new[] { "Str_Details_Dimensions", "Str_Details_Duration", "Str_Col_Artist", "Str_Col_DateTaken" }) Item(window, menu, key).IsChecked = true;
        Views.Pump(400);
        Views.Save(menu, "columns-menu");
        menu.IsOpen = false;
        Until(() => pane.Active.Results.All(row => !row.FactsUnread), "the files were never read", () => Waiting(pane));
        Assert.Equal("1600 × 1200", Row(pane, "Beach.jpg").DimensionsLabel);
        Assert.Equal("600 × 800", Row(pane, "Tower.jpg").DimensionsLabel);
        Assert.Equal("The Test Tones", Row(pane, "Anthem.mp3").Artist);
        Assert.NotEmpty(Row(pane, "Anthem.mp3").DurationLabel);
        Assert.NotEmpty(Row(pane, "Beach.jpg").DateTakenLabel);
        Assert.Empty(Row(pane, "Notes.txt").DimensionsLabel);
        Views.Save((FrameworkElement)window.Content, "columns-details");

        // Largest picture first, and everything without a size after them by name.
        window.ColDimensions_Click(pane, new RoutedEventArgs());
        Until(() => Names(pane).SequenceEqual(["Older", "Beach.jpg", "Tower.jpg", "Anthem.mp3", "Empty.txt", "Map.pdf", "Notes.txt"]), "not in order of size in pixels", () => string.Join(", ", Names(pane)));
        Assert.NotEmpty(pane.ColDimensionsArrow.Text);

        // A browser's download is a picture only once it gets its real name.
        Media.Photo(Path.Combine(folder, "Late.jpg.part"), width: 2000, height: 1500);
        Until(() => pane.Active.Results.Any(row => row.FileName == "Late.jpg.part"), "the download never showed up");
        Views.Pump(500);
        File.Move(Path.Combine(folder, "Late.jpg.part"), Path.Combine(folder, "Late.jpg"));
        Until(() => Names(pane).ElementAtOrDefault(1) == "Late.jpg" && Row(pane, "Late.jpg").DimensionsLabel == "2000 × 1500", "the finished download was not read", () => string.Join(", ", Names(pane)));

        // Picking a grouping sorts by it, with the folders still first.
        menu = Menu(fixture, pane);
        Item(window, menu, "Str_GroupByType").IsChecked = true;
        menu.IsOpen = false;
        Views.Pump(500);
        Assert.Equal(5, pane.Active.SortIndex);
        Assert.Equal(ShellTypeNames.For(Path.Combine(folder, "Older"), true), Headings(pane).First());
        Assert.Contains(ShellTypeNames.For(Path.Combine(folder, "Beach.jpg"), false), Headings(pane));
        Views.Save((FrameworkElement)window.Content, "groups-type");

        // A pane split from this one shows the same columns but keeps its own sort.
        window.ColName_Click(pane, new RoutedEventArgs());
        Assert.Empty(Headings(pane));
        view.SetColumnWidth(9, 177);
        window.SplitPane();
        Views.Pump(800);
        var second = (FilePane)window.FindName("RightPane");
        Assert.True(second.ViewState.TypeGroups && second.ViewState.ArtistVisible);
        Assert.Equal(177, second.ViewState.GetColumnWidth(9));
        Assert.NotEqual(5, second.Active.SortIndex);
        ShellWindowFixture.ClosePane(window, second);
        Views.Pump(300);

        menu = Menu(fixture, pane);
        Item(window, menu, "Str_GroupBySize").IsChecked = true;
        menu.IsOpen = false;
        Views.Pump(500);
        Assert.Equal(3, pane.Active.SortIndex);
        Assert.Contains(SizeGroups.Medium, Headings(pane));
        Assert.Contains(SizeGroups.Empty, Headings(pane));
        Views.Save((FrameworkElement)window.Content, "groups-size");

        // The icon view can't lay groups out, so they leave with the details view.
        pane.ViewIconsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Views.Pump(300);
        Assert.Empty(Headings(pane));
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Views.Pump(300);
        Assert.NotEmpty(Headings(pane));

        LayoutDirection.Install();
        LocaleManager.Apply(Locale.Ar);
        window.RelocalizeDynamicUi();
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        Views.Save((FrameworkElement)window.Content, "groups-size-arabic");

        // A 24-hour date with nothing but digits in it, in the list and in the preview pane.
        var culture = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");
        window.RelocalizeDynamicUi();
        if (!pane.DetailsPaneOpen) window.DetailsPaneToggle_Click(pane);
        pane.ResultsList.SelectedItem = Row(pane, "Beach.jpg");
        window.UpdateDetailsPaneForSelection(pane);
        Views.Pump(800);
        Assert.Equal('‎' + Row(pane, "Beach.jpg").ModifiedLabel + '‎', pane.DetailsModifiedText.Text);
        Assert.Contains("‎24 bpp‎", pane.DetailsMetadataRows.Children.OfType<Grid>().Select(row => ((TextBlock)row.Children[1]).Text));
        Views.Save((FrameworkElement)window.Content, "arabic-24-hour");
        System.Globalization.CultureInfo.CurrentCulture = culture;

        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
    }

    /// <summary>The rows with no answer yet, and what each one's place in the list knows about it.</summary>
    private static string Waiting(FilePane pane) => "showing " + pane.ViewState.ShowsFacts + "; " + string.Join(", ", pane.Active.Results.Where(row => row.FactsUnread).Select(row =>
    {
        var place = pane.ResultsList.ItemContainerGenerator.ContainerFromItem(row);
        var reader = place == null ? null : Reader(place);
        return row.FileName + (place == null ? " not on screen" : reader == null ? " has no reader" : " shown=" + RowFacts.GetShown(reader) + " unread=" + RowFacts.GetUnread(reader));
    }));

    private static DependencyObject? Reader(DependencyObject parent)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            if (RowFacts.GetRow(child) != null) return child;
            if (Reader(child) is { } deeper) return deeper;
        }
        return null;
    }

    private static ContextMenu Menu(ShellWindowFixture fixture, FilePane pane)
    {
        fixture.Window.ShowDetailsColumns(pane, pane.DetailsHeader);
        Views.Pump(400);
        return pane.DetailsHeader.ContextMenu!;
    }

    private static MenuItem Item(Window window, ContextMenu menu, string key)
        => menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, window.FindResource(key)));

    private static SearchResult Row(FilePane pane, string name) => pane.Active.Results.Single(row => row.FileName == name);

    private static IEnumerable<string> Names(FilePane pane) => pane.ResultsList.Items.Cast<SearchResult>().Select(row => row.FileName);

    private static object[] Headings(FilePane pane)
        => CollectionViewSource.GetDefaultView(pane.Active.Results).Groups?.Cast<CollectionViewGroup>().Select(group => group.Name).ToArray() ?? [];

    private static void Until(Func<bool> met, string otherwise, Func<string>? now = null)
    {
        var clock = System.Diagnostics.Stopwatch.StartNew();
        while (!met())
        {
            Assert.True(clock.Elapsed.TotalSeconds < 40, otherwise + ": " + now?.Invoke());
            Views.Pump(100);
        }
    }
}
