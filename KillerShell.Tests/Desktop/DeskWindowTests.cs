using System;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerFamily.Accessibility;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class DeskWindowTests
{
    [Fact]
    public Task TheDesktopShowsItsFilesAndKeepsThemWhereTheyArePut() => RuntimeComponentProcess.Run(nameof(DeskWindowScenario), 180000);
}

/// <summary>The desktop over two folders of its own. Windows' desktop stays where it is.</summary>
public static class DeskWindowScenario
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "KsDesk" + Guid.NewGuid().ToString("N"));
        string mine = Path.Combine(root, "Mine"), shared = Path.Combine(root, "Shared");
        Directory.CreateDirectory(Path.Combine(mine, "Projects"));
        Directory.CreateDirectory(shared);
        File.WriteAllText(Path.Combine(mine, "notes.txt"), "notes");
        File.WriteAllText(Path.Combine(mine, "A budget with a name long enough for two lines.csv"), "1,2");
        File.WriteAllText(Path.Combine(shared, "everyone.txt"), "shared");
        var before = new[] { Desks.Setting, Desks.SortSetting, Desks.SizeSetting, DeskGrid.Setting, "ConfirmFolderDelete" }.Select(name => (Name: name, Value: App.GetSetting(name))).ToArray();
        var (folders, places) = (Desks.Folders, Desks.Places);
        try
        {
            Desks.Folders = () => (mine, shared);
            Desks.Places = () => [DeskPlace.ThisPc, DeskPlace.RecycleBin];
            App.SetSetting(Desks.Setting, "1");
            App.SetSetting(Desks.SortSetting, "Name");
            App.SetSetting(Desks.SizeSetting, "48");
            App.SetSetting(DeskGrid.Setting, "");
            App.SetSetting("ConfirmFolderDelete", "0");

            using var fixture = new ShellWindowFixture();
            LayoutDirection.Install();
            Desks.Follow();
            Until(() => Desks.Cover && Desks.Spots.Count == 6, "the desktop with its six icons");
            var desk = Desks.Windows.Single(d => d.IsMain);
            StaysBehind(desk);
            Keys(desk);
            Positions(desk, mine);
            Files(desk, mine);
            Cards(desk);
            Looks(desk);

            App.SetSetting(Desks.Setting, "0");
            Desks.Follow();
            Assert.Equal((0, false), (Desks.Windows.Count, Desks.Cover));
        }
        finally
        {
            App.SetSetting(Desks.Setting, "0");
            Desks.Follow();
            foreach (var (name, value) in before) App.SetSetting(name, value ?? "");
            (Desks.Folders, Desks.Places) = (folders, places);
            Views.Pump(300);
            Directory.Delete(root, recursive: true);
        }
    }

    private static void StaysBehind(DeskWindow desk)
    {
        var handle = new WindowInteropHelper(desk).Handle;
        Assert.Equal(desk.Bounds, DesktopNative.BoundsOf(handle));
        var above = GetWindow(handle, 3);   // GW_HWNDPREV
        DesktopNative.SetWindowPos(handle, IntPtr.Zero, 0, 0, 0, 0, 0x1 | 0x2);   // to the front, without moving it
        desk.Activate();
        Views.Pump(200);
        Assert.NotEqual(IntPtr.Zero, above);
        Assert.NotEqual(IntPtr.Zero, GetWindow(handle, 3));

        // Windows opens a program it won't bring to the front behind the window in use. Behind the desktop, nobody would find it.
        using var opened = new HwndSource(new HwndSourceParameters("opened behind") { WindowStyle = 0, ExtendedWindowStyle = 0x80, Width = 200, Height = 100 });
        DesktopNative.SetWindowPos(opened.Handle, new IntPtr(1), 300, 300, 200, 100, 0x10 | 0x40);   // shown at the very back, without the focus
        Until(() => InFrontOf(handle, opened.Handle), "the window that opened behind the desktop");

        desk.Close();
        Assert.True(desk.IsVisible, "Alt+F4 closed the desktop.");
    }

    private static bool InFrontOf(IntPtr desk, IntPtr window)
    {
        for (var next = GetWindow(desk, 3); next != IntPtr.Zero; next = GetWindow(next, 3))
            if (next == window) return true;
        return false;
    }

    private static void Keys(DeskWindow desk)
    {
        // Down the first column, places first and then by name.
        Press(desk, Key.Down);
        Assert.Equal(":ThisPc", Picked());
        Press(desk, Key.Down);
        Assert.Equal(":RecycleBin", Picked());
        Press(desk, Key.Down);
        Assert.Equal("Projects", Picked());
        Press(desk, Key.Up);
        Assert.Equal(":RecycleBin", Picked());
        Assert.True(DeskCommands.Run(desk, Key.A, ModifierKeys.Control));
        Assert.Equal(6, Desks.Picked.Count);
        Views.Save((FrameworkElement)desk.Content, "desk-all-picked");
        Assert.True(DeskCommands.Run(desk, Key.Escape, ModifierKeys.None));
        Assert.Empty(Desks.Picked);
        Assert.False(DeskCommands.Run(desk, Key.Q, ModifierKeys.None));
    }

    private static void Positions(DeskWindow desk, string mine)
    {
        var area = desk.Area(48);
        var there = new DeskSpot(desk.ScreenId, 3, 2);
        Desks.Move(["notes.txt"], "notes.txt", there, area);
        Assert.Equal(there, Desks.Spots["notes.txt"]);
        Desks.Reload();
        Views.Pump(600);
        Assert.Equal(there, Desks.Spots["notes.txt"]);

        // Another program gives it a new name, and makes a file. The one stays put and the other takes a free place.
        File.Move(Path.Combine(mine, "notes.txt"), Path.Combine(mine, "renamed.txt"));
        File.WriteAllText(Path.Combine(mine, "new.txt"), "");
        Until(() => Desks.Spots.ContainsKey("renamed.txt") && Desks.Spots.ContainsKey("new.txt") && !Desks.Spots.ContainsKey("notes.txt"), "the new name and the new file");
        Assert.Equal(there, Desks.Spots["renamed.txt"]);
        Assert.Equal(Desks.Spots.Count, Desks.Spots.Values.Distinct().Count());

        Desks.SortBy(DeskSort.Name);
        Assert.Equal(0, Desks.Spots["renamed.txt"].Column);
    }

    private static void Files(DeskWindow desk, string mine)
    {
        // A new folder, where the card was opened, asks for its name.
        var spot = new DeskSpot(desk.ScreenId, 4, 1);
        Name("Photos", "desk-rename");
        DeskCommands.NewFolder(desk, spot);
        Until(() => Desks.Spots.ContainsKey("Photos") && Picked() == "Photos", "the new folder, selected");
        Assert.Equal(spot, Desks.Spots["Photos"]);

        // Files brought from elsewhere land where they were dropped, and into a folder when dropped on one.
        string outside = Path.Combine(Path.GetDirectoryName(mine)!, "outside.txt");
        File.WriteAllText(outside, "x");
        DeskCommands.Bring(desk, [outside], mine, move: false, new DeskSpot(desk.ScreenId, 5, 1));
        Until(() => Desks.Spots.ContainsKey("outside.txt"), "the copied file");
        Assert.Equal(new DeskSpot(desk.ScreenId, 5, 1), Desks.Spots["outside.txt"]);
        DeskCommands.Bring(desk, [Path.Combine(mine, "outside.txt")], Path.Combine(mine, "Photos"), move: true, null);
        Until(() => !Desks.Spots.ContainsKey("outside.txt"), "the file gone into the folder");
        Assert.True(File.Exists(Path.Combine(mine, "Photos", "outside.txt")));

        // A mail attachment, which is no file on disk yet.
        var mail = ContentsDropScenario.Dragged(new DataObject(new Services.DroppedContentsTests.Sender(new Services.DroppedContentsTests.Item("attached.txt", System.Runtime.InteropServices.ComTypes.TYMED.TYMED_ISTREAM, "attached"))), (FrameworkElement)desk.Content);
        foreach (var (method, arguments) in new (string, object[])[] { ("Aim", [mail]), ("Land", [desk, mail]) })
            typeof(DeskWindow).GetMethod(method, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.Invoke(desk, arguments);
        Assert.Equal(DragDropEffects.Copy, mail.Effects);
        Until(() => Desks.Spots.ContainsKey("attached.txt"), "the attachment");
        Assert.Equal("attached", File.ReadAllText(Path.Combine(mine, "attached.txt")));
        DeskCommands.Undo(desk);
        Until(() => !Desks.Spots.ContainsKey("attached.txt"), "the attachment taken back");

        // Deleted, and taken back from the Recycle Bin.
        DeskCommands.Delete(desk, [Path.Combine(mine, "new.txt")], forever: false);
        Until(() => !Desks.Spots.ContainsKey("new.txt") && MainWindow.Undoable.Next == UndoKind.Delete, "the deleted file gone");
        DeskCommands.Undo(desk);
        Until(() => Desks.Spots.ContainsKey("new.txt"), "the deleted file back");
        Assert.True(File.Exists(Path.Combine(mine, "new.txt")));

        // A new zip where the card was opened, then one name for it and another file, and all of it taken back.
        spot = new DeskSpot(desk.ScreenId, 6, 2);
        Name("Blank.zip", "desk-new");
        DeskCommands.NewFile(desk, NewFiles.Zip("ZIP archive"), spot);
        Until(() => Desks.Spots.ContainsKey("Blank.zip"), "the new zip");
        Assert.Equal(spot, Desks.Spots["Blank.zip"]);
        Name("Set", "desk-rename-several");
        DeskCommands.Rename(desk, [Pick("Blank.zip"), Pick("new.txt")]);
        Until(() => Desks.Spots.ContainsKey("Set (1).zip") && Desks.Spots.ContainsKey("Set (2).txt"), "both renamed");
        Assert.Equal(spot, Desks.Spots["Set (1).zip"]);
        // With the file list's keys.
        Assert.True(DeskCommands.Run(desk, Key.Z, ModifierKeys.Control));
        Until(() => Desks.Spots.ContainsKey("Blank.zip") && Desks.Spots.ContainsKey("new.txt"), "both old names back");
        Assert.True(DeskCommands.Run(desk, Key.Y, ModifierKeys.Control));
        Until(() => Desks.Spots.ContainsKey("Set (1).zip") && Desks.Spots.ContainsKey("Set (2).txt"), "both renamed again");
        Assert.Equal(spot, Desks.Spots["Set (1).zip"]);
        Assert.True(DeskCommands.Run(desk, Key.Z, ModifierKeys.Control));
        Until(() => Desks.Spots.ContainsKey("Blank.zip") && Desks.Spots.ContainsKey("new.txt"), "both old names back once more");
        Assert.True(DeskCommands.Run(desk, Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
        Until(() => Desks.Spots.ContainsKey("Set (1).zip") && Desks.Spots.ContainsKey("Set (2).txt"), "both renamed by the other redo key");
        DeskCommands.Undo(desk);
        Until(() => Desks.Spots.ContainsKey("Blank.zip") && Desks.Spots.ContainsKey("new.txt"), "both old names back again");
        DeskCommands.Undo(desk);
        Until(() => !Desks.Spots.ContainsKey("Blank.zip"), "the new zip gone");
    }

    private static void Cards(DeskWindow desk)
    {
        var icon = Pick("renamed.txt");
        var card = DeskMenu.ForIcons(desk, icon);
        Assert.Equal(["open", "edit", "openwith", "openadmin", "cut", "copy", "copypath", "rename", "properties", "shellmenu"], Views.Commands(card));
        Assert.True(Views.Tile(card, "edit").IsEnabled);
        Views.Show(card, desk, "desk-card-file");
        card = DeskMenu.ForIcons(desk, Pick("Projects"));
        Assert.Equal((false, true), (Views.Tile(card, "edit").IsEnabled, Views.Tile(card, "rename").IsEnabled));
        card = DeskMenu.ForIcons(desk, Pick(":RecycleBin"));
        Assert.Equal(["open", "emptybin"], Views.Commands(card));
        Views.Show(card, desk, "desk-card-bin");
        Desks.Unpick();
        card = DeskMenu.ForSpace(desk, null);
        Assert.Equal(["sort", "iconsize", "paste", "newfolder", "new", "undo", "redo", "terminal", "folder", "background", "display"], Views.Commands(card));
        Views.Show(card, desk, "desk-card-space");
    }

    private static void Looks(DeskWindow desk)
    {
        Pick("Projects");
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            Desks.Redraw();
            Views.Pump(500);
            Views.Save((FrameworkElement)desk.Content, "desk-" + theme);
        }
        ThemeManager.Apply(Theme.Dark);
        foreach (int size in new[] { 32, 96 })
        {
            Desks.Resize(size);
            Views.Pump(500);
            Views.Save((FrameworkElement)desk.Content, "desk-size-" + size);
        }
        Desks.Resize(48);
        LocaleManager.Apply(Locale.Ar);
        Desks.Redraw();
        Views.Pump(500);
        Assert.Equal(FlowDirection.RightToLeft, desk.FlowDirection);
        Views.Save((FrameworkElement)desk.Content, "desk-arabic");
        Views.Show(DeskMenu.ForSpace(desk, null), desk, "desk-card-arabic");

        // The first icon is at the right here, so the one to its left is in the next column.
        Desks.Move(["renamed.txt"], "renamed.txt", new DeskSpot(desk.ScreenId, 1, 0), desk.Area(48));
        Pick(":ThisPc");
        Press(desk, Key.Left);
        Assert.Equal("renamed.txt", Picked());
        LocaleManager.Apply(Locale.EnUS);
    }

    private static string Picked() => string.Join("|", Desks.Picked.Select(icon => icon.Key));

    private static DeskIcon Pick(string key)
    {
        Assert.True(Desks.Windows.Any(desk => desk.PickByKey(key)), key + " is not there.");
        return Desks.Picked.Single();
    }

    private static void Press(DeskWindow desk, Key key)
    {
        desk.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(desk), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
        Views.Pump(50);
    }

    private static void Name(string name, string picture)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Application.Current.Windows.OfType<RenameDialog>().FirstOrDefault(each => each.IsLoaded) is not { } dialog) return;
            timer.Stop();
            Views.Pump(400);
            ((TextBox)dialog.FindName("NameBox")).Text = name;
            Views.Save((FrameworkElement)dialog.Content, picture);
            Views.Click((Button)dialog.FindName("OkButton"));
        };
        timer.Start();
    }

    private static void Until(Func<bool> done, string what)
    {
        for (int i = 0; i < 100 && !done(); i++) Views.Pump(100);
        Assert.True(done(), "Waited for " + what + ". There: " + string.Join(", ", Desks.Spots.Keys) + ". Cover " + Desks.Cover);
    }

    [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
}
