using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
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
/// The network with a pretend one behind it, so no computer is asked and no drive letter changes. With
/// KILLERSHELL_UI_EVIDENCE set, the listings, the cards and the dialogs are saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class NetworkViewTests
{
    [Fact]
    public Task ComputersAppearAsTheyAnswerAndASharesCardMapsIt()
        => RuntimeComponentProcess.Run(nameof(NetworkViewScenario), 180000);

    [Fact]
    public Task AMappedDriveIsDisconnectedAndAsksBeforeForcingIt()
        => RuntimeComponentProcess.Run(nameof(DisconnectDriveScenario), 120000);
}

internal sealed class PretendNetwork : INetwork
{
    internal readonly ManualResetEventSlim SecondAnswers = new();
    internal readonly List<(string? Letter, string Share, bool Keep, bool Other)> Connections = [];
    internal readonly Queue<int> ConnectAnswers = [], DisconnectAnswers = [];
    internal readonly List<bool> Disconnected = [];
    internal string? MappedLetter;
    internal bool Locked = true;

    public IEnumerable<string> Computers()
    {
        yield return @"\\STUDIO";
        SecondAnswers.Wait(30000);
        yield return @"\\ATTIC";
    }

    public SharedFolders Shares(string computer)
        => computer == @"\\GONE" ? new(53, []) : computer == @"\\ATTIC" && Locked ? new(5, []) : new(0, ["Music", "Photos"]);

    public int Check(string folder) => 53;

    public int Connect(IntPtr window, string? letter, string share, bool keep, bool otherAccount)
    {
        lock (Connections) Connections.Add((letter, share, keep, otherAccount));
        int answer = ConnectAnswers.Count > 0 ? ConnectAnswers.Dequeue() : 0;
        if (answer == 0) Locked = false;
        return answer;
    }

    public int Disconnect(string letter, bool force) { Disconnected.Add(force); return DisconnectAnswers.Dequeue(); }

    public string? Mapped(string letter) => MappedLetter == letter.TrimEnd('\\') ? @"\\STUDIO\Music" : null;
}

