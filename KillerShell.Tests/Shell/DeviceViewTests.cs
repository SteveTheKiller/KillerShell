using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// A phone with a pretend one behind it, so no device is needed. With KILLERSHELL_UI_EVIDENCE set, the listings, the cards and
/// the delete question are saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class DeviceViewTests
{
    [Fact]
    public Task APhoneIsListedChangedAndLeftWhenItIsUnplugged() => RuntimeComponentProcess.Run(nameof(DeviceViewScenario), 180000);
}

internal sealed class PretendDevices : IPortableDevices
{
    internal const string Camera = DevicePath.Root + @"Pixel 9\Internal storage\DCIM";
    internal readonly Dictionary<string, List<DeviceEntry>> Folders = new(StringComparer.OrdinalIgnoreCase)
    {
        [DevicePath.Root + "Pixel 9"] = [Folder("Internal storage")],
        [DevicePath.Root + @"Pixel 9\Internal storage"] = [Folder("DCIM"), Folder("Download")],
        [Camera] = [Folder("Holiday"), Photo("IMG_0412.jpg"), Photo("IMG_0413.jpg"), Photo("songs.zip")],
        [Camera + @"\Holiday"] = [],
        [DevicePath.Root + @"Pixel 9\Internal storage\Download"] = [],
        [DevicePath.Root + "Locked phone"] = [],
    };
    internal readonly List<(string[] Sources, string Target)> Copies = [];
    internal readonly List<string[]> Deleted = [];
    internal bool Plugged = true;

    internal static DeviceEntry Folder(string name) => new(name, true, 0, new DateTime(2026, 11, 2));
    internal static DeviceEntry Photo(string name) => new(name, false, 4_200_000, new DateTime(2026, 11, 3));

    public IReadOnlyList<string> Devices() => Plugged ? ["Pixel 9", "Locked phone"] : [];

    public IReadOnlyList<DeviceEntry>? List(string folder) => Plugged && Folders.TryGetValue(folder, out var entries) ? [.. entries] : null;

    public FileOpResult Copy(IReadOnlyList<string> sources, string target, IntPtr window)
    {
        Copies.Add(([.. sources], target));
        if (DevicePath.Is(target)) Folders[target].AddRange(sources.Select(source => Photo(Path.GetFileName(source))));
        return new FileOpResult { Succeeded = sources.Count };
    }

    public FileOpResult Delete(IReadOnlyList<string> paths)
    {
        Deleted.Add([.. paths]);
        foreach (string path in paths) Folders[DevicePath.ParentOf(path)!].RemoveAll(entry => entry.Name == DevicePath.Parts(path).Last());
        return new FileOpResult { Succeeded = paths.Count };
    }

    public string? Rename(string path, string name)
    {
        var folder = Folders[DevicePath.ParentOf(path)!];
        if (folder.Any(entry => entry.Name == name)) return "already exists";
        int at = folder.FindIndex(entry => entry.Name == DevicePath.Parts(path).Last());
        folder[at] = folder[at] with { Name = name };
        return null;
    }

    public bool NewFolder(string folder, string name) { Folders[folder].Add(Folder(name)); return true; }
}

