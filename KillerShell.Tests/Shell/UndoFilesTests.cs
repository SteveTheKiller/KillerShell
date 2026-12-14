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
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// Undo from the folder's card and the tool search, on real files and the real Recycle Bin. It refuses the development machine.
/// With KILLERSHELL_UI_EVIDENCE set, the card is saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class UndoFilesTests
{
    [Fact]
    public Task FileOperationsCanBeTakenBackOneAtATime()
        => RuntimeComponentProcess.Run(nameof(UndoFilesScenario), 120000);
}

public static class UndoFilesScenario
{
    public static void Run()
    {
        Assert.NotEqual("SHREDDER", Environment.MachineName.ToUpperInvariant());
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "2" });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        string inside = Path.Combine(fixture.Root, "Archive"), report = Path.Combine(fixture.Root, "Report.txt"), copy = Path.Combine(inside, "Report.txt");
        Directory.CreateDirectory(inside);
        File.WriteAllText(report, "numbers");
        var clipboard = FileCommandCard.CaptureClipboard();
        try
        {
            window.Width = 1100;
            window.Height = 640;
            Go(window, pane, fixture.Root, "Report.txt");
            OpenMenu(pane);
            Assert.DoesNotContain("undo", Commands(menu));

            // A copy goes away again, and the original stays.
            CopyInto();
            Assert.Equal("Undo copy", Offered(window, pane, menu, "undo-card"));
            Click(Tile(menu, "undo"));
            ShellWindowFixture.PumpUntil(() => !File.Exists(copy) && pane.Active.Results.Count == 0, diagnostic: () => "rows=" + pane.Active.Results.Count);
            Assert.True(File.Exists(report));
            Assert.Equal("Str_Status_OpDone", pane.Active.StatusKey);

            // It can be done again, from the same card, and then undone again.
            Assert.Equal("Redo copy", Offered(window, pane, menu, "redo-card", "redo"));
            Click(Tile(menu, "redo"));
            ShellWindowFixture.PumpUntil(() => File.Exists(copy) && pane.Active.Results.Any(row => row.FileName == "Report.txt"));
            Assert.Equal("numbers", File.ReadAllText(copy));
            Assert.Equal("Undo copy", Offered(window, pane, menu, null));
            Assert.DoesNotContain("redo", Commands(menu));
            Click(Tile(menu, "undo"));
            ShellWindowFixture.PumpUntil(() => !File.Exists(copy) && pane.Active.Results.Count == 0);

            // Making a folder and naming it is one step.
            Name("Plans", window.NewFolderHere);
            Assert.True(Directory.Exists(Path.Combine(inside, "Plans")));
            Assert.Equal("Undo new folder", Offered(window, pane, menu, null));
            Click(Tile(menu, "undo"));
            ShellWindowFixture.PumpUntil(() => !Directory.Exists(Path.Combine(inside, "Plans")));

            // A rename, then a delete, taken back newest first. The second one goes through the tool search.
            Go(window, pane, fixture.Root, "Report.txt");
            Name("Summary.txt", window.RenameSelection);
            string renamed = Path.Combine(fixture.Root, "Summary.txt");
            ShellWindowFixture.PumpUntil(() => File.Exists(renamed) && pane.Active.Results.Any(row => row.FileName == "Summary.txt"));
            window.DeletePaths([renamed], permanent: false);
            Assert.False(File.Exists(renamed));
            var entry = Assert.Single(window.BuildToolSearchEntries(), each => each.Id == "undo");
            Assert.Equal("Undo delete", entry.Name);
            ToolSearchBox.Open(window);
            ToolSearchBox.Input(window).Text = "undo";
            Pump(300);
            Save((FrameworkElement)window.FindName("ToolSearchCard"), "undo-search");
            Assert.Equal("undo", ToolSearchBox.Rows(window)[0].Tag);
            Assert.True(PaneKeyboardScenario.Raise(ToolSearchBox.Input(window), System.Windows.Input.Key.Enter, System.Windows.Input.ModifierKeys.None).Handled);
            ShellWindowFixture.PumpUntil(() => File.Exists(renamed) && pane.Active.Results.Any(row => row.FileName == "Summary.txt"));

            // The delete again, and back once more.
            var again = Assert.Single(window.BuildToolSearchEntries(), each => each.Id == "redo");
            Assert.Equal("Redo delete", again.Name);
            again.Run!();
            ShellWindowFixture.PumpUntil(() => !File.Exists(renamed) && pane.Active.Results.All(row => row.FileName != "Summary.txt"));
            window.BuildToolSearchEntries().Single(each => each.Id == "undo").Run!();
            ShellWindowFixture.PumpUntil(() => File.Exists(renamed) && pane.Active.Results.Any(row => row.FileName == "Summary.txt"));
            Assert.Equal("Undo rename",Offered(window, pane, menu, null));
            Click(Tile(menu, "undo"));
            ShellWindowFixture.PumpUntil(() => File.Exists(report) && pane.Active.Results.Any(row => row.FileName == "Report.txt"));
            Assert.Equal("numbers", File.ReadAllText(report));

            // A copy that was worked on since is left alone, and the status says so.
            CopyInto();
            File.WriteAllText(copy, "numbers, corrected");
            foreach (var locale in new[] { Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                Pump(400);
                // The date heading over the files is drawn once, so it has to be told about the new language.
                Assert.Contains((string)window.FindResource("Str_DateGroup_Today"), Texts(pane.ResultsList));
                Offered(window, pane, menu, $"undo-card-{locale}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);
            window.RelocalizeDynamicUi();
            Offered(window, pane, menu, null);
            Click(Tile(menu, "undo"));
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_UndoPartly", diagnostic: () => "status=" + pane.Active.StatusKey);
            Assert.Equal("numbers, corrected", File.ReadAllText(copy));
            Pump(500);
            Save((FrameworkElement)window.Content, "undo-left-alone");

            OpenMenu(pane);
            Assert.DoesNotContain("undo", Commands(menu));
            Assert.DoesNotContain(window.BuildToolSearchEntries(), each => each.Id == "undo");
        }
        finally { FileCommandCard.RestoreClipboard(clipboard); }

        void CopyInto()
        {
            Go(window, pane, fixture.Root, "Report.txt");
            window.CopySelection();
            Go(window, pane, inside, null);
            window.PasteIntoCurrentFolder();
            ShellWindowFixture.PumpUntil(() => File.Exists(copy) && pane.Active.Results.Any(row => row.FileName == "Report.txt"));
        }
    }

    private static void Go(MainWindow window, FilePane pane, string folder, string? select)
    {
        window.GoToFolder(folder);
        ShellWindowFixture.PumpUntil(() => string.Equals(pane.Active.CurrentFolder, folder, StringComparison.OrdinalIgnoreCase)
            && (select == null || pane.Active.Results.Any(row => row.FileName == select)), diagnostic: () => pane.Active.CurrentFolder + " rows=" + pane.Active.Results.Count);
        Pump(300);
        pane.ResultsList.SelectedItems.Clear();
        if (select != null) pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == select);
        Pump(200);
    }

    /// <summary>Opens the empty-space card and returns what its undo tile, or its redo tile, says.</summary>
    private static string Offered(Window window, FilePane pane, ContextMenu menu, string? picture, string id = "undo")
    {
        pane.ResultsList.SelectedItems.Clear();
        OpenMenu(pane);
        if (picture != null)
        {
            menu.PlacementTarget = window;
            menu.IsOpen = true;
            Pump(500);
            Save(menu, picture);
            menu.IsOpen = false;
            Pump(200);
        }
        return System.Windows.Automation.AutomationProperties.GetName(Tile(menu, id));
    }

    /// <summary>Runs something that asks for a name, and gives it one.</summary>
    private static void Name(string name, Action ask)
    {
        bool answered = false;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<RenameDialog>().FirstOrDefault(each => each.IsLoaded);
            if (dialog == null || answered) return;
            answered = true;
            timer.Stop();
            ((TextBox)dialog.FindName("NameBox")).Text = name;
            Click((Button)dialog.FindName("OkButton"));
        };
        timer.Start();
        ask();
        Assert.True(answered, "nothing asked for a name");
    }

    private static IEnumerable<string> Texts(DependencyObject part)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(part); i++)
        {
            var child = VisualTreeHelper.GetChild(part, i);
            if (child is TextBlock { IsVisible: true } text) yield return text.Text;
            foreach (string inner in Texts(child)) yield return inner;
        }
    }

    private static string[] Commands(ContextMenu menu) => [.. CardMenus.Commands(menu).OfType<Button>().Select(tile => (string)tile.CommandParameter)];

    private static Button Tile(ContextMenu menu, string id) => CardMenus.Commands(menu).OfType<Button>().Single(tile => (string)tile.CommandParameter == id);

    private static void Click(Button tile) => tile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void OpenMenu(FilePane pane)
    {
        // WPF constructs these event arguments internally when input opens a context menu.
        var constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        pane.ResultsList.RaiseEvent((ContextMenuEventArgs)constructor.Invoke([pane.ResultsList, true, 0d, 0d]));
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
            context.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(part), size) }, null, new Rect(size));
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