public static class NetworkViewScenario
{
    public static void Run()
    {
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        var network = new PretendNetwork();
        MainWindow.Network = network;
        try
        {
            window.Width = 1100;
            window.Height = 640;
            window.GoToFolder(MainWindow.NetworkPlace);

            // The first one shows while the rest are still being waited for.
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Any(row => row.FilePath == @"\\STUDIO"));
            Assert.Equal("Str_Net_Looking", pane.Active.StatusKey);
            Assert.Equal("Network", pane.Active.Title);
            Views.Save((FrameworkElement)window.Content, "network-looking");
            network.SecondAnswers.Set();
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_Listed");
            string[] computers = [.. pane.ResultsList.Items.Cast<Models.SearchResult>().Where(row => WindowsNetwork.ComputerOf(row.FilePath) != null).Select(row => row.FileName)];
            Assert.Equal(["ATTIC", "STUDIO"], computers);

            // Leaving and coming back keeps them.
            window.GoToFolder(MainWindow.ThisPc);
            ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == MainWindow.ThisPc && pane.Active.StatusKey == "Str_Status_Listed");
            window.GoToFolder(MainWindow.NetworkPlace);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Any(row => row.FilePath == @"\\ATTIC"));
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_Listed");

            // A computer that wants an account is signed in to by Windows, and then lists its shares.
            window.ActivateEntry(pane.Active.Results.First(row => row.FilePath == @"\\ATTIC"));
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Any(row => row.FilePath == @"\\ATTIC\Music"), diagnostic: () => "status=" + pane.Active.StatusKey);
            Assert.Equal((null, @"\\ATTIC\IPC$", false, false), Assert.Single(network.Connections));
            Assert.Equal(["Music", "Photos"], pane.Active.Results.Select(row => row.FileName));
            Views.Save((FrameworkElement)window.Content, "network-shares");

            // A share can be given a letter, and is never cut, renamed or deleted like a folder.
            pane.ResultsList.SelectedItem = pane.Active.Results[0];
            Views.OpenMenu(pane);
            Assert.Equal("map", Views.Commands(menu)[0]);
            Assert.False(Views.Tile(menu, "cut").IsEnabled);
            Assert.False(Views.Tile(menu, "rename").IsEnabled);
            Views.Show(menu, window, "network-share-card");

            // The wrong letter says so and leaves the box open.
            network.Connections.Clear();
            network.ConnectAnswers.Enqueue(85);
            MapWith(menu, "network-map", "network-map-refused", network);
            Assert.Equal(@"\\ATTIC\Music", network.Connections[0].Share);
            Assert.True(network.Connections[0].Keep);
            Assert.EndsWith(":", network.Connections[0].Letter);

            foreach (var locale in new[] { Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                Views.Pump(400);
                Views.OpenMenu(pane);
                Assert.Equal(MainWindow.LocStatic("Str_Menu_MapDrive").TrimEnd('.'), AutomationProperties.GetName(Views.Tile(menu, "map")));
                Views.Show(menu, window, $"network-share-card-{locale}".ToLowerInvariant());
                network.ConnectAnswers.Enqueue(85);
                MapWith(menu, $"network-map-{locale}".ToLowerInvariant(), null, network);
            }
            LocaleManager.Apply(Locale.EnUS);
            window.RelocalizeDynamicUi();

            // Up goes to the computer and then to the network, and a computer that isn't there says so.
            Assert.Equal(MainWindow.NetworkPlace, MainWindow.ParentOf(pane.Active.CurrentFolder));
            window.GoToFolder(@"\\GONE");
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_BadPath");
            Assert.Empty(pane.Active.Results);
            var tools = window.BuildToolSearchEntries();
            Assert.Contains(tools, entry => entry.Id == "network");
            Assert.Contains(tools, entry => entry.Id == "mapdrive");
        }
        finally { network.SecondAnswers.Set(); MainWindow.Network = new WindowsNetwork(); }
    }

    /// <summary>Opens the dialog from the card, presses OK once, and closes it when Windows has refused.</summary>
    private static void MapWith(ContextMenu menu, string picture, string? refused, PretendNetwork network)
    {
        int before = network.Connections.Count;
        bool pressed = false, done = false;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Application.Current.Windows.OfType<MapDriveDialog>().FirstOrDefault(each => each.IsLoaded) is not { } dialog) return;
            if (!pressed)
            {
                pressed = true;
                Views.Pump(400);
                Assert.Equal(@"\\ATTIC\Music", ((TextBox)dialog.FindName("FolderBox")).Text);
                Views.Save((FrameworkElement)dialog.Content, picture);
                Views.Click((Button)dialog.FindName("OkButton"));
                return;
            }
            var error = (TextBlock)dialog.FindName("ErrorText");
            if (done || network.Connections.Count == before || error.Visibility != Visibility.Visible) return;
            done = true;
            timer.Stop();
            if (refused != null) Views.Save((FrameworkElement)dialog.Content, refused);
            Assert.Null(dialog.Mapped);
            dialog.Close();
        };
        timer.Start();
        Views.Click(Views.Tile(menu, "map"));
        ShellWindowFixture.PumpUntil(() => done);
    }
}