public static class DeviceViewScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;

    public static void Run()
    {
        LayoutDirection.Install();
        var phone = new PretendDevices();
        MainWindow.Devices = phone;
        string disk = Path.Combine(Path.GetTempPath(), "ks-device-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(disk);
        File.WriteAllText(Path.Combine(disk, "notes.txt"), "a file on this PC");
        IDataObject? clipboard = Clipboard.GetDataObject();
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        try
        {
            window.Width = 1100;
            window.Height = 640;

            // Beside the drives, and in the sidebar.
            window.GoToFolder(MainWindow.ThisPc);
            window.FindDevices();
            ShellWindowFixture.PumpUntil(() => Shows(pane, "Pixel 9"));
            Views.Save((FrameworkElement)window.Content, "device-thispc");
            bool[] devices = [.. pane.ResultsList.Items.Cast<SearchResult>().Select(row => DevicePath.Is(row.FilePath))];
            Assert.Equal(devices.OrderBy(device => device), devices);   // the drives come first
            FromTheSidebar(window);
            Select(pane, "Pixel 9");
            Assert.Equal(string.Empty, ((SearchResult)pane.ResultsList.SelectedItem).TypeName);
            Views.OpenMenu(pane);
            Assert.Equal(["open", "copypath"], Views.Commands(menu));
            Views.Show(menu, window, "device-phone-card");

            // A locked phone lists nothing and says why. A name that is gone goes to the nearest place left.
            window.GoToFolder(DevicePath.Root + "Locked phone");
            Until(pane, "Str_Device_Locked");
            window.GoToFolder(DevicePath.Root + @"Pixel 9\Gone\Deeper");
            Until(pane, "Str_Status_BadPath");
            ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == DevicePath.Root + "Pixel 9");

            // In through the rows, with the readable path in the address row.
            Open(window, pane, "Internal storage");
            Open(window, pane, "DCIM");
            Assert.Equal("DCIM", pane.Active.Title);
            Assert.Equal(@"Pixel 9\Internal storage\DCIM", pane.RootPathBox.Text);
            Assert.True(Shows(pane, "songs.zip"));

            // The address row can be typed in: as it stands, from this folder, and back.
            TypeAddress(window, pane, null, PretendDevices.Camera);
            TypeAddress(window, pane, "Holiday", PretendDevices.Camera + @"\Holiday");
            TypeAddress(window, pane, "..", PretendDevices.Camera);
            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                Select(pane, "IMG_0412.jpg");
                Views.Save((FrameworkElement)window.Content, $"device-folder-{theme}".ToLowerInvariant());
                Views.OpenMenu(pane);
                Assert.Equal(["open", "copy", "rename", "paste", "newfolder", "copypath"], Views.Commands(menu));
                Views.Show(menu, window, $"device-file-card-{theme}".ToLowerInvariant());
            }
            ThemeManager.Apply(Theme.Dark);
            foreach (var locale in new[] { Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                window.RelocalizeDynamicUi();
                Assert.Equal(string.Empty, pane.StatsText.Text);   // a folder has no match count, in any language
                Select(pane, "IMG_0412.jpg");
                Keyboard(window, "MenuCut_Click");
                Views.Save((FrameworkElement)window.Content, $"device-folder-{locale}".ToLowerInvariant());
                Views.OpenMenu(pane);
                Views.Show(menu, window, $"device-file-card-{locale}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);
            window.RelocalizeDynamicUi();

            EverythingElseIsRefused(window, pane);
            CopiesBothWays(window, pane, phone, disk);
            Drags(window, pane, phone, disk);
            Changes(window, pane, phone);

            // The cable comes out while it's open.
            phone.Plugged = false;
            window.FindDevices();
            ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == MainWindow.ThisPc && pane.Active.StatusKey == "Str_Status_Listed");
            Assert.False(Shows(pane, "Pixel 9"));
        }
        finally
        {
            MainWindow.Devices = new PortableDevices();
            if (clipboard == null) Clipboard.Clear(); else Clipboard.SetDataObject(clipboard, true);
            Directory.Delete(disk, recursive: true);
        }
    }

    private static void EverythingElseIsRefused(MainWindow window, FilePane pane)
    {
        string[] refused = [.. typeof(MainWindow).GetMethods(Inside)
            .Where(method => method.Name.StartsWith("Menu", StringComparison.Ordinal) && method.Name.EndsWith("_Click", StringComparison.Ordinal)
                             && method.GetParameters().Select(each => each.ParameterType).SequenceEqual([typeof(object), typeof(RoutedEventArgs)]) && !MainWindow.WorksOnDevice(method.Name))
            .Select(method => method.Name)];
        Assert.True(refused.Length > 15, "only " + refused.Length);
        int tabs = pane.Tabs.Count;
        foreach (string command in refused)
        {
            Select(pane, "IMG_0412.jpg");
            pane.Active.StatusKey = null;
            Keyboard(window, command);
            Assert.True(pane.Active.StatusKey == "Str_Device_CopyFirst", command + " said " + pane.Active.StatusKey);
        }
        Assert.Equal(tabs, pane.Tabs.Count);
        Assert.Single(Application.Current.Windows.OfType<MainWindow>());
    }

    private static void CopiesBothWays(MainWindow window, FilePane pane, PretendDevices phone, string disk)
    {
        Select(pane, "IMG_0412.jpg");
        Keyboard(window, "MenuCopy_Click");
        Assert.Equal("Str_Status_CopiedFiles", pane.Active.StatusKey);
        window.GoToFolder(disk);
        ShellWindowFixture.PumpUntil(() => Shows(pane, "notes.txt"));
        Keyboard(window, "MenuPaste_Click");
        ShellWindowFixture.PumpUntil(() => phone.Copies.Count == 1 && pane.Active.StatusKey == "Str_Status_OpDone");
        Assert.Equal([PretendDevices.Camera + @"\IMG_0412.jpg"], phone.Copies[0].Sources);
        Assert.Equal(disk, phone.Copies[0].Target);

        // From the PC, a cut is copied, so nothing is lost if the cable comes out.
        Select(pane, "notes.txt");
        Keyboard(window, "MenuCut_Click");
        Assert.Equal("Str_Status_CopiedFiles", pane.Active.StatusKey);
        GoToCamera(window, pane);
        Keyboard(window, "MenuPaste_Click");
        ShellWindowFixture.PumpUntil(() => Shows(pane, "notes.txt"));
        Assert.Equal(PretendDevices.Camera, phone.Copies[1].Target);
        Assert.True(File.Exists(Path.Combine(disk, "notes.txt")));

        // A phone itself holds storages, not files.
        window.GoToFolder(DevicePath.Root + "Pixel 9");
        ShellWindowFixture.PumpUntil(() => Shows(pane, "Internal storage"));
        Keyboard(window, "MenuPaste_Click");
        Assert.Equal("Str_Status_OpFailed", pane.Active.StatusKey);
        Assert.Equal(2, phone.Copies.Count);
        GoToCamera(window, pane);
    }

    private static void Drags(MainWindow window, FilePane pane, PretendDevices phone, string disk)
    {
        var file = new DataObject(DataFormats.FileDrop, new[] { Path.Combine(disk, "notes.txt") });
        Assert.Equal(DragDropEffects.Copy, Drag(window, "Window_DragOver", file, Row(pane, "Holiday")));
        int before = phone.Copies.Count;
        Drag(window, "Window_Drop", file, Row(pane, "Holiday"));
        ShellWindowFixture.PumpUntil(() => phone.Copies.Count == before + 1);
        Assert.Equal(PretendDevices.Camera + @"\Holiday", phone.Copies[before].Target);
        ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == "Str_Status_OpDone");

        // Back where it came from is nowhere.
        var photo = MainWindow.DeviceData([PretendDevices.Camera + @"\IMG_0412.jpg"]);
        Assert.Equal(DragDropEffects.None, Drag(window, "Window_DragOver", photo, Row(pane, "IMG_0413.jpg")));
        window.GoToFolder(disk);
        ShellWindowFixture.PumpUntil(() => Shows(pane, "notes.txt"));
        Assert.Equal(DragDropEffects.Copy, Drag(window, "Window_DragOver", photo, pane.ResultsList));
        Drag(window, "Window_Drop", photo, pane.ResultsList);
        ShellWindowFixture.PumpUntil(() => phone.Copies.Count == before + 2);
        Assert.Equal(disk, phone.Copies[before + 1].Target);
        GoToCamera(window, pane);
    }

    private static void Changes(MainWindow window, FilePane pane, PretendDevices phone)
    {
        Select(pane, "IMG_0413.jpg");
        WithDialog<RenameDialog>(dialog => { ((TextBox)dialog.FindName("NameBox")).Text = "IMG_0412.jpg"; Views.Click((Button)dialog.FindName("OkButton")); });
        Keyboard(window, "MenuRename_Click");
        Until(pane, "Str_Status_RenameFailed");
        Select(pane, "IMG_0413.jpg");
        WithDialog<RenameDialog>(dialog => { ((TextBox)dialog.FindName("NameBox")).Text = "Sunset.jpg"; Views.Click((Button)dialog.FindName("OkButton")); });
        Keyboard(window, "MenuRename_Click");
        ShellWindowFixture.PumpUntil(() => Shows(pane, "Sunset.jpg"));

        pane.ResultsList.SelectedItems.Clear();
        WithDialog<RenameDialog>(dialog => { ((TextBox)dialog.FindName("NameBox")).Text = "Trip"; Views.Click((Button)dialog.FindName("OkButton")); });
        Keyboard(window, "MenuNewFolder_Click");
        ShellWindowFixture.PumpUntil(() => Shows(pane, "Trip"));

        // There is no bin behind it, so it asks, and Enter means no.
        Select(pane, "Sunset.jpg");
        WithDialog<ConfirmDialog>(dialog =>
        {
            Views.Save((FrameworkElement)dialog.Content, "device-delete");
            Assert.True(((Button)dialog.FindName("CancelButton")).IsDefault);
            Assert.Contains(@"Pixel 9\Internal storage\DCIM", ((TextBlock)dialog.FindName("DetailText")).Text);
            Views.Click((Button)dialog.FindName("CancelButton"));
        });
        Keyboard(window, "MenuDelete_Click");
        Assert.Empty(phone.Deleted);
        WithDialog<ConfirmDialog>(dialog => Views.Click((Button)dialog.FindName("OkButton")));
        Keyboard(window, "MenuDelete_Click");
        ShellWindowFixture.PumpUntil(() => phone.Deleted.Count == 1 && !Shows(pane, "Sunset.jpg"));
    }

    private static void FromTheSidebar(MainWindow window)
    {
        var tree = (TreeView)window.FindName("FolderTree");
        if (((FrameworkElement)window.FindName("TreePanel")).ActualWidth < 100) window.ToggleTreePanel();
        TreeViewItem? node = null;
        ShellWindowFixture.PumpUntil(() =>
        {
            window.UpdateLayout();
            node = Parts<TreeViewItem>(tree).FirstOrDefault(item => item.DataContext is KillerShell.Shell.FolderNode { Path: DevicePath.Root + "Pixel 9" });
            return node != null;
        });
        node!.IsSelected = true;
        node.Focus();
        InputManager.Current.ProcessInput(new KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(node), 0, Key.Apps) { RoutedEvent = System.Windows.Input.Keyboard.KeyUpEvent, Source = node });
        ShellWindowFixture.PumpUntil(() => tree.ContextMenu.IsOpen);
        Views.Pump(400);
        Views.Save(tree.ContextMenu, "device-sidebar-card");
        Assert.Equal(["newtab", "copypath"], Views.Commands(tree.ContextMenu));
        Views.Save((FrameworkElement)window.Content, "device-sidebar");
        tree.ContextMenu.IsOpen = false;
        Views.Pump(200);
        window.ToggleTreePanel();
        window.GoToFolder(MainWindow.ThisPc);
        ShellWindowFixture.PumpUntil(() => Shows((FilePane)window.FindName("LeftPane"), "Pixel 9"));
    }

    // ── Helpers ──────────────────────────────────────────────

    private static bool Shows(FilePane pane, string name) => pane.Active.StatusKey != "Str_Status_Listing" && pane.Active.Results.Any(row => row.FileName == name);

    private static void Until(FilePane pane, string status) => ShellWindowFixture.PumpUntil(() => pane.Active.StatusKey == status, diagnostic: () => "status=" + pane.Active.StatusKey);

    private static void Select(FilePane pane, string name)
    {
        pane.ResultsList.SelectedItems.Clear();
        pane.ResultsList.SelectedItem = pane.Active.Results.Single(row => row.FileName == name);
        Views.Pump(150);
    }

    private static void Open(MainWindow window, FilePane pane, string name)
    {
        var row = pane.Active.Results.Single(each => each.FileName == name);
        window.ActivateEntry(row);
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == row.FilePath && pane.Active.StatusKey == "Str_Status_Listed");
    }

    /// <summary>Types an address and presses Enter. Null leaves what the box starts with.</summary>
    private static void TypeAddress(MainWindow window, FilePane pane, string? typed, string folder)
    {
        window.BeginEditAddress();
        Assert.Equal(DevicePath.Shown(pane.Active.CurrentFolder), pane.AddressBox.Text);
        if (typed != null) pane.AddressBox.Text = typed;
        window.AddressBox_KeyDown(pane.AddressBox, new KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(pane), 0, Key.Enter) { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
        ShellWindowFixture.PumpUntil(() => pane.Active.CurrentFolder == folder && pane.Active.StatusKey == "Str_Status_Listed", diagnostic: () => pane.Active.CurrentFolder + " status=" + pane.Active.StatusKey);
    }

    private static void GoToCamera(MainWindow window, FilePane pane)
    {
        window.GoToFolder(PretendDevices.Camera);
        ShellWindowFixture.PumpUntil(() => Shows(pane, "songs.zip"));
    }

    /// <summary>Runs a command the way its shortcut does.</summary>
    private static void Keyboard(MainWindow window, string command)
    {
        var handler = (Action<object, RoutedEventArgs>)Delegate.CreateDelegate(typeof(Action<object, RoutedEventArgs>), window, typeof(MainWindow).GetMethod(command, Inside)!);
        typeof(MainWindow).GetMethod("FromKeyboard", Inside)!.Invoke(window, [handler]);
    }

    private static FrameworkElement Row(FilePane pane, string name)
    {
        var row = pane.Active.Results.Single(each => each.FileName == name);
        pane.ResultsList.ScrollIntoView(row);
        pane.ResultsList.UpdateLayout();
        return (FrameworkElement)pane.ResultsList.ItemContainerGenerator.ContainerFromItem(row);
    }

    // WPF constructs these event arguments internally while something is dragged.
    private static DragDropEffects Drag(MainWindow window, string handler, IDataObject data, FrameworkElement over)
    {
        var constructor = typeof(DragEventArgs).GetConstructors(Inside).Single();
        var args = (DragEventArgs)constructor.Invoke([data, DragDropKeyStates.LeftMouseButton, DragDropEffects.Copy | DragDropEffects.Move, over, new Point(4, 4)]);
        args.RoutedEvent = DragDrop.DragOverEvent;
        args.Source = over;
        typeof(MainWindow).GetMethod(handler, Inside)!.Invoke(window, [window, args]);
        return args.Effects;
    }

    /// <summary>Queued first, because showing a dialog holds up the scenario.</summary>
    private static void WithDialog<T>(Action<T> answer) where T : Window
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Application.Current.Windows.OfType<T>().FirstOrDefault(each => each.IsLoaded) is not { } dialog) return;
            timer.Stop();
            Views.Pump(300);
            answer(dialog);
        };
        timer.Start();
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
}
