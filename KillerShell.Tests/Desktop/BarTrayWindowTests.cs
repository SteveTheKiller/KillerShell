using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BarTrayWindowTests
{
    [Fact]
    public Task TheTrayFitsTheBarAndItsCardsOpenBesideIt()
        => RuntimeComponentProcess.Run(nameof(BarTrayScenario), 240000);

    [Fact]
    public Task EveryClockFaceFitsTheBar()
        => RuntimeComponentProcess.Run(nameof(BarClockScenario), 120000);

    [Fact]
    public Task EveryClockSizeFitsTheBar()
        => RuntimeComponentProcess.Run(nameof(BarClockSizeScenario), 480000);

    [Fact]
    public Task ABarGivesItsEdgeBack()
        => RuntimeComponentProcess.Run(nameof(BarEdgeScenario), 60000);
}

/// <summary>Every clock face (Desktop/ClockFace.cs), level and upright, in the real bar. With KILLERSHELL_UI_EVIDENCE
/// set, each is saved as a picture.</summary>
public static class BarClockScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var status = new TrayStatus(new SoundState("Speakers", 40, false), new NetworkState(NetworkKind.Wireless, true, "Home network"), null);
        ThemeManager.Apply(Theme.TrashPolka);
        foreach (string style in ClockFace.Styles)
            foreach (var (edge, color, seconds) in new[] { (BarEdge.Bottom, "", true), (BarEdge.Left, "Yellow", false), (BarEdge.Bottom, "Accent", false) })
                BarTrayScenario.Open(screen, new BarShape(edge, 48) { ClockStyle = style, ClockColor = color, ClockSeconds = seconds, ClockFont = style == ClockFace.Text ? "Lacquer" : "" },
                    status, bar =>
                {
                    var clock = BarTrayScenario.Find(bar, "BarClock");
                    var content = (FrameworkElement)bar.Content;
                    var place = clock.TransformToAncestor(content).TransformBounds(new Rect(clock.RenderSize));
                    string name = $"clock-{(style.Length == 0 ? "text" : style)}-{edge}-{(color.Length == 0 ? "theme" : color)}".ToLowerInvariant();
                    Assert.True(new Rect(content.RenderSize).Contains(place), $"{name}: the clock is at {place} in {content.RenderSize}.");
                    Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(clock)), name);
                    BarTrayScenario.Save(clock, name);
                });
    }
}

/// <summary>A bar that is turned off leaves its edge of the screen to the windows again.</summary>
public static class BarEdgeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        static DesktopNative.Screen Main() => DesktopNative.Screens().First(s => s.IsMain);
        var status = new TrayStatus(SoundState.None, new NetworkState(NetworkKind.Wired, true, ""), null);
        var before = Main().WorkArea;
        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
        {
            BarTrayScenario.Open(Main(), new BarShape(edge, 40), status, _ => Assert.NotEqual(before, Main().WorkArea));
            Assert.True(before.Equals(Main().WorkArea), $"The {edge} bar is gone and still has its edge.");
        }
    }
}

/// <summary>Every clock face at every size (ClockFace.Sizes) on thin and thick bars, level and upright.</summary>
public static class BarClockSizeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var status = new TrayStatus(new SoundState("Speakers", 40, false), new NetworkState(NetworkKind.Wireless, true, "Home network"), null);
        ThemeManager.Apply(Theme.TrashPolka);

        // Each size on the thinnest bar, the one a bar starts at and the thickest. A large clock grows only as far as the bar.
        foreach (string style in ClockFace.Styles)
            foreach (var (size, _) in ClockFace.Sizes)
                foreach (int thickness in new[] { BarShape.Smallest, BarShape.FirstSize, BarShape.Largest })
                    foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Left })
                        BarTrayScenario.Open(screen, new BarShape(edge, thickness) { ClockStyle = style, ClockSize = size, ClockSeconds = true }, status, bar =>
                        {
                            var clock = BarTrayScenario.Find(bar, "BarClock");
                            var content = (FrameworkElement)bar.Content;
                            var place = clock.TransformToAncestor(content).TransformBounds(new Rect(clock.RenderSize));
                            var face= (FrameworkElement)clock.Content;
                            var drawn = face.TransformToAncestor(content).TransformBounds(new Rect(face.RenderSize));
                            string name = $"clock-size-{(style.Length == 0 ? "text" : style)}-{(size.Length == 0 ? "medium" : size)}-{edge}-{thickness}".ToLowerInvariant();
                            Assert.True(new Rect(content.RenderSize).Contains(place), $"{name}: the clock is at {place} in {content.RenderSize}.");
                            Assert.True(new Rect(content.RenderSize).Contains(drawn), $"{name}: the face is at {drawn} in {content.RenderSize}.");
                            if (thickness == BarShape.FirstSize && edge == BarEdge.Bottom) BarTrayScenario.Save(clock, name);
                        });

        // At the size a bar starts at, a large face is bigger than a medium one, and a small one smaller.
        foreach (string style in new[] { ClockFace.Text, ClockFace.Led, ClockFace.Flip })
        {
            double Tall(string size)
            {
                var face = ClockFace.Build(new BarShape(BarEdge.Bottom, BarShape.FirstSize) { ClockStyle = style, ClockSize = size }, new DateTime(2026, 12, 17, 11, 35, 0), BarShape.FirstSize - 10);
                face.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return face.DesiredSize.Height;
            }
            Assert.True(Tall("Small") < Tall("") && Tall("") < Tall("Large"), $"{style}: small {Tall("Small")}, medium {Tall("")}, large {Tall("Large")}.");
        }
    }
}

