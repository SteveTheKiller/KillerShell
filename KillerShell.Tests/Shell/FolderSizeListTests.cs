using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The size column of the details view with and without folder sizes, in the pane's own markup and without a
/// window. With KILLERSHELL_UI_EVIDENCE set, both are saved as pictures.</summary>
public sealed class FolderSizeListTests
{
    [Fact]
    public Task AFoldersSizeShowsInTheSizeColumn() => RuntimeComponentProcess.Run(nameof(FolderSizeListScenario));
}

/// <summary>What the details strip says about a selected folder, in the pane's own markup and without a window. With
/// KILLERSHELL_UI_EVIDENCE set, the strip before (nothing to say about a folder), while reading and after are pictures.</summary>
public sealed class FolderDetailsTests
{
    [Fact]
    public Task ASelectedFolderShowsItsSizeAndItsItems() => RuntimeComponentProcess.Run(nameof(FolderDetailsScenario));
}

public static class FolderDetailsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var pane = new FilePane();
            pane.DetailsFieldsGrid.Visibility = Visibility.Collapsed;
            pane.DetailsEmptyText.Visibility = Visibility.Visible;
            Draw(pane, "folder-details-before");

            pane.DetailsEmptyText.Visibility = Visibility.Collapsed;
            pane.DetailsFieldsGrid.Visibility = pane.DetailsItemsRow.Visibility = Visibility.Visible;
            pane.DetailsNameText.Text = "Multitracks";
            pane.DetailsModifiedText.Text = "12/9/2026 9:14 PM";
            pane.DetailsCreatedText.Text = "3/2/2026 10:01 AM";
            pane.DetailsTypeText.Text = "File folder";
            pane.DetailsPathText.Text = @"C:\Studio\Multitracks";
            pane.DetailsPreviewIcon.Source = IconCache.StandIn(@"C:\Studio\Multitracks", 128, true);
            pane.DetailsPreviewIcon.Visibility = Visibility.Visible;

            MainWindow.ShowFolderSize(pane, null, reading: true);
            Assert.Equal(("...", "..."), (pane.DetailsSizeText.Text, pane.DetailsItemsText.Text));
            Draw(pane, "folder-details-reading");
            var size = new FolderSize(48_700_000_000, 1166, 38);
            MainWindow.ShowFolderSize(pane, size, reading: false);
            Assert.Contains(new SearchResult { IsDirectory = true, FolderSize = size }.SizeLabel, pane.DetailsSizeText.Text);
            Assert.Equal(1204.ToString("N0"), pane.DetailsItemsText.Text);
            Draw(pane, "folder-details-after");
            MainWindow.ShowFolderSize(pane, null, reading: false);
            Assert.Equal(("-", "-"), (pane.DetailsSizeText.Text, pane.DetailsItemsText.Text));
        }
        finally { app.Shutdown(); }
    }

    private static void Draw(FilePane pane, string name)
    {
        const double wide = 700, high = 170, scale = 1.5;
        var strip = pane.DetailsPaneContent;
        strip.Measure(new Size(wide, high));
        strip.Arrange(new Rect(0, 0, wide, high));
        strip.UpdateLayout();
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            var area = new Rect(0, 0, wide, high);
            context.DrawRectangle((Brush)pane.FindResource("PaneBrush"), null, area);
            context.DrawRectangle(new VisualBrush(strip) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area }, null, area);
        }
        var picture = new RenderTargetBitmap((int)(wide * scale), (int)(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(drawing);
        Views.Write(picture, name);
    }
}

/// <summary>Folder sizes from the headings menu to the list, in a real window with real folders.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class FolderSizeWindowTests
{
    [Fact]
    public Task TheHeadingsMenuShowsAndSortsFolderSizes() => RuntimeComponentProcess.Run(nameof(FolderSizeWindowScenario), 180000);
}

