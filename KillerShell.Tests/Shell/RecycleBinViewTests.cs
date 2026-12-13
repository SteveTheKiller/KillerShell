using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// The Recycle Bin as a file tab, with a made-up bin behind it, so this never touches the real one. With
/// KILLERSHELL_UI_EVIDENCE set, the window and its card are saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class RecycleBinViewTests
{
    [Fact]
    public Task TheRecycleBinOpensInATabAndItsItemsGoBackOrGoForGood()
        => RuntimeComponentProcess.Run(nameof(RecycleBinViewScenario), 120000);
}

public static class RecycleBinViewScenario
{
    private sealed class PretendBin : IRecycleBin
    {
        internal readonly List<BinItem> Items = [];
        internal int Emptied;

        public IReadOnlyList<BinItem> List() => [.. Items];
        public FileOpResult Restore(IReadOnlyList<BinItem> items) => Take(items, back: true);
        public FileOpResult Delete(IReadOnlyList<BinItem> items) => Take(items, back: false);
        public bool Empty() { Emptied++; Items.Clear(); return true; }

        private FileOpResult Take(IReadOnlyList<BinItem> items, bool back)
        {
            var result = new FileOpResult { Succeeded = items.Count };
            foreach (var item in items)
            {
                Items.Remove(item);
                if (!back) continue;
                File.WriteAllText(item.OriginalPath, "back");
                result.SucceededTargets.Add(item.OriginalPath);
            }
            return result;
        }
    }

