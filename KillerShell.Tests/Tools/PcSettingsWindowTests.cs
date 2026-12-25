using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PcSettingsWindowTests
{
    [Fact]
    public Task ThePowerPageShowsAndSavesThePlanInUse() => RuntimeComponentProcess.Run(nameof(PowerPageScenario), 120000);

    [Fact]
    public Task TheDisplayPageShowsAChangeUntilItIsKept() => RuntimeComponentProcess.Run(nameof(DisplayPageScenario), 120000);

    [ChangesWindowsFact]
    public Task ADisplayChangeGoesBackUnlessItIsKept() => RuntimeComponentProcess.Run(nameof(RealDisplayScenario), 90000);

    [ChangesWindowsFact]
    public Task AChangeOnThePageReachesWindows() => RuntimeComponentProcess.Run(nameof(RealPowerScenario), 60000);
}

public static class PowerPageScenario
{
    public static void Run()
    {
        var windows = new PowerStandIn();
        PowerPage.Store = () => windows;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        ToolSearchBox.Run(window, "pc settings");
        ShellWindowFixture.PumpUntil(() => MainWindow.PcSettingsWindow != null);
        var dialog = MainWindow.PcSettingsWindow!;
        dialog.Settings.Open("power");
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Box(page, "ScreenPluggedIn")?.SelectedItem != null);
        Assert.Equal(["10 min", "5 min", "Never", "1 hr 30 min"],
            new[] { "ScreenPluggedIn", "ScreenOnBattery", "SleepPluggedIn", "SleepOnBattery" }.Select(id => Chosen(Box(page, id)!)));
        Assert.Equal(0, windows.Writes);   // filling the boxes chooses nothing
        Assert.DoesNotContain(Boxes(page), unnamed => UIElementAutomationPeer.CreatePeerForElement(unnamed).GetName().Length == 0);