public static class FolderSizeListScenario
{
    private const double Wide = 860, HeaderHigh = 26, ListHigh = 250;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var pane = new FilePane { ViewMode = 2 };
            pane.ViewState.LocationHidden = true;
            // The pane's own list calls its window when it is resized, so its rows are drawn in a plain one.
            var real = pane.ResultsList;
            var list = new ListBox
            {
                Tag = real.Tag, Padding = real.Padding, Background = real.Background, BorderThickness = real.BorderThickness, ItemContainerStyle = real.ItemContainerStyle,
                ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(StackPanel))), ItemTemplate = (DataTemplate)real.FindResource("DetailsRowTemplate"),
            };
            var rowsHere = new FrameworkElementFactory(typeof(ItemsPresenter));
            rowsHere.SetValue(FrameworkElement.MarginProperty, real.Padding);
            list.Template = new ControlTemplate(typeof(ListBox)) { VisualTree = rowsHere };
            pane.DetailsHeader.Visibility = Visibility.Visible;
            SearchResult[] rows =
            [
                Folder("Mixes", 5), Folder("Multitracks", 9), Folder("Notes", 12), Folder("Old sessions", 2),
                File("cover.png", 1_840_000, 14), File("set list.txt", 2_100, 20), File("tour dates.pdf", 412_000, 18),
            ];
            list.ItemsSource = rows;

            Draw(pane, list, "folder-sizes-before");
            Assert.All(rows.Take(4), row => Assert.Equal("", SizeCell(list, row)));
            Assert.Equal(rows[4].SizeLabel, SizeCell(list, rows[4]));

            long[] sizes = [3_900_000_000, 48_700_000_000, 0, 1_320_000_000_000];
            for (int i = 0; i < sizes.Length; i++) rows[i].FolderSize = new FolderSize(sizes[i], 1, 0);
            Draw(pane, list, "folder-sizes-after");
            Assert.All(rows, row => Assert.Equal(row.SizeLabel, SizeCell(list, row)));
            Assert.All(rows, row => Assert.NotEqual("", row.SizeLabel));
        }
        finally { app.Shutdown(); }
    }

    private static SearchResult Folder(string name, int day) => new()
    { FileName = name, FilePath = @"C:\Studio\" + name, Directory = @"C:\Studio", IsDirectory = true, Modified = new DateTime(2026, 12, day, 21, 14, 0) };

    private static SearchResult File(string name, long size, int day) => new()
    { FileName = name, FilePath = @"C:\Studio\" + name, Directory = @"C:\Studio", SizeBytes = size, Modified = new DateTime(2026, 12, day, 16, 40, 0) };

    /// <summary>The text in the row's size column, without the marks that keep it left to right.</summary>
    private static string SizeCell(ListBox list, SearchResult row)
        => Below<TextBlock>(list.ItemContainerGenerator.ContainerFromItem(row)).Single(text => Grid.GetColumn(text) == 3 && text.Parent is Grid { ColumnDefinitions.Count: > 8 })
            .Text.Trim('\u200E', '\u200F', '\u2066', '\u2068', '\u2069');

    private static void Draw(FilePane pane, ListBox list, string name)
    {
        Lay(pane.DetailsHeader, HeaderHigh);
        Lay(list, ListHigh);
        Views.Pump(400);   // the icons are read in the background
        Lay(list, ListHigh);

        const double scale = 1.5;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle((Brush)(pane.TryFindResource("ListPaneBrush") ?? pane.FindResource("PaneBrush")), null, new Rect(0, 0, Wide, HeaderHigh + ListHigh));
            context.DrawImage(Picture(pane.DetailsHeader, HeaderHigh, scale), new Rect(0, 0, Wide, HeaderHigh));
            context.DrawImage(Picture(list, ListHigh, scale), new Rect(0, HeaderHigh, Wide, ListHigh));
        }
        var whole = new RenderTargetBitmap((int)(Wide * scale), (int)((HeaderHigh + ListHigh) * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        whole.Render(drawing);
        Views.Write(whole, name);
    }

    private static void Lay(FrameworkElement part, double high)
    {
        part.Measure(new Size(Wide, high));
        part.Arrange(new Rect(0, 0, Wide, high));
        part.UpdateLayout();
    }

    private static RenderTargetBitmap Picture(Visual part, double high, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)(Wide * scale), (int)(high * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(part);
        return bitmap;
    }

    internal static IEnumerable<T> Below<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Below<T>(child)) yield return deeper;
        }
    }
}