/// <summary>
/// The real bar on the main screen, with sound, a network and a battery the test made up, so it draws the same on a PC
/// without them. With KILLERSHELL_UI_EVIDENCE set, the bar and its cards are saved as pictures.
/// </summary>
public static class BarTrayScenario
{
    private static readonly string[] Ids = ["BarHiddenIcons", "BarNetwork", "BarBluetooth", "BarSound", "BarBattery", "BarNotifications"];

    /// <summary>What a right-click offers on each, in order.</summary>
    private static readonly (string Id, string[] Tiles)[] Menus =
    [
        ("BarHiddenIcons", ["Choose icons"]),
        ("BarNetwork", ["Network settings", "Network adapters"]),
        ("BarBluetooth", ["Add a device", "Send a file", "Receive a file", "Bluetooth settings"]),
        ("BarSound", ["Mute", "Volume mixer", "Sound devices", "Sound settings"]),
        ("BarBattery", ["Power settings", "Power options"]),
        ("BarNotifications", ["Notification settings"]),
        ("BarClock", ["Date and time", "Notification settings"]),
        ("BarMenu", ["Show names", "Auto-hide", "Screen edge", "Processes", "Taskbar settings"]),   // the bar's own card
    ];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        App.ScrollLongCardTitles();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var sound = new SoundState("Speakers (High Definition Audio Device)", 40, false);
        var network = new NetworkState(NetworkKind.Wireless, true, "Home network");
        var battery = new BatteryState(64, false, false, 8100);