        // The keyboard stays in the box the change was made in.
        var box = Box(page, "SleepPluggedIn")!;
        window.Activate();
        box.Focus();
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "30 min");
        ShellWindowFixture.PumpUntil(() => windows.Times[(PowerTime.Sleep, false)] == 1800 && windows.Writes == 1);
        Views.Pump(200);
        Assert.Same(box, Box(page, "SleepPluggedIn"));
        Assert.Equal("30 min", Chosen(box));

        // A refusal says so, and the box goes back to what Windows has.
        windows.Refuses = true;
        box.SelectedIndex = 0;
        ShellWindowFixture.PumpUntil(() => dialog.Message == MainWindow.LocStatic("Str_Assoc_Failed") && Chosen(box) == "30 min");
        // The message goes once a change is accepted.
        windows.Refuses = false;
        box.SelectedIndex = 0;
        ShellWindowFixture.PumpUntil(() => dialog.Message == MainWindow.LocStatic("Str_Status_Ready"));
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "30 min");
        ShellWindowFixture.PumpUntil(() => windows.Times[(PowerTime.Sleep, false)] == 1800);

        // A button's choices are the ones this computer has.
        Assert.Equal(("Shut down", "Do nothing"), (Chosen(Box(page, "PowerButtonPluggedIn")!), Chosen(Box(page, "LidPluggedIn")!)));
        Assert.Equal(["Do nothing", "Sleep", "Shut down"], Box(page, "LidPluggedIn")!.Items.Cast<ComboBoxItem>().Select(item => (string)item.Content));
        Box(page, "LidPluggedIn")!.SelectedIndex = 1;
        ShellWindowFixture.PumpUntil(() => windows.Times[(PowerTime.Lid, false)] == 1);

        // Asking for it again goes back to the same window.
        var first = MainWindow.PcSettingsWindow;
        window.OpenPcSettings("power");
        Assert.Same(first, MainWindow.PcSettingsWindow);
        Assert.Equal("power", MainWindow.PcSettingsPage(["KillerShell.exe", MainWindow.PcSettingsFlag + ":" + page.Id]));

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.EnUS, Theme.Delirium), (Locale.EnUS, Theme.Sepulchre), (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Assert.Equal(PowerSettings.Words(1800, MainWindow.LocStatic), Chosen(box));
            // The page fills the window under the tabs, with no dead strip beside it.
            Assert.True(page.ActualWidth >= dialog.Settings.ActualWidth - 60, $"{page.ActualWidth} in {dialog.Settings.ActualWidth}");
            foreach (var combo in Boxes(page).Where(box => box.IsVisible)) Assert.True(combo.ActualWidth >= 199, combo.ActualWidth.ToString());
            Views.Save((FrameworkElement)dialog.Content, $"pcsettings-{locale}-{theme}".ToLowerInvariant());
        }

        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();

        ThemeManager.Apply(Theme.Dark);
        var tools = (ContextMenu)window.SystemToolsRailBtn.Resources["SystemToolsMenu"];
        window.FillSystemToolsCard(tools, admin: false);
        Views.Show(tools, window, "pcsettings-tools-card");

        // A policy grays its own time and says why. A computer with no battery has no battery rows.
        windows.HasBattery = false;
        windows.Locked = PowerTime.Screen;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => Boxes(page).Count() == 4);
        Assert.Equal((false, true), (Box(page, "ScreenPluggedIn")!.IsEnabled, Box(page, "SleepPluggedIn")!.IsEnabled));
        Assert.Contains(MenuBarTabBlendScenario.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == MainWindow.LocStatic("Str_Pc_Policy"));
        Views.Save((FrameworkElement)dialog.Content, "pcsettings-desktop-policy");
        dialog.Width = dialog.MinWidth;
        Views.Pump(300);
        Views.Save((FrameworkElement)dialog.Content, "pcsettings-narrow");

        dialog.Close();
        ShellWindowFixture.PumpUntil(() => MainWindow.PcSettingsWindow == null);
    }

    internal static IEnumerable<ComboBox> Boxes(PcPage page) => MenuBarTabBlendScenario.Descendants<ComboBox>(page);

    internal static ComboBox? Box(PcPage page, string id) => Boxes(page).FirstOrDefault(box => AutomationProperties.GetAutomationId(box) == id);

    internal static string Chosen(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Content;

    private sealed class PowerStandIn : IPowerStore
    {
        private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
        internal readonly Dictionary<(PowerTime, bool), uint> Times = new()
        {
            [(PowerTime.Screen, false)] = 600, [(PowerTime.Screen, true)] = 300, [(PowerTime.Sleep, false)] = 0, [(PowerTime.Sleep, true)] = 5400,
            [(PowerTime.PowerButton, false)] = 3, [(PowerTime.PowerButton, true)] = 1, [(PowerTime.Lid, false)] = 0, [(PowerTime.Lid, true)] = 1,
        };
        public bool CanHibernate => false;
        public bool Has(PowerTime button) => button == PowerTime.PowerButton || (button == PowerTime.Lid && HasBattery);
        internal int Writes;
        internal volatile bool Refuses;
        internal PowerTime? Locked;

        public bool HasBattery { get; set; } = true;
        public bool CanSleep => true;
        public bool Allowed(PowerTime time, bool onBattery) => Locked != time;
        public IReadOnlyList<PowerPlan> Plans() => [new(Balanced, "Balanced"), new(new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"), "Power saver")];
        public Guid? Active() => Balanced;
        public bool Activate(Guid plan) => !Refuses;
        public uint? Read(Guid plan, PowerTime time, bool onBattery) => Times[(time, onBattery)];

        public bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds)
        {
            if (Refuses) return false;
            Times[(time, onBattery)] = seconds;
            Writes++;
            return true;
        }
    }
}

public static class DisplayPageScenario
{
    public static void Run()
    {
        var windows = new TwoScreens();
        DisplayPage.Store = () => windows;
        DisplayPage.Seconds = 3;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("display");
        var dialog = MainWindow.PcSettingsWindow!;
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Box("Resolution").SelectedItem != null);
        Assert.Equal(["Monitor 1 (main), 2560 x 1440", "2560 x 1440", "120 Hz", "Landscape"],
            new[] { "Screen", "Resolution", "RefreshRate", "Orientation" }.Select(id => Plain(PowerPageScenario.Chosen(Box(id)))));
        Assert.Equal((0, false, false), (windows.Changes, Button("MakeMain").IsVisible, Button("KeepDisplay").IsVisible));

        // A change is shown, asked about, and goes back by itself.
        window.Activate();
        Pick("Resolution", "1920 x 1080");
        ShellWindowFixture.PumpUntil(() => Button("KeepDisplay").IsVisible);
        Assert.Equal(new DisplayMode(1920, 1080, 120, 0), windows.Shown["\\\\.\\DISPLAY1"]);
        Assert.False(Box("Resolution").IsEnabled);
        Assert.True(Button("UndoDisplay").IsKeyboardFocused);
        ShellWindowFixture.PumpUntil(() => !Button("KeepDisplay").IsVisible, diagnostic: () => "the change never went back");
        Assert.Equal((2560, 0), (windows.Shown["\\\\.\\DISPLAY1"].Width, windows.Saves));
        Assert.Equal("2560 x 1440", Plain(PowerPageScenario.Chosen(Box("Resolution"))));
        Assert.True(Box("Resolution").IsKeyboardFocusWithin);

        // How the monitors are used together is asked about in the same way.
        Pick("DisplayLayout", "Duplicate");
        ShellWindowFixture.PumpUntil(() => Button("UndoDisplay").IsVisible);
        Assert.Equal(DisplayLayout.Duplicate, windows.Layout());
        Click("UndoDisplay");
        ShellWindowFixture.PumpUntil(() => windows.Layout() == DisplayLayout.Extend && !Button("UndoDisplay").IsVisible);

        // The map draws each monitor in its place. An arrow key sends one to that side of the rest.
        var boxes = MenuBarTabBlendScenario.Descendants<DisplayMap.Box>(page).OrderBy(box => box.Id).ToArray();
        Assert.Equal(2, boxes.Length);
        Assert.True(Canvas.GetLeft(boxes[0]) + boxes[0].Width <= Canvas.GetLeft(boxes[1]) + 1);
        Assert.True(boxes[1].Height > boxes[1].Width);
        boxes[1].RaiseEvent(new System.Windows.Input.KeyEventArgs(System.Windows.Input.Keyboard.PrimaryDevice, PresentationSource.FromVisual(page), 0, System.Windows.Input.Key.Left)
            { RoutedEvent = System.Windows.Input.Keyboard.KeyDownEvent });
        ShellWindowFixture.PumpUntil(() => windows.Places.Count == 2);
        Assert.Equal(("\\\\.\\DISPLAY2", -1080, 0), windows.Places[1]);
        ShellWindowFixture.PumpUntil(() => PowerPageScenario.Chosen(Box("Screen")).Contains("2"));

        // A screen reader hears the boxes as a choice of monitors, and which one is chosen.
        var peers = boxes.Select(box => UIElementAutomationPeer.CreatePeerForElement(box)).ToArray();
        Assert.All(peers, peer => Assert.Equal(AutomationControlType.ListItem, peer.GetAutomationControlType()));
        Assert.Equal([false, true], peers.Select(peer => ((System.Windows.Automation.Provider.ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)).IsSelected));

        // A monitor unplugged while another is being dragged takes its box with it when the drag ends.
        boxes[0].RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Assert.True(boxes[0].IsMouseCaptured);
        windows.Shown.TryRemove("\\\\.\\DISPLAY2", out var unplugged);
        page.Refresh();
        Views.Pump(800);
        boxes[0].ReleaseMouseCapture();
        ShellWindowFixture.PumpUntil(() => MenuBarTabBlendScenario.Descendants<DisplayMap.Box>(page).Count() == 1);
        windows.Shown["\\\\.\\DISPLAY2"] = unplugged!;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => MenuBarTabBlendScenario.Descendants<DisplayMap.Box>(page).Count() == 2);
        boxes = MenuBarTabBlendScenario.Descendants<DisplayMap.Box>(page).OrderBy(box => box.Id).ToArray();
        Pick("Screen", "Monitor 1 (main), 2560 x 1440");
        ShellWindowFixture.PumpUntil(() => Plain(PowerPageScenario.Chosen(Box("Resolution"))) == "2560 x 1440");

        // Going to another tab and back doesn't start the count again.
        DisplayPage.Seconds = 60;
        Pick("RefreshRate", "60 Hz");
        ShellWindowFixture.PumpUntil(() => Button("KeepDisplay").IsVisible);
        Views.Pump(2500);
        dialog.Settings.Visibility = Visibility.Collapsed;
        Views.Pump(200);
        dialog.Settings.Visibility = Visibility.Visible;
        Views.Pump(500);
        Assert.DoesNotContain("60", Question());
        Click("KeepDisplay");
        ShellWindowFixture.PumpUntil(() => windows.Saves == 1 && !Button("KeepDisplay").IsVisible);
        Assert.Equal(60, windows.Shown["\\\\.\\DISPLAY1"].Hertz);

        // The other monitor, turned on its side, can be the main one.
        Pick("Screen", "Monitor 2, 1080 x 1920");
        ShellWindowFixture.PumpUntil(() => Button("MakeMain").IsVisible);
        Assert.Equal("Portrait", PowerPageScenario.Chosen(Box("Orientation")));
        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Pick("Orientation", MainWindow.LocStatic("Str_Pc_LandscapeFlipped"));
            ShellWindowFixture.PumpUntil(() => Button("KeepDisplay").IsVisible);
            Views.Pump(400);
            Views.Save((FrameworkElement)dialog.Content, $"display-{locale}-{theme}".ToLowerInvariant());
            Click("UndoDisplay");
            ShellWindowFixture.PumpUntil(() => !Button("KeepDisplay").IsVisible && PowerPageScenario.Chosen(Box("Orientation")) == MainWindow.LocStatic("Str_Pc_Portrait"));
        }
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        window.RelocalizeDynamicUi();
        dialog.Width = dialog.MinWidth;
        Views.Pump(400);
        Views.Save((FrameworkElement)dialog.Content, "display-narrow");
        Click("MakeMain");
        ShellWindowFixture.PumpUntil(() => windows.Main == "\\\\.\\DISPLAY2" && !Button("MakeMain").IsVisible);

        // Closing the tab on an open question puts the screen back.
        var before = windows.Shown["\\\\.\\DISPLAY2"];
        Pick("Orientation", "Landscape");
        ShellWindowFixture.PumpUntil(() => Button("KeepDisplay").IsVisible);
        dialog.Close();
        ShellWindowFixture.PumpUntil(() => MainWindow.PcSettingsWindow == null);
        Assert.Equal((before, 1), (windows.Shown["\\\\.\\DISPLAY2"], windows.Saves));

        ComboBox Box(string id) => PowerPageScenario.Box(page, id)!;
        Button Button(string id) => MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == id);
        void Click(string id) => Button(id).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        string Question() => MenuBarTabBlendScenario.Descendants<TextBlock>(page).Single(text => AutomationProperties.GetLiveSetting(text) == AutomationLiveSetting.Polite).Text;
        void Pick(string id, string name)
        {
            // The choices are read again after a change of language.
            ShellWindowFixture.PumpUntil(() => Box(id).IsEnabled && Box(id).Items.Cast<ComboBoxItem>().Any(item => Plain((string)item.Content) == name));
            Box(id).Focus();
            Box(id).SelectedItem = Box(id).Items.Cast<ComboBoxItem>().Single(item => Plain((string)item.Content) == name);
        }
    }

    // Without the marks that keep a size in reading order.
    private static string Plain(string text) => text.Replace(((char)0x200E).ToString(), "").Replace(((char)0x200F).ToString(), "");

    private sealed class TwoScreens : IDisplayStore
    {
        internal readonly System.Collections.Concurrent.ConcurrentDictionary<string, DisplayMode> Shown = new()
        {
            ["\\\\.\\DISPLAY1"] = new(2560, 1440, 120, 0), ["\\\\.\\DISPLAY2"] = new(1080, 1920, 60, 1),
        };
        internal volatile string Main = "\\\\.\\DISPLAY1";
        internal volatile int Changes, Saves;
        internal volatile int Together = (int)DisplayLayout.Extend;
        internal IReadOnlyList<(string Screen, int X, int Y)> Places = [];

        public DisplayLayout? Layout() => (DisplayLayout)Together;

        public bool SetLayout(DisplayLayout layout)
        {
            Together = (int)layout;
            return true;
        }

        public IReadOnlyList<DisplayScreen> Screens()
            => [.. Shown.OrderBy(screen => screen.Key).Select(screen => new DisplayScreen(screen.Key, screen.Key == Main ? 0 : screen.Key == "\\\\.\\DISPLAY1" ? -2560 : 2560, 0, screen.Value))];

        public IReadOnlyList<DisplayMode> Modes(string screen)
            => [.. from size in new[] { (2560, 1440), (1920, 1080), (1280, 720) }
                   from hertz in new[] { 60, 120 }
                   let turned = Shown[screen].Turn % 2 == 1
                   select new DisplayMode(turned ? size.Item2 : size.Item1, turned ? size.Item1 : size.Item2, hertz, Shown[screen].Turn)];

        public bool Show(string screen, DisplayMode mode)
        {
            Shown[screen] = mode;
            Changes++;
            return true;
        }

        public bool Save(string screen, DisplayMode mode)
        {
            Saves++;
            return true;
        }

        public bool Arrange(IReadOnlyList<(string Screen, int X, int Y)> places)
        {
            Places = places;
            Main = places.Single(place => (place.X, place.Y) == (0, 0)).Screen;
            return true;
        }
    }
}

