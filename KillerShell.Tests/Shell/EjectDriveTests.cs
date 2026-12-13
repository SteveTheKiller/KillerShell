using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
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
/// Eject on a drive's card, with a pretend ejector behind it, so no drive is ever asked to leave. With KILLERSHELL_UI_EVIDENCE
/// set, the cards and the question are saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class EjectDriveTests
{
    [Fact]
    public Task ADriveIsEjectedFromItsCardAndARefusalNamesTheProgram()
        => RuntimeComponentProcess.Run(nameof(EjectDriveScenario), 120000);
}

public static class EjectDriveScenario
{
    private sealed class PretendEjector : IDriveEjector
    {
        internal readonly Queue<EjectResult> Answers = [];
        internal bool Offers = true;
        internal int Asked;

        public bool CanEject(string root) => Offers;
        public EjectResult Eject(string root) { Asked++; return Answers.Dequeue(); }
    }

    public static void Run()
    {
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        var ejector = new PretendEjector();
        MainWindow.Ejector = ejector;
        try
        {
            window.Width = 1100;
            window.Height = 640;
            window.GoToFolder(MainWindow.ThisPc);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count > 0 && pane.Active.CurrentFolder == MainWindow.ThisPc);
            SelectDrive(pane);

            // Refused by a program, tried again, and gone.
            OpenMenu(pane);
            Assert.Equal("eject", Commands(menu)[0]);
            // A drive is never cut, renamed or deleted as if it were a folder.
            Assert.False(Tile(menu, "cut").IsEnabled);
            Assert.False(Tile(menu, "rename").IsEnabled);
            Assert.True(Tile(menu, "copy").IsEnabled);
            Show(menu, window, "eject-card");
            ejector.Answers.Enqueue(new(false, ["Microsoft Word", "KillerNotes"]));
            ejector.Answers.Enqueue(new(true, []));
            var asked = Answer(tryAgain: true, "eject-busy");
            Click(Tile(menu, "eject"));
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_Ejected", diagnostic: () => "status=" + pane.Active.StatusKey);
            Assert.Equal(2, ejector.Asked);
            Assert.Contains("Microsoft Word, KillerNotes", Assert.Single(asked));

            // Refused without a name, in a language with long words and one that runs right to left, and left at that.
            foreach (var locale in new[] { Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                Pump(400);
                OpenMenu(pane);
                Assert.Equal(MainWindow.LocStatic("Str_Menu_Eject"), AutomationProperties.GetName(Tile(menu, "eject")));
                Show(menu, window, $"eject-card-{locale}".ToLowerInvariant());
                ejector.Answers.Enqueue(new(false, locale == Locale.De ? ["Microsoft Word"] : []));
                var left = Answer(tryAgain: false, $"eject-busy-{locale}".ToLowerInvariant());
                Click(Tile(menu, "eject"));
                ShellWindowFixture.PumpUntil(() => left.Count == 1, diagnostic: () => "status=" + pane.Active.StatusKey);
                Pump(300);
                Assert.Equal("Str_Status_EjectBusy", pane.Active.StatusKey);
            }
            LocaleManager.Apply(Locale.EnUS);
            Assert.Empty(ejector.Answers);

            EjectFromTheSidebar(window, ejector);

            // A folder never offers it, and neither does a drive that can't leave.
            ejector.Offers = false;
            OpenMenu(pane);
            Assert.DoesNotContain("eject", Commands(menu));
        }
        finally { MainWindow.Ejector = new DriveEject(); }
    }

    private static void EjectFromTheSidebar(MainWindow window, PretendEjector ejector)
    {
        var tree = (TreeView)window.FindName("FolderTree");
        var panel = (FrameworkElement)window.FindName("TreePanel");
        if (panel.ActualWidth < 100) window.ToggleTreePanel();
        TreeViewItem? drive = null;
        ShellWindowFixture.PumpUntil(() =>
        {
            window.UpdateLayout();
            drive = Parts<TreeViewItem>(tree).FirstOrDefault(item => item.DataContext is KillerShell.Shell.FolderNode { IsGroup: false, Path.Length: 3 });
            return drive != null;
        });
        drive!.IsSelected = true;
        drive.Focus();
        InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(drive), 0, Key.Apps)
        {
            RoutedEvent = Keyboard.KeyUpEvent, Source = drive
        });
        ShellWindowFixture.PumpUntil(() => tree.ContextMenu.IsOpen);
        Pump(400);
        Save(tree.ContextMenu, "eject-sidebar");
        int asked = ejector.Asked;
        ejector.Answers.Enqueue(new(true, []));
        Click(CardMenus.Buttons(tree.ContextMenu).Single(button => button.CommandParameter as string == "eject"));
        ShellWindowFixture.PumpUntil(() => ejector.Asked == asked + 1);
    }

    private static IEnumerable<T> Parts<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T part) yield return part;
            foreach (var inner in Parts<T>(child)) yield return inner;
        }
    }

    private static void SelectDrive(FilePane pane)
    {
        pane.ResultsList.SelectedItems.Clear();
        pane.ResultsList.SelectedItem = pane.Active.Results[0];
        Pump(300);
    }

    /// <summary>Answers the next question as soon as it's up. What it said is added to the list returned.</summary>
    private static List<string> Answer(bool tryAgain, string picture)
    {
        var said = new List<string>();
        bool answered = false;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(each => each.IsLoaded);
            if (dialog == null || answered) return;
            answered = true;
            timer.Stop();
            Pump(400);
            Save((FrameworkElement)dialog.Content, picture);
            said.Add(string.Join("\n", Parts<TextBlock>(dialog).Where(text => text.IsVisible).Select(text => text.Text)));
            Click((Button)dialog.FindName(tryAgain ? "OkButton" : "CancelButton"));
        };
        timer.Start();
        return said;
    }

    private static string[] Commands(ContextMenu menu) => [.. CardMenus.Commands(menu).OfType<Button>().Select(tile => (string)tile.CommandParameter)];

    private static Button Tile(ContextMenu menu, string id) => CardMenus.Commands(menu).OfType<Button>().Single(tile => (string)tile.CommandParameter == id);

    private static void Click(Button tile) => tile.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    private static void OpenMenu(FilePane pane)
    {
        // WPF constructs these event arguments internally when input opens a context menu.
        var constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        pane.ResultsList.RaiseEvent((ContextMenuEventArgs)constructor.Invoke([pane.ResultsList, true, -1d, -1d]));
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