public static class DisconnectDriveScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        var network = new PretendNetwork();
        MainWindow.Network = network;
        MainWindow.Ejector = new NothingToEject();
        try
        {
            window.GoToFolder(MainWindow.ThisPc);
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count > 0 && pane.Active.CurrentFolder == MainWindow.ThisPc);
            network.MappedLetter = pane.Active.Results[0].FilePath.TrimEnd('\\');
            pane.ResultsList.SelectedItem = pane.Active.Results[0];
            Views.Pump(300);
            Views.OpenMenu(pane);
            Assert.Equal("disconnect", Views.Commands(menu)[0]);
            Views.Show(menu, window, "network-drive-card");

            // Files are open on it. Cancel leaves it, and only a second yes forces it.
            network.DisconnectAnswers.Enqueue(2401);
            Answer(false);
            Views.Click(Views.Tile(menu, "disconnect"));
            ShellWindowFixture.PumpUntil(() => network.Disconnected.Count == 1 && pane.Active.StatusKey == null);
            Assert.Equal([false], network.Disconnected);

            network.DisconnectAnswers.Enqueue(2401);
            network.DisconnectAnswers.Enqueue(0);
            Answer(true);
            Views.OpenMenu(pane);
            Views.Click(Views.Tile(menu, "disconnect"));
            ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Net_Disconnected");
            Assert.Equal([false, false, true], network.Disconnected);

            // Empty space where the drives are listed offers to map one.
            pane.ResultsList.SelectedItems.Clear();
            Views.Pump(300);
            Views.OpenMenu(pane);
            Assert.Equal("map", Views.Commands(menu)[0]);
            Views.Show(menu, window, "network-thispc-card");
        }
        finally { MainWindow.Network = new WindowsNetwork(); MainWindow.Ejector = new DriveEject(); }
    }

    private sealed class NothingToEject : IDriveEjector
    {
        public bool CanEject(string root) => false;
        public EjectResult Eject(string root) => throw new InvalidOperationException();
    }

    private static void Answer(bool yes)
    {
        bool answered = false;
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<ConfirmDialog>().FirstOrDefault(each => each.IsLoaded);
            if (dialog == null || answered) return;
            answered = true;
            timer.Stop();
            Views.Pump(400);
            Views.Save((FrameworkElement)dialog.Content, "network-in-use");
            Views.Click((Button)dialog.FindName(yes ? "OkButton" : "CancelButton"));
        };
        timer.Start();
    }
}

/// <summary>Cards and pictures for the two scenarios above.</summary>
internal static class Views
{
    internal static string[] Commands(ContextMenu menu) => [.. CardMenus.Commands(menu).OfType<Button>().Select(tile => (string)tile.CommandParameter)];

    internal static Button Tile(ContextMenu menu, string id) => CardMenus.Commands(menu).OfType<Button>().Single(tile => (string)tile.CommandParameter == id);

    internal static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

    internal static void OpenMenu(FilePane pane)
    {
        // WPF constructs these event arguments internally when input opens a context menu.
        var constructor = typeof(ContextMenuEventArgs).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic,
            null, [typeof(object), typeof(bool), typeof(double), typeof(double)], null)!;
        pane.ResultsList.RaiseEvent((ContextMenuEventArgs)constructor.Invoke([pane.ResultsList, true, -1d, -1d]));
    }

    internal static void Show(ContextMenu menu, Window window, string picture)
    {
        menu.PlacementTarget = window;
        menu.IsOpen = true;
        Pump(500);
        Save(menu, picture);
        menu.IsOpen = false;
        Pump(200);
    }

    internal static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    /// <param name="scale">Windows' scaling, for a part whose root was told the same with SetRootDpi.</param>
    internal static void Save(FrameworkElement part, string name, double scale = 1)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) return;
        Pump(300);
        Write(Picture(part, scale), name);
    }

    internal static void Write(BitmapSource bitmap, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }

    internal static BitmapSource Picture(FrameworkElement part, double scale = 1)
    {
        part.UpdateLayout();
        var size = part.RenderSize;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            // WPF turns a right-to-left window round above its content, so the content alone has to be turned back. In a
            // window that was never shown nothing is above the content yet, and it has turned itself.
            if (part.Parent is Window { FlowDirection: FlowDirection.RightToLeft } && VisualTreeHelper.GetParent(part) is not null) context.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
            context.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(part), size) }, null, new Rect(size));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * scale), (int)Math.Ceiling(size.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        return bitmap;
    }
}