public static class RealDisplayScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsDisplay();
        var screen = windows.Screens().Single(found => found.IsMain);
        var before = screen.Mode;
        var other = DisplaySettings.Sizes(windows.Modes(screen.Id), before).First(size => size != (before.Width, before.Height) && size.Width >= 1024);
        Console.WriteLine($"{windows.Modes(screen.Id).Count} modes, from {before} to {other}");
        DisplayPage.Seconds = 4;
        try
        {
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("display");
            var page = MainWindow.PcSettingsWindow!.Settings.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "Resolution")?.SelectedItem != null);
            var box = PowerPageScenario.Box(page, "Resolution")!;

            // Shown but not saved, then back on its own.
            Pick();
            ShellWindowFixture.PumpUntil(() => Size() == other);
            Assert.Equal((before.Width, before.Height), Saved(screen.Id));
            ShellWindowFixture.PumpUntil(() => Size() == (before.Width, before.Height));

            // Kept, so it is saved.
            ShellWindowFixture.PumpUntil(() => box.IsEnabled && other != (((int, int))((ComboBoxItem)box.SelectedItem).Tag));
            Pick();
            ShellWindowFixture.PumpUntil(() => Size() == other && Keep().IsVisible);
            Views.Save((FrameworkElement)fixture.Window.Content, "display-real");
            Keep().RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => Saved(screen.Id) == other);

            void Pick() => box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => other.Equals(item.Tag));
            Button Keep() => MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == "KeepDisplay");
        }
        finally
        {
            Assert.True(windows.Show(screen.Id, before) && windows.Save(screen.Id, before));
        }
        Assert.Equal((before, (before.Width, before.Height)), (windows.Screens().Single(found => found.IsMain).Mode, Saved(screen.Id)));

        (int, int) Size() => windows.Screens().Single(found => found.Id == screen.Id).Mode is var mode ? (mode.Width, mode.Height) : default;
    }

    // What Windows goes back to at the next sign-in.
    private static (int, int) Saved(string screen)
    {
        byte[] mode = new byte[220];   // DEVMODEW
        mode[68] = 220;
        Assert.True(EnumDisplaySettings(screen, -2, mode));
        return (BitConverter.ToInt32(mode, 172), BitConverter.ToInt32(mode, 176));
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern bool EnumDisplaySettings(string screen, int which, [System.Runtime.InteropServices.In, System.Runtime.InteropServices.Out] byte[] mode);
}

public static class RealPowerScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsPower();
        var plan = windows.Active()!.Value;
        uint before = windows.Read(plan, PowerTime.Screen, onBattery: false)!.Value;
        try
        {
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("power");
            var page = MainWindow.PcSettingsWindow!.Settings.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "ScreenPluggedIn")?.SelectedItem != null);
            var box = PowerPageScenario.Box(page, "ScreenPluggedIn")!;
            Assert.Equal(before, ((ComboBoxItem)box.SelectedItem).Tag);

            uint other = before == 18000 ? 14400u : 18000u;
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => other.Equals(item.Tag));
            ShellWindowFixture.PumpUntil(() => windows.Read(plan, PowerTime.Screen, onBattery: false) == other);
            Views.Save((FrameworkElement)fixture.Window.Content, "pcsettings-real");
        }
        finally
        {
            Assert.True(windows.Write(plan, PowerTime.Screen, onBattery: false, before) && windows.Activate(plan));
        }
        Assert.Equal((before, plan), (windows.Read(plan, PowerTime.Screen, onBattery: false)!.Value, windows.Active()!.Value));
    }
}
