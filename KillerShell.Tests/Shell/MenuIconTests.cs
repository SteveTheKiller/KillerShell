using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using KillerShell.Tests.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Buttons whose icon says what the button does. Nothing is shown: the cards and pages are built and laid out.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class MenuIconTests
{
    [Fact]
    public Task EveryButtonWearsTheIconOfWhatItDoes() => RuntimeComponentProcess.Run(nameof(MenuIconScenario), 180000);
}

public static class MenuIconScenario
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic;
    private const string NewTab = "Open in new tab";

    public static void Run()
    {
        System.Threading.SynchronizationContext.SetSynchronizationContext(new System.Windows.Threading.DispatcherSynchronizationContext());
        // For pictures, a look such as "Dark De". The names below are looked up in English, so another language stops there.
        string[] wanted = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark").Split(' ');
        using var it = new RailWindow(new() { ["Theme"] = wanted[0] }, wanted.ElementAtOrDefault(1) ?? "EnUS") { Last = true };
        var found = new List<string>();
        void Is(string place, string? glyph) => found.Add(place + " " + (string.IsNullOrEmpty(glyph) ? "none" : ((int)glyph![0]).ToString("X4")));
        void Card(string place, ContextMenu card, params string[] ids)
        {
            card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            card.Arrange(new Rect(card.DesiredSize));
            card.UpdateLayout();
            foreach (var button in CardMenus.Buttons(card)) button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
            card.UpdateLayout();
            foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card).Where(part => part.Name == "MenuRoot"))
            {
                root.BeginAnimation(UIElement.OpacityProperty, null);
                root.Opacity = 1;   // a card fades in as it opens, which this one never does
            }
            foreach (string id in ids) Is(place + " " + id, CardMenus.TileButton(card, id)?.Content as string);
            Views.Save(card, place);
        }
        ContextMenu Hide(object owner, string method, params object?[] with) => (ContextMenu)owner.GetType().GetMethod(method, Hidden)!.Invoke(owner, with)!;

        var pane = it.Window.Pane;
        Is("results export", pane.ExportBtn.Content as string);
        Is("terminal clear", pane.TermClearBtn.Content as string);
        foreach (var button in new[] { pane.ExportBtn, pane.TermClearBtn })
        {
            // The two bars are hidden in a tab with neither results nor a shell, so the picture has the button alone.
            ((Panel)button.Parent).Children.Remove(button);
            var ground = new Border { Child = button, Width = 40, Height = 34 };
            ground.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
            ground.Resources.MergedDictionaries.Add(pane.Resources);
            button.Visibility = Visibility.Visible;
            ground.Measure(new Size(40, 34));
            ground.Arrange(new Rect(0, 0, 40, 34));
            Views.Save(ground, button.Name);
        }

        var bar = (ContextMenu)pane.ScopeBar.FindResource("BarMenu");
        bar.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
        Card("menubar", bar, "dualpane");
        found.Add("menubar hidemenubar drawing " + Drawn(CardMenus.TileButton(bar, "hidemenubar")));
        var tools = new ContextMenu();
        it.Window.FillSystemToolsCard(tools, admin: false);
        Card("systemtools", tools, "pcsettings");

        // A plus over words that say Open folder reads as a new folder, so these say what they do: a new tab.
        void Fill(string method, params object?[] with) => it.Window.GetType().GetMethod(method, Hidden)!.Invoke(it.Window, with);
        var tree = CardMenus.TileCard();
        tree.Items.Add(it.Window.GetType().GetMethod("TreeCardTiles", Hidden)!.Invoke(it.Window, [tree, Path.GetTempPath()]));
        var device = CardMenus.TileCard();
        Fill("FillDeviceTreeCard", device, "Phone");
        var row = new Border { DataContext = new Bookmark { Path = @"C:\Windows" }, ContextMenu = new ContextMenu() };
        Fill("BookmarkRow_ContextMenuOpening", row, null);
        foreach (var (place, card) in new[] { ("tree", tree), ("device", device), ("place", row.ContextMenu) })
        {
            Card(place, card, "newtab");
            found.Add(place + " newtab says " + CardMenus.TileButton(card, "newtab")!.Tag);
        }
        Card("editor", it.Window.EditorGearCard(), "linenumbers");
        Card("shell", Hide(new TerminalControl(TerminalSkin.Default) { ShellKind = TerminalShellKind.PowerShell }, "BuildMenu"), "reloadprofile");
        var storage = new StorageAnalyzerControl(Path.GetTempPath());
        var map = Hide(storage, "MapMenu", [null]);
        Card("storage", map, "opentab");
        found.Add("storage opentab says " + CardMenus.TileButton(map, "opentab")!.Tag);
        found.Add("storage bytype drawing " + Drawn(CardMenus.TileButton(map, "bytype")));

        var toggle = (Border)storage.GetType().GetField("_colorTypeBtn", Hidden)!.GetValue(storage)!;
        found.Add("storage color button " + (toggle.Child is DrawnIcon icon ? Drawing(icon) : "a glyph"));
        var strip = new Border { Child = storage, Width = 760, Height = 300 };
        strip.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
        foreach (bool byFolder in new[] { false, true })
        {
            storage.GetType().GetMethod("SetColorMode", Hidden)!.Invoke(storage, [byFolder]);
            strip.Measure(new Size(760, 300));
            strip.Arrange(new Rect(0, 0, 760, 300));
            strip.UpdateLayout();
            var color = toggle.Child is DrawnIcon drawn ? drawn.BorderBrush : ((TextBlock)toggle.Child).Foreground;
            found.Add($"storage color button, {(byFolder ? "off" : "on")}: " + (ReferenceEquals(color, storage.FindResource(byFolder ? "TextBrush" : "SelectionFg")) ? "its color" : "another color"));
            Views.Save(strip, "storage-bar-" + (byFolder ? "folder" : "type"));
        }
        toggle.RaiseEvent(new System.Windows.Input.MouseEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0) { RoutedEvent = System.Windows.Input.Mouse.MouseEnterEvent });
        var under = toggle.Child is DrawnIcon pointed ? pointed.BorderBrush : ((TextBlock)toggle.Child).Foreground;
        found.Add("storage color button, pointer: " + (ReferenceEquals(under, storage.FindResource("PrimaryBrush")) ? "its color" : "another color"));
        storage.Shutdown();

        var numbers = CardMenus.TileButton(it.Window.EditorGearCard(), "linenumbers");
        found.Add("editor drawing " + Drawn(numbers));

        var bell = TrayMenus.Notifications(null!);
        Card("bell", bell);
        found.Add("bell " + string.Join(", ", CardMenus.Buttons(bell).Select(tile => AutomationProperties.GetName(tile) + " " + ((int)((string)tile.Content)[0]).ToString("X4"))));

        var status = new TrayStatus(SoundState.None, new NetworkState(NetworkKind.Wired, true, ""), new BatteryState(64, false, false, 8100));
        var left = Hide(new BarTray(status), "BatteryCard", [null]);
        Card("battery-left", left);
        found.Add("battery left-click drawing " + Drawn(Tile(left, "Power settings")));
        var right = TrayMenus.Battery(null!, status);
        Card("battery-right", right);
        found.Add("battery right-click drawing " + Drawn(Tile(right, "Power settings")));

        // Icons that nothing proves for the font of Windows 10, where a missing one is an empty box.
        var opened = (BarCard)Activator.CreateInstance(typeof(BarCard), Hidden, null, [IntPtr.Zero], null)!;
        var taskbar = TrayMenus.Taskbar(opened, new BarShape(BarEdge.Bottom, 1), (_, _) => { });
        Card("taskbar-card", taskbar);
        found.Add("taskbar auto-hide drawing " + Drawn(Tile(taskbar, MainWindow.LocStatic("Str_Taskbar_AutoHideShort"))));
        var app = new TaskApp("notes", "Notes", @"C:\Apps\Notes.exe");
        var task = TaskCard.Build(opened, new TaskGroup("notes", app, [new OpenWindow(IntPtr.Zero, "Shopping list", IntPtr.Zero, false, app)]), null, () => { });
        Card("task-card", task);
        found.Add("window move drawing " + Drawn(Tile(task, MainWindow.LocStatic("Str_Sys_Move"))));

        const string folder = @"C:\Users\Demo\Documents";
        Assert.NotNull(DemoFs.Find(folder));
        it.Window.GetType().GetField("_menuSeed", Hidden)!.SetValue(it.Window, new SearchResult { FileName = "Documents", FilePath = folder, IsDirectory = true });
        var item = new ContextMenu();
        it.Settings["Card.Results.Hidden"] = "v2:open|copy|exclude|archive/";   // the last two start among the hidden tiles
        Fill("FillResultCard", item, true);
        Card("file-card", item);
        found.Add("file exclude drawing " + Drawn(CardMenus.TileButton(item, "exclude")));
        found.Add("file archive drawing " + Drawn(CardMenus.TileButton(item, "archive")));
        object?[] kept = [item, null];
        object tiles = it.Window.GetType().GetField("_resultTiles", Hidden)!.GetValue(it.Window)!;
        Assert.True((bool)tiles.GetType().GetMethod("TryGetValue")!.Invoke(tiles, kept)!);
        var lines = (List<MenuItem>)kept[1]!.GetType().GetProperty("ArchiveRows", Hidden | BindingFlags.Public)!.GetValue(kept[1])!;
        found.Add("file archive rows " + string.Join(" ", lines.Select(line => line.Icon is DrawnIcon mark ? Drawing(mark) : "glyph")));

        var flyout = new ContextMenu();
        foreach (var line in lines) flyout.Items.Add(line);
        flyout.Items.Add(CardMenus.FlyoutRow("Extract here", "Alt+X", "\uE8B7", (_, _) => { }));   // a glyph under them, to compare
        Card("archive-rows", flyout);

        var bars = new SettingsLook("taskbar");
        bars.Settle(600);
        found.Add("settings hide taskbar " + Beside(bars.Dialog.TaskbarHideWindows, bars.Dialog.TaskbarHideWindows));
        bars.Save("settings-taskbar");
        FoldSection.Reveal(bars.Dialog.TaskbarEdge);
        bars.Settle(200);
        bars.Dialog.TaskbarEdge.BringIntoView(new Rect(0, 0, 10, 160));
        bars.Settle(400);
        found.Add("settings taskbar edge " + Beside(bars.Dialog.TaskbarEdge, (FrameworkElement)bars.Dialog.TaskbarEdge.Parent));
        bars.Save("settings-taskbar-look");
        found.Add("settings auto-hide " + Beside(bars.Dialog.TaskbarAutoHide, bars.Dialog.TaskbarAutoHide));
        bars.Close();

        var start = (IReadOnlyList<LauncherTool>)typeof(Launcher).GetMethod("Tools", Hidden)!.Invoke(null, null)!;
        Is("start pcsettings", ((char)start.Single(tool => tool.Id == "pcsettings").Glyph).ToString());
        var menu = new MenuConnectionsScenario.Menu(center: false);
        menu.Find("pc settings");
        menu.Lay();
        Views.Save(menu.Content, "start");
        Is("start newdoc", Symbol(ById(menu.Content, "LauncherRailNewDocument")));
        menu.Leave();

        var export = it.Window.ExportCard();
        Card("export-card", export, "csv");
        Is("rail newdoc", it.Window.NewDocRailBtn.Content as string);
        var blank = new ContextMenu();
        it.Window.FillEditorRailCard(blank);
        Card("newdoc-card", blank, "newdoc");

        using (var clips = new ClipboardCardScenario.Made())
        {
            clips.Copy("Fairview Dental, 214 Harbor Street, Suite 3");
            clips.Open();
            Is("clipboard clear", Symbol(ById((FrameworkElement)clips.Card.Content, "ClipboardClear")));
            Views.Save((FrameworkElement)clips.Card.Content, "clipboard-card");
        }
        ClipboardPage.Store = () => new ClipboardStandIn();
        var history = new SettingsLook("clipboard");
        history.Page.Refresh();
        history.Settle(300);
        Is("clipboard page clear", Symbol(history.Part<Button>("ClipboardClearAll")));
        history.Save("settings-clipboard");
        history.Close();

        var profiles = new TerminalProfilesDialog();
        var shells = (FrameworkElement)profiles.Content;
        shells.Measure(new Size(720, 520));
        shells.Arrange(new Rect(0, 0, 720, 520));
        shells.UpdateLayout();
        foreach (string does in new[] { "RemoveProfile", "MoveUp", "MoveDown" })
            Is("profiles " + does, MenuBarTabBlendScenario.Descendants<Button>(shells)
                .Single(button => AutomationProperties.GetName(button) == MainWindow.LocStatic("Str_Term_" + does)).Content as string);
        Views.Save(shells, "profiles");
        profiles.Close();

        using (var bluetooth = new BluetoothDevicesStandIn())
        {
            BluetoothPage.Store = () => bluetooth;
            var look = new SettingsLook("bluetooth");
            bluetooth.Bring(look, "devices");
            Is("bluetooth forget", Symbol(look.Parts<Button>().First(button => AutomationProperties.GetAutomationId(button).StartsWith("Forget:"))));
            look.Save("bluetooth");
            look.Close();
        }
        StartupPage.Source = () => [];   // never this PC's own; the page says None, with its icon
        var startup = new SettingsLook("startup");
        startup.Page.Refresh();
        startup.Settle(600);
        Is("startup none", MenuBarTabBlendScenario.Descendants<TextBlock>(startup.Parts<PcRow>().First(row => row.Title.Text == MainWindow.LocStatic("Str_About_None")).Glyph).First().Text);
        found.Add("startup page " + startup.Page.Glyph.ToString("X4"));
        found.Add("startup sidebar " + SettingsMap.Groups.SelectMany(group => group.Entries).Single(entry => entry.Parts.Contains("startup")).Glyph.ToString("X4"));
        found.Add("startup search " + SettingsMap.Parts.Single(part => part.Id == "startup").Glyph.ToString("X4"));
        startup.Save("startup");
        startup.Close();

        Assert.Equal(
        [
            "results export EDE1", "terminal clear E75C",
            "menubar dualpane F57B", "menubar hidemenubar drawing HideBar",
            "systemtools pcsettings F259",
            "tree newtab E710", "tree newtab says " + NewTab, "device newtab E710", "device newtab says " + NewTab, "place newtab E710", "place newtab says " + NewTab,
            "editor linenumbers E8FD",   // names the tile; the drawing is what shows
            "shell reloadprofile E72C",
            "storage opentab E710", "storage opentab says " + NewTab, "storage bytype drawing MapBlocks", "storage color button MapBlocks",
            "storage color button, on: its color", "storage color button, off: its color", "storage color button, pointer: its color",
            "editor drawing LineNumbers",
            "bell Do not disturb E7ED, Notification settings EA8F",
            "battery left-click drawing Plug", "battery right-click drawing Plug",
            "taskbar auto-hide drawing EyeOff", "window move drawing MoveArrows",
            "file exclude drawing EyeOff", "file archive drawing ZippedFolder", "file archive rows ZippedFolder ZippedFolder ZippedFolder",
            "settings hide taskbar EyeOff", "settings taskbar edge MoveArrows", "settings auto-hide EyeOff",
            "start pcsettings F259", "start newdoc E7C3",
            "export-card csv E9F9", "rail newdoc E7C3", "newdoc-card newdoc E7C3",
            "clipboard clear E75C", "clipboard page clear E75C",
            "profiles RemoveProfile E74D", "profiles MoveUp E74A", "profiles MoveDown E74B",
            "bluetooth forget E74D",
            "startup none F103", "startup page F103", "startup sidebar F103", "startup search F103",
        ], found);   // one list, so a failure names every place that is off
    }

    /// <summary>The drawn icon in the same line as a setting, and whether it has the color of the setting's words.</summary>
    private static string Beside(FrameworkElement part, FrameworkElement within)
        => string.Join(" ", MenuBarTabBlendScenario.Descendants<DrawnIcon>(within).Where(mark => Math.Abs(Middle(mark, within) - Middle(part, within)) < 6)
            .Select(mark => Drawing(mark) + (ReferenceEquals(mark.BorderBrush, mark.FindResource("TextBrush")) ? "" : " in another color")).DefaultIfEmpty("none"));

    private static double Middle(FrameworkElement part, FrameworkElement within) => part.TransformToAncestor(within).Transform(new Point(0, part.ActualHeight / 2)).Y;

    private static Button Tile(ContextMenu card, string caption)
        => CardMenus.Buttons(card).Single(button => AutomationProperties.GetName(button) == caption);

    private static Button ById(FrameworkElement within, string id)
        => MenuBarTabBlendScenario.Descendants<Button>(within).Single(button => AutomationProperties.GetAutomationId(button) == id);

    /// <summary>The icon of a button that has words beside it.</summary>
    private static string? Symbol(Button button)
        => button.Content is string text ? text : MenuBarTabBlendScenario.Descendants<TextBlock>(button).Select(part => part.Text).FirstOrDefault(part => part.Length == 1 && part[0] >= 0xE000);

    private static string Drawn(Button? button)
    {
        if (button == null) return "none";
        button.ApplyTemplate();
        button.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        if (button.Template?.FindName("Glyph", button) is not TextBlock glyph) return "none";
        var icon = ((Panel)VisualTreeHelper.GetParent(glyph)).Children.OfType<DrawnIcon>().SingleOrDefault();
        return icon == null ? "none" : Drawing(icon);
    }

    private static string Drawing(DrawnIcon icon) => typeof(DrawnIcon).GetField("_drawing", Hidden)!.GetValue(icon)!.ToString()!;
}