    public static void Run()
    {
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "2", ["DetailsPaneOpenL"] = "1" });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        var bin = new PretendBin();
        BinItem Item(string name, int hoursAgo, long size, bool folder = false)
            => new(@"C:\$Recycle.Bin\S-1\$R" + name.Length + name.Replace(' ', '_'), name, fixture.Root, DateTime.UtcNow.AddHours(-hoursAgo), size, folder);
        bin.Items.AddRange([Item("Invoice draft.txt", 1, 4096), Item("Old photos", 30, 0, folder: true), Item("Setup notes.txt", 80, 900), Item("Budget.csv", 300, 52000)]);
        MainWindow.Bin = bin;
        try
        {
            window.Width = 1100;
            window.Height = 640;
            window.GoToFolder(MainWindow.RecycleBin);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 4, diagnostic: () => "rows=" + pane.Active.Results.Count + " status=" + pane.Active.StatusKey);
            Assert.Equal("Recycle Bin", pane.Active.Title);
            Assert.Equal("Recycle Bin", pane.ScopePathLabel.Text);
            Assert.Equal("deleted", pane.ColModifiedText.Text);
            Assert.False(pane.ViewState.LocationHidden);
            Assert.False(pane.NavUpBtn.IsEnabled);
            Assert.NotNull(new TabFolderIconConverter().Convert(pane.Active, typeof(ImageSource), null!, System.Globalization.CultureInfo.InvariantCulture));
            Save((FrameworkElement)window.Content, "bin");

            // An item: Restore puts the file back and takes the row away, and the commands for ordinary files aren't offered.
            Select(pane, "Invoice draft.txt");
            Assert.Equal(Path.Combine(fixture.Root, "Invoice draft.txt"), pane.DetailsPathText.Text);
            OpenMenu(pane, keyboard: true);
            Assert.Equal(["restore", "copypath", "emptybin"], Commands(menu));
            Show(menu, window, "bin-card");
            Click(Tile(menu, "restore"));
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 3);
            Assert.True(File.Exists(Path.Combine(fixture.Root, "Invoice draft.txt")));

            // The commands for ordinary files find nothing to work on here.
            Select(pane, "Setup notes.txt");
            window.CutSelection();
            window.RenameSelection();
            window.ActivateEntry((SearchResult)pane.ResultsList.SelectedItem);
            Assert.Equal(MainWindow.RecycleBin, pane.Active.CurrentFolder);

            // Delete asks, and Cancel means no.
            // The menu was last open on another item, and the key has to go by the selection all the same.
            Answer(confirm: false, () => PressDelete(pane), "bin-delete");
            Assert.Equal(3, bin.Items.Count);
            Answer(confirm: true, () => PressDelete(pane), null);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 2);
            Assert.DoesNotContain(bin.Items, item => item.Name == "Setup notes.txt");

            // Empty space: the only thing to do is empty it, which asks too.
            OpenMenu(pane, keyboard: false);
            Assert.Equal(["emptybin"], Commands(menu));
            Show(menu, window, "bin-empty-card");
            Answer(confirm: true, () => { Click(Tile(menu, "emptybin")); ShellWindowFixture.PumpUntil(() => bin.Emptied == 1); }, "bin-empty");
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 0);

            // A language with long words, and one that runs right to left.
            bin.Items.Add(Item("Invoice draft.txt", 1, 4096));
            foreach (var locale in new[] { Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                window.GoToFolder(fixture.Root);
                window.GoToFolder(MainWindow.RecycleBin);
                ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 1 && pane.Active.Results[0].Binned != null);
                Pump(500);
                Select(pane, "Invoice draft.txt");
                Save((FrameworkElement)window.Content, $"bin-{locale}".ToLowerInvariant());
                OpenMenu(pane, keyboard: true);
                Show(menu, window, $"bin-card-{locale}".ToLowerInvariant());
                Answer(confirm: false, () => PressDelete(pane), $"bin-delete-{locale}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);

            // Back in a folder, the date column and the hidden location are as they were.
            window.GoToFolder(fixture.Root);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 1);
            Assert.Equal("modified", pane.ColModifiedText.Text);
            Assert.True(pane.ViewState.LocationHidden);
        }
        finally { MainWindow.Bin = new RecycleBin(); }
    }

    private static void Select(FilePane pane, string name)
    {
        pane.ResultsList.SelectedItems.Clear();
        pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == name);
        Pump(300);
    }

    private static void PressDelete(FilePane pane)
    {
        var row = (ListBoxItem)pane.ResultsList.ItemContainerGenerator.ContainerFromItem(pane.ResultsList.SelectedItem);
        row.Focus();
        row.RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(row)!, 0,
            System.Windows.Input.Key.Delete) { RoutedEvent = System.Windows.Input.Keyboard.PreviewKeyDownEvent });
    }

    /// <summary>Runs something that asks, and answers it as soon as the question is up.</summary>
    private static void Answer(bool confirm, Action ask, string? picture)
    {
        bool answered = false;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(each => each.IsLoaded);
            if (dialog == null || answered) return;
            answered = true;
            timer.Stop();
            if (picture != null) { Pump(400); Save((FrameworkElement)dialog.Content, picture); }
            ((Button)dialog.FindName(confirm ? "OkButton" : "CancelButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        };
        timer.Start();
        ask();
        Assert.True(answered, "nothing asked first");
    }

    private static string[] Commands(ContextMenu menu) => [.. CardMenus.Commands(menu).OfType<Button>().Select(tile => (string)tile.CommandParameter)];

    private static Button Tile(ContextMenu menu, string id) => CardMenus.Commands(menu).OfType<Button>().Single(tile => (string)tile.CommandParameter == id);

    private static void Click(Button tile) => tile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void OpenMenu(FilePane pane, bool keyboard)
    {
        // WPF constructs these event arguments internally when input opens a context menu.
        var constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        pane.ResultsList.RaiseEvent((ContextMenuEventArgs)constructor.Invoke([pane.ResultsList, true, keyboard ? -1d : 0d, keyboard ? -1d : 0d]));
    }

    private static void Show(ContextMenu menu, Window window, string picture)
    {
        menu.PlacementTarget = window;
        menu.IsOpen = true;
        Pump(500);
        Save(menu, picture);
        menu.IsOpen = false;
        Pump(200);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Save(FrameworkElement part, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        Pump(300);
        part.UpdateLayout();
        var size = part.RenderSize;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            // WPF turns a right-to-left window round above its content, so the content alone has to be turned back.
            if (part.Parent is Window { FlowDirection: FlowDirection.RightToLeft }) context.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
            context.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(part), size) }, null, new Rect(size));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