        ThemeManager.Apply(Theme.Dark);
        Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, battery), SavesWhatIsChosen);

        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(Theme.Dark);
                Open(screen, new BarShape(edge, 48), new TrayStatus(sound, network, battery, bluetooth: true),
                    bar => Check(bar, screen, $"tray-{edge}-{locale}".ToLowerInvariant()));
            }

        LocaleManager.Apply(Locale.EnUS);
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound with { Muted = true }, network with { Internet = false }, battery with { Percent = 8 }, bluetooth: true), bar =>
            {
                Save((FrameworkElement)bar.Content, $"tray-theme-{theme}-bar".ToLowerInvariant());
                Assert.Equal("attention", Find(bar, "BarBattery").Tag);
                WithCard(bar, "BarBluetooth", card => Save(Root(card), $"tray-theme-{theme}-right".ToLowerInvariant()), RightClick);
                WithCard(bar, "BarMenu", card => Save(Root(card), $"tray-theme-{theme}-taskbar".ToLowerInvariant()), RightClick);
                WithCard(bar, "BarSound", card => Save(Root(card), $"tray-theme-{theme}-card".ToLowerInvariant()));
            });
        }

        // Nothing to show for a battery the PC doesn't have, and no slider for sound it can't make.
        ThemeManager.Apply(Theme.Dark);
        Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(SoundState.None, new NetworkState(NetworkKind.None, false, ""), null), bar =>
        {
            Assert.Equal(Ids.Where(id => id is not ("BarBattery" or "BarBluetooth")), Ids.Where(id => Find(bar, id).IsVisible));
            Assert.Equal(("No sound device", "Not connected"), (AutomationProperties.GetName(Find(bar, "BarSound")), AutomationProperties.GetName(Find(bar, "BarNetwork"))));
            WithCard(bar, "BarSound", card => Assert.Empty(Inside<Slider>(card)));
            Save((FrameworkElement)bar.Content, "tray-nothing");
            bar.ShowTray(false);
            Pump(100);
            Assert.DoesNotContain(Ids, id => Find(bar, id).IsVisible);
        });
    }

    /// <summary>Windows says when an app fills the screen, and doesn't always say when it stops.</summary>
    internal static void StaysOnTop(BarWindow bar, DesktopNative.Screen screen)
    {
        var handle = new WindowInteropHelper(bar).Handle;
        bool OnTop() => Shows(handle);
        void Say(bool full) => BarTrayScenario.Say(handle, full);

        Say(full: true);
        Pump(1500);
        Assert.True(OnTop(), "Nothing fills the screen, and the bar stayed behind the windows.");

        var at = screen.Bounds;
        const int popup = unchecked((int)0x90000000);   // WS_POPUP, WS_VISIBLE
        using (var full = new HwndSource(new HwndSourceParameters("full screen") { WindowStyle = popup, PositionX = at.Left, PositionY = at.Top, Width = at.Width, Height = at.Height }))
        {
            ToFront(full);
            Say(full: true);
            Pump(1500);
            Assert.False(OnTop(), "The bar came back over an app that fills the screen.");
            bar.Place(new BarShape(BarEdge.Bottom, 40));
            Assert.False(OnTop(), "Moving the bar put it over an app that fills the screen.");

            // A remote desktop that fills every screen stays open behind the window in use.
            using (var inFront = new HwndSource(new HwndSourceParameters("in front") { WindowStyle = 0x10CF0000, PositionX = at.Left + 100, PositionY = at.Top + 100, Width = 600, Height = 400 }))
            {
                ToFront(inFront);
                Pump(1500);
                Assert.True(OnTop(), "The app that fills the screen is behind a window, and so is the bar.");
                Say(full: true);
                Pump(1500);
                Assert.True(OnTop(), "The bar went behind a window that doesn't fill the screen.");
            }
            Say(full: true);
            Pump(1500);
            Assert.False(OnTop(), "The app that fills the screen is in front again, and the bar is over it.");

            // A screenshot tool's picture over it, whether or not Windows says so, and then the app is all there is again.
            foreach (bool said in new[] { false, true })
            {
                using (var over = new HwndSource(new HwndSourceParameters("over it") { WindowStyle = popup, PositionX = at.Left, PositionY = at.Top, Width = at.Width, Height = at.Height }))
                {
                    if (said) Say(full: true);   // a moment before it is in front
                    ToFront(over);
                    Pump(800);
                    Assert.False(OnTop(), $"The bar came out over a picture of the screen (said: {said}).");
                }
                Pump(1500);
                Assert.False(OnTop(), $"The picture is gone, and the bar is over the app that still fills the screen (said: {said}).");
            }
        }
        Pump(1500);
        Assert.True(OnTop(), "The app that filled the screen is gone, and the bar stayed behind the windows.");

        // A screenshot tool's picture of the screen goes over a remote desktop that fills it too. Windows says the picture
        // fills the screen and doesn't say when it is gone, and it never said so of the remote desktop.
        Say(full: false);
        using (var remote = new HwndSource(new HwndSourceParameters("remote desktop") { WindowStyle = popup, PositionX = at.Left, PositionY = at.Top, Width = at.Width, Height = at.Height }))
        {
            ToFront(remote);
            Pump(1500);
            Say(full: false);   // some Windows do announce a window the test made, and this is about the ones that don't
            Pump(300);
            Assert.True(OnTop(), "Windows never said the remote desktop fills the screen, and the bar went behind it.");
            foreach (bool early in new[] { false, true })
            {
                using (var picture = new HwndSource(new HwndSourceParameters("screenshot") { WindowStyle = popup, PositionX = at.Left, PositionY = at.Top, Width = at.Width, Height = at.Height }))
                {
                    if (early) { DesktopNative.SetWindowPos(picture.Handle, remote.Handle, 0, 0, 0, 0, 0x13); Say(full: true); }
                    ToFront(picture);
                    if (!early) Say(full: true);
                    Pump(800);
                    Assert.False(OnTop(), $"The bar came back over the screenshot tool's picture (early: {early}).");
                }
                Pump(1500);
                Assert.True(OnTop(), $"The screenshot tool's picture is gone, and the bar stayed behind the remote desktop (early: {early}).");
            }
        }
    }

    // Windows opens a background program's window behind the one in use. Above all others and back again ends up in front.
    internal static void ToFront(HwndSource window)
    {
        foreach (int place in new[] { -1, -2 }) DesktopNative.SetWindowPos(window.Handle, new IntPtr(place), 0, 0, 0, 0, 0x13);
    }

    /// <summary>A window over the whole screen, as a game, a video or a remote desktop has.</summary>
    internal static HwndSource Full(string name, DesktopNative.Screen screen) => new(new HwndSourceParameters(name)
    {
        WindowStyle = unchecked((int)0x90000000), PositionX = screen.Bounds.Left, PositionY = screen.Bounds.Top, Width = screen.Bounds.Width, Height = screen.Bounds.Height,   // WS_POPUP, WS_VISIBLE
    });

    /// <summary>What Windows tells a bar when an app fills the screen, or stops.</summary>
    internal static void Say(IntPtr bar, bool full) => SendMessage(bar, 0x8001, new IntPtr(DesktopNative.AbnFullScreenApp), new IntPtr(full ? 1 : 0));

    /// <summary>The bar can be seen above the other windows.</summary>
    internal static bool Shows(IntPtr bar)
        => IsWindowVisible(bar) && (DesktopNative.ExtendedStyle(bar) & 8) != 0 && DwmGetWindowAttribute(bar, 14, out int cloaked, sizeof(int)) == 0 && cloaked == 0;

    [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
    [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    [DllImport("user32.dll")] private static extern IntPtr SendMessage(IntPtr window, int message, IntPtr wParam, IntPtr lParam);

    private static void Check(BarWindow bar, DesktopNative.Screen screen, string name)
    {
        var content = (FrameworkElement)bar.Content;
        Save(content, name + "-bar");
        var inBar = new Rect(content.RenderSize);
        foreach (string id in Ids)
        {
            var button = Find(bar, id);
            var place = button.TransformToAncestor(content).TransformBounds(new Rect(button.RenderSize));
            Assert.True(button.IsVisible && inBar.Contains(place), $"{name}: {id} is at {place} in {inBar}.");
            Assert.False(string.IsNullOrEmpty(AutomationProperties.GetName(button)), $"{name}: {id} has no name.");
        }
        if (name.EndsWith("enus"))
            Assert.Equal(("Speakers (High Definition Audio Device), Volume 40%", "Battery 64%, 2:15 left"),
                (AutomationProperties.GetName(Find(bar, "BarSound")), AutomationProperties.GetName(Find(bar, "BarBattery"))));

        var barPlace = OnScreen(content);
        double scale = PresentationSource.FromVisual(bar).CompositionTarget.TransformToDevice.M11;
        void Fits(ContextMenu card, string id)
        {
            // The card's own edge. Its shadow may run under the bar or off the screen.
            var place = OnScreen(Root(card));
            var room = new Rect(screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);
            room.Inflate(-7 * scale, -7 * scale);
            Assert.True(room.Contains(place), $"{name}: the {id} card is at {place}, with {room} to be in.");
            var near = barPlace;
            near.Inflate(7 * scale, 7 * scale);
            Assert.False(near.IntersectsWith(place), $"{name}: the {id} card at {place} touches the bar at {barPlace}.");
            // Only a name too long for a card of full width is cut off.
            foreach (var clip in Inside<Border>(card).Where(part => part.ClipToBounds && part.Child is StackPanel { Orientation: Orientation.Horizontal }))
                if (Inside<TextBlock>(clip).FirstOrDefault() is { } line && card.ActualWidth < 404)
                    Assert.True(line.ActualWidth <= clip.ActualWidth + 0.5, $"{name}: the {id} card cuts off \"{line.Text}\", {line.ActualWidth} wide in {clip.ActualWidth}.");
        }
        foreach (string id in new[] { "BarNetwork", "BarBluetooth", "BarSound", "BarBattery", "BarClock" })
            WithCard(bar, id, card =>
            {
                Save(Root(card), name + "-" + id.Substring(3).ToLowerInvariant());
                Fits(card, id);
                if (id == "BarSound") Assert.Equal(40, Inside<Slider>(card).Single().Value);
                // The clock shows this month, today picked out, as Windows' own does.
                if (id == "BarClock") Assert.Equal(DateTime.Today, Inside<Calendar>(card).Single().SelectedDate);
            });
        foreach (var (id, tiles) in Menus)
            WithCard(bar, id, card =>
            {
                Save(Root(card), name + "-right-" + id.Substring(3).ToLowerInvariant());
                Fits(card, id);
                // Without a mark after it, the last bracket of an English name goes to the wrong end of an Arabic line.
                if (id == "BarSound") Assert.Contains(Inside<TextBlock>(card), line => line.Text.EndsWith("Audio Device)‎", StringComparison.Ordinal));
                // The clock's month has buttons of its own; the tiles are the rest.
                var tileButtons = Inside<Button>(card).Where(b => !Inside<Calendar>(card).Any(month => b.IsDescendantOf(month))).ToList();
                if (name.EndsWith("enus")) Assert.Equal(tiles, tileButtons.Select(AutomationProperties.GetName));
                // The bar's own tiles are three over two, and every other card is one row.
                Assert.Equal(id == "BarMenu" ? 2 : 1, tileButtons.Select(tile => OnScreen(tile).Top).Distinct().Count());
                // Three tiles wide, not stretched past them.
                if (id == "BarMenu") Assert.True(card.ActualWidth < 420, $"{name}: the bar's card is {card.ActualWidth} wide.");
            }, RightClick);
        static void MenuKey(Button button) => button.RaiseEvent(
            new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(button), 0, Key.Apps) { RoutedEvent = Keyboard.KeyDownEvent });
        WithCard(bar, "BarNetwork", _ => { }, MenuKey);
        WithCard(bar, "BarMenu", card => Fits(card, "BarMenu key"), MenuKey);

        // Anywhere along the bar, the card starts where the pointer is, as far as there is room.
        bool upright = content.ActualHeight > content.ActualWidth, mirrored = content.FlowDirection == FlowDirection.RightToLeft;
        double length = upright ? content.ActualHeight : content.ActualWidth;
        WithCard(bar, "BarMenu", card => Fits(card, "far end"), _ => bar.OpenOptions(length));
        WithCard(bar, "BarMenu", card =>
        {
            Fits(card, "middle");
            var place = OnScreen(Root(card));
            double at = upright ? place.Top - barPlace.Top : mirrored ? barPlace.Right - place.Right : place.Left - barPlace.Left;
            Assert.True(Math.Abs(at / scale - length / 3) < 2, $"{name}: the bar's card starts {at / scale} along it, and the pointer is at {length / 3}.");
        }, _ => bar.OpenOptions(length / 3));
    }

    /// <summary>The bar's own card saves what is chosen, and the taskbar changes by itself when a setting does.</summary>
    private static void SavesWhatIsChosen(BarWindow bar)
    {
        string[] names = [BarShape.EachSetting, BarShape.HidesSetting, BarShape.EdgeSetting];
        var before = names.Select(App.GetSetting).ToArray();
        try
        {
            App.SetSetting(BarShape.EachSetting, "0");
            WithCard(bar, "BarMenu", card => Press(card, "Auto-hide"), RightClick);
            Assert.Equal("1", App.GetSetting(BarShape.HidesSetting));
            string? shown = App.GetSetting(BarShape.NamesSetting);
            WithCard(bar, "BarMenu", card => Press(card, "Show names"), RightClick);
            Assert.Equal("0", App.GetSetting(BarShape.NamesSetting));
            App.SetSetting(BarShape.NamesSetting, shown ?? "1");   // names on is the default
        }
        finally
        {
            for (int i = 0; i < names.Length; i++) App.SetSetting(names[i], before[i] ?? "");
        }

        static void Press(ContextMenu card, string name)
        {
            Inside<Button>(card).Single(tile => AutomationProperties.GetName(tile) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Pump(250);
        }
    }

    private static void RightClick(Button button)
        => button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = Mouse.MouseUpEvent });

    internal static void Open(DesktopNative.Screen screen, BarShape shape, TrayStatus status, Action<BarWindow> check)
    {
        var bar = new BarWindow(screen, shape, new WindowIcons(), status, new Launcher(new InstalledApps([]), _ => null, (_, _) => { }), (_, _, _) => { });
        bar.Show();
        try
        {
            bar.ShowTray(true);
            Pump(250);
            check(bar);
        }
        finally
        {
            bar.Leave();   // Close alone is refused, as Alt+F4 is
            Pump(100);
        }
    }

    internal static void WithCard(BarWindow bar, string id, Action<ContextMenu> check, Action<Button>? press = null)
    {
        if (press != null) press(Find(bar, id));
        else Find(bar, id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(350);   // it fades in
        var card = PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<DependencyObject>()
            .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);
        try { check(card); }
        finally
        {
            card.IsOpen = false;
            Pump(250);
        }
    }

    internal static FrameworkElement Root(ContextMenu card) => (FrameworkElement)card.Template.FindName("MenuRoot", card);

    internal static Button Find(BarWindow bar, string id) => Inside<Button>(bar).Single(button => AutomationProperties.GetAutomationId(button) == id);

    private static Rect OnScreen(FrameworkElement part) => new(part.PointToScreen(new Point()), part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight)));

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    internal static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    internal static void Save(FrameworkElement part, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var size = part.RenderSize;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            // The part alone, without the shadow around it. A right-to-left part draws itself mirrored, which the
            // window then turns back, so the picture turns it back too.
            if (part.FlowDirection == FlowDirection.RightToLeft) context.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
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