public static class FolderSizeWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "Studio")).FullName;
        Fill(folder, "Small", 3_000);
        Fill(folder, "Large", 900_000);
        Fill(folder, "Middle", 60_000);
        string deep = Directory.CreateDirectory(Path.Combine(folder, "Middle", "2025", "Takes")).FullName;
        File.WriteAllBytes(Path.Combine(folder, "song.wav"), new byte[200_000]);
        string other = Directory.CreateDirectory(Path.Combine(fixture.Root, "Other")).FullName;

        var pane = Thumbs.Open(fixture, folder);
        window.Width = 1200;
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Views.Pump(500);
        Assert.Null(pane.Sizing);   // nothing is read until it is asked for
        Assert.All(pane.Active.Results.Where(row => row.IsDirectory), row => Assert.Equal("", row.SizeLabel));

        window.ShowDetailsColumns(pane, pane.DetailsHeader);
        Views.Pump(400);
        var menu = pane.DetailsHeader.ContextMenu!;
        menu.Items.OfType<MenuItem>().Single(item => Equals(item.Header, window.FindResource("Str_ShowFolderSizes"))).IsChecked = true;
        menu.IsOpen = false;
        ShellWindowFixture.PumpUntil(() => pane.Active.Results.Where(row => row.IsDirectory).All(row => row.FolderSize != null));

        // Largest first, with the folders kept on top and then among the files.
        window.ColSize_Click(pane, new RoutedEventArgs());
        ShellWindowFixture.PumpUntil(() => Names(pane).SequenceEqual(["Large", "Middle", "Small", "song.wav"]));
        window.FoldersTop_Click(pane, new RoutedEventArgs());
        ShellWindowFixture.PumpUntil(() => Names(pane).SequenceEqual(["Large", "song.wav", "Middle", "Small"]));

        // A folder that grows moves up on its own.
        File.WriteAllBytes(Path.Combine(folder, "Small", "more.wav"), new byte[2_000_000]);
        ShellWindowFixture.PumpUntil(() => Names(pane).SequenceEqual(["Small", "Large", "song.wav", "Middle"]));
        window.FoldersTop_Click(pane, new RoutedEventArgs());

        // So does one the app put something in further down, which Windows doesn't tell a list of this folder.
        void PutIn(string name, int bytes)
        {
            File.WriteAllBytes(Path.Combine(deep, name), new byte[bytes]);
            MainWindow.PushNewFile(Path.Combine(deep, name));
        }
        PutIn("take 1.wav", 5_000);
        ShellWindowFixture.PumpUntil(() => pane.Active.Results.Single(row => row.FileName == "Middle").FolderSize!.Bytes == 65_000);

        // Off, the folders have no size, and on again they are back in order with nothing left to read.
        pane.ViewState.FolderSizes = false;
        Assert.Null(pane.Sizing);
        Assert.All(pane.Active.Results.Where(row => row.IsDirectory), row => Assert.Equal("", row.SizeLabel));
        pane.ViewState.FolderSizes = true;
        ShellWindowFixture.PumpUntil(() => Names(pane).SequenceEqual(["Small", "Large", "Middle", "song.wav"]));

        // The details strip says what the selected folder holds, with the column on and off.
        if (!pane.DetailsPaneOpen) window.DetailsPaneToggle_Click(pane);
        foreach (bool column in new[] { true, false })
        {
            pane.ResultsList.SelectedItem = null;
            pane.ViewState.FolderSizes = column;
            pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == "Small");
            ShellWindowFixture.PumpUntil(() => pane.DetailsItemsText.Text == "2");
            Assert.True(pane.DetailsItemsRow.IsVisible);
            Assert.Contains("1.9 MB", pane.DetailsSizeText.Text);
        }
        File.WriteAllBytes(Path.Combine(folder, "Small", "third.wav"), new byte[10]);
        // Windows can keep the last change inside a folder to itself until something opens that folder, however long it takes.
        Directory.GetFiles(Path.Combine(folder, "Small"));
        ShellWindowFixture.PumpUntil(() => pane.DetailsItemsText.Text == "3");
        pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == "Middle");
        ShellWindowFixture.PumpUntil(() => pane.DetailsItemsText.Text == "4");
        PutIn("take 2.wav", 10);
        ShellWindowFixture.PumpUntil(() => pane.DetailsItemsText.Text == "5");
        pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == "song.wav");
        Assert.False(pane.DetailsItemsRow.IsVisible);
        Assert.Null(pane.SelectedFolder);
        pane.ViewState.FolderSizes = true;

        // Going somewhere else ends the reading there and starts it here, and a tab without a listing has none.
        var before = pane.Sizing;
        window.GoToFolder(other);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == other && pane.Active.StatusKey == "Str_Status_Listed");
        Assert.NotSame(before, pane.Sizing);
        window.GoToFolder(MainWindow.ThisPc);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == MainWindow.ThisPc);
        Assert.Null(pane.Sizing);
    }

    private static void Fill(string folder, string name, int bytes)
        => File.WriteAllBytes(Path.Combine(Directory.CreateDirectory(Path.Combine(folder, name)).FullName, "data.bin"), new byte[bytes]);

    private static IEnumerable<string> Names(FilePane pane) => pane.ResultsList.Items.Cast<SearchResult>().Select(row => row.FileName);
}
