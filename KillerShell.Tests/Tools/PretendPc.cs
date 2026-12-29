using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;

namespace KillerShell.Tests.Terminal;

/// <summary>A made-up PC behind every page of Settings, so a page can be looked at and pressed without reading or changing this one.</summary>
internal sealed class PretendPc : IDisplayStore, IPowerStore, IPrinterStore, IInputStore, INotificationStore, IAccessStore, IWallpaperStore, IColorModeStore, IAccentStore, IRecycleBin,
    IWifiStore, IPrivacyStore, ITimeZones, IClockFormats, ITimeSync, IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KsPretendPc-" + Guid.NewGuid().ToString("N"));
    private readonly string _picture;

    /// <summary>What a page asked this PC to change, in order.</summary>
    internal readonly List<string> Changes = [];
    internal TimeSyncState Clock = TimeSyncState.On;
    internal PowerTime? Locked;
    internal string NextName = "OFFICE-PC";

    internal PretendPc()
    {
        Directory.CreateDirectory(_folder);
        _picture = BackgroundPageScenario.Picture(_folder, "Mountains.png", 640, 360, Colors.SteelBlue);
        DisplayPage.Store = () => this;
        PowerPage.Store = () => this;
        PrintersPage.Store = () => this;
        InputPage.Store = () => this;
        NotificationsPage.Store = () => this;
        ClipboardPage.Store = () => new ClipboardStandIn();
        AccessPage.Store = () => this;
        BackgroundPage.Store = this;
        ColorsPage.Modes = this;
        ColorsPage.Accents = this;
        StoragePage.Bin = this;
        StoragePage.Drives = () => [new("Windows (C:)", 212L << 30, 931L << 30), new("Data (D:)", 1340L << 30, 1863L << 30)];
        StoragePage.Analyze = () => Changes.Add("analyze");
        StoragePage.CleanUp = () => Changes.Add("clean up");
        WifiPage.Store = () => this;
        PrivacyPage.Store = this;
        TimePage.Zones = () => this;
        TimePage.Formats = () => this;
        TimePage.Sync = () => this;
        SoundPage.Source = changed => new PretendSound(changed);
        BluetoothPage.Store = () => new BluetoothDevicesStandIn();
        UpdatePage.Store = () => new UpdatesStandIn { Updates = UpdatesStandIn.Waiting, Restarts = true };
        NetworkPage.Source = () => [SettingsLook.Cable[0], SettingsLook.Cable[1] with { Setup = new(7, false, "192.0.2.20", "255.255.255.0", "192.0.2.1", false, "192.0.2.1", "") }];
        NetworkPage.Save = (_, _) => true;
        AboutPage.Source = () => new("OFFICE-PC", NextName, "Windows 11 Pro 25H2 (26200.7000)", "Example Processor 8-Core @ 3.60 GHz", "32 GB DDR5", "Example Graphics 16 GB");
        AboutPage.Rename = name => { NextName = name; return true; };
        AboutPage.Restart = () => Changes.Add("restart");
        NightPage.Saved = name => _saved.TryGetValue(name, out string value) ? value : null;
        NightPage.Save = (name, value) => _saved[name] = value;
        NightPage.Apply = () => { };
        DefaultAppsPage.OpenPage = page => Changes.Add("open " + page);
        DefaultAppsPage.Source = () => [new("http", "Example Browser"), new("mailto", "Example Mail"), new(".htm", "Example Browser"), new(".pdf", "KillerPDF", "", [new("Other reader", "Other.pdf", "other")]),
            new(".jpg", "Photo Tools"), new(".mp3", "Northwind Player"), new(".mp4", "Northwind Player"), new(".txt", "KillerShell"), new(".zip", "")];
        InstalledAppsPage.Remove = program => { Changes.Add("uninstall " + program.Name); return true; };
        InstalledAppsPage.Source = () =>
        [
            new("Example Editor", "Example Software", "4.2.1", 214L << 20, new DateTime(2026, 10, 3), "uninstall.exe", "", ""),
            new("Northwind Player", "Northwind", "12.0", 96L << 20, new DateTime(2026, 8, 21), "uninstall.exe", "", ""),
            new("Photo Tools", "Contoso", "2026.2", 1400L << 20, null, "uninstall.exe", "", ""),
        ];
        StartupPage.Switch = (app, on) => { Changes.Add($"start {app.Name} {on}"); return true; };
        StartupPage.Source = () =>
        [
            new("Chat", "chat.exe --background", StartupPlace.UserRun, "Chat", true, "C:\\Users\\me\\AppData\\Local\\Chat\\chat.exe"),
            new("Northwind Player", "player.exe", StartupPlace.MachineRun, "Player", false, "C:\\Program Files\\Northwind\\player.exe"),
        ];
        PcPage.OpenWindows = page => Changes.Add("windows " + page);
        PcPage.Confirm = (_, _, _) => true;
    }

    private readonly Dictionary<string, string> _saved = new() { [NightLightPlan.OnSetting] = "1" };

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private bool Did(string change) { Changes.Add(change); return true; }

    // Screens
    private const string One = "\\\\.\\DISPLAY1", Two = "\\\\.\\DISPLAY2";
    private readonly Dictionary<string, DisplayMode> _modes = new() { [One] = new(2560, 1440, 120, 0), [Two] = new(1920, 1080, 60, 0) };
    IReadOnlyList<DisplayScreen> IDisplayStore.Screens() => [new(One, 0, 0, _modes[One]), new(Two, 2560, 0, _modes[Two])];
    public IReadOnlyList<DisplayMode> Modes(string screen)
        => [.. from size in new[] { (2560, 1440), (1920, 1080), (1280, 720) } from hertz in new[] { 60, 120 } select new DisplayMode(size.Item1, size.Item2, hertz, _modes[screen].Turn)];
    public bool Show(string screen, DisplayMode mode) { _modes[screen] = mode; return true; }
    public bool Save(string screen, DisplayMode mode) => Did("save " + screen);
    public bool Arrange(IReadOnlyList<(string Screen, int X, int Y)> places) => Did("arrange");
    public DisplayLayout? Layout() => DisplayLayout.Extend;
    public bool SetLayout(DisplayLayout layout) => Did("layout " + layout);

    // Power
    private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
    internal bool HasBattery = true;
    bool IPowerStore.HasBattery => HasBattery;
    public bool CanSleep => true;
    public bool CanHibernate => true;
    public bool Has(PowerTime button) => button != PowerTime.Lid || HasBattery;
    public bool Allowed(PowerTime time, bool onBattery) => Locked != time;
    public IReadOnlyList<PowerPlan> Plans() => [new(Balanced, "Balanced"), new(new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"), "Power saver")];
    public Guid? Active() => Balanced;
    public bool Activate(Guid plan) => Did("plan");
    public uint? Read(Guid plan, PowerTime time, bool onBattery) => PowerSettings.IsButton(time) ? 1u : onBattery ? 300u : 600u;
    public bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds) => Did($"{time} {onBattery} {seconds}");

    // Printers
    internal PrinterState Printers = new([new("Example Laser", false), new("Example Photo", true), new("Microsoft Print to PDF", false)], true);
    PrinterState IPrinterStore.Read() => Printers;
    public bool SetDefault(string name) => Did("default " + name);
    public bool SetManaged(bool on) => Did("managed " + on);
    public bool Remove(string name) => Did("remove " + name);
    public void OpenQueue(string name) => Did("queue " + name);
    public void Add() => Did("add printer");

    // Mouse, touchpad and keyboard
    InputState IInputStore.Read() => new(12, false, 3, 1, 25, new(10, true, true, true, false), [new("00000409", "English (United States)"), new("00000407", "Deutsch (Deutschland)")], "00000409");
    public bool SetPointerSpeed(int speed) => Did("speed");
    public bool SetSwapped(bool swapped) => Did("swapped " + swapped);
    public bool SetScrollLines(int lines) => Did("lines");
    public bool SetRepeatDelay(int delay) => Did("delay");
    public bool SetRepeatRate(int rate) => Did("rate");
    public bool SetTouchpad(TouchpadState touchpad) => Did("touchpad");
    public bool SetDefaultLayout(string id) => Did("layout " + id);

    // Notifications and accessibility
    NotificationState INotificationStore.Read() => new(true, true, false);
    bool INotificationStore.SetOn(bool on) => Did("notifications " + on);
    public bool SetSound(bool on) => Did("notification sound " + on);
    public bool SetLockScreen(bool on) => Did("lock screen " + on);
    AccessState IAccessStore.Read() => new(false, false, false, true, true);
    public bool Set(AccessSwitch which, bool on) => Did($"{which} {on}");

    // Background and colors
    IReadOnlyList<DesktopNative.Screen> IWallpaperStore.Screens() =>
    [
        new(IntPtr.Zero, One, "one", Box(0, 0, 2560, 1440), Box(0, 0, 2560, 1440), true),
        new(IntPtr.Zero, Two, "two", Box(2560, 0, 1920, 1080), Box(2560, 0, 1920, 1080), false),
    ];
    private static DesktopNative.Rect Box(int left, int top, int width, int height) => new() { Left = left, Top = top, Right = left + width, Bottom = top + height };
    public Wallpaper Of(string? screen) => new(_picture, WallpaperFit.Fill, Color.FromRgb(0x00, 0x4E, 0x8C));
    public bool SetPicture(string? screen, string picture) => Did("picture");
    public bool ClearPicture() => Did("no picture");
    public bool SetFit(WallpaperFit fit) => Did("fit " + fit);
    public bool SetBackground(Color color) => Did("background " + color);
    public Slideshow? Slides() => new("C:\\Pictures\\Mountains", 30, true);
    public bool SetSlides(Slideshow slides) => Did("slides");
    ColorModes IColorModeStore.Read() => new(true, true);
    public bool Set(ColorModes modes) => Did("mode");
    AccentState IAccentStore.Read() => new(Color.FromRgb(0x00, 0x78, 0xD4), false, true);
    public bool SetAccent(Color color) => Did("accent " + color);
    public bool SetOnTitleBars(bool on) => Did("title bars " + on);
    public bool SetTransparent(bool on) => Did("transparent " + on);

    // The bin
    public IReadOnlyList<BinItem> List() => [new("a", "old.zip", "C:\\Files", DateTime.UtcNow, 700L << 20, false)];
    public FileOpResult Restore(IReadOnlyList<BinItem> items) => throw new NotSupportedException();
    public FileOpResult Delete(IReadOnlyList<BinItem> items) => throw new NotSupportedException();
    public bool Empty() => Did("empty bin");

    // Wi-Fi
    internal bool? Wifi = true;
    WifiState IWifiStore.Read() => new(Wifi, Wifi != true ? [] : [Net("Example Home", 90, WifiSecurity.Wpa2, connected: true, known: true), Net("Example Cafe", 60, WifiSecurity.Wpa2), Net("Example Library", 40, WifiSecurity.Open), Net("Example Office", 20, WifiSecurity.Other)]);
    private static WifiNetwork Net(string name, int signal, WifiSecurity security, bool connected = false, bool known = false)
        => new(name, System.Text.Encoding.UTF8.GetBytes(name), signal, security != WifiSecurity.Open, connected, known, security != WifiSecurity.Other, known ? name : "", security);
    bool IWifiStore.SetOn(bool on) => Did("wifi " + on);
    public bool Join(WifiNetwork network, string? password) => Did("join " + network.Name);
    public bool Leave() => Did("leave");
    public bool Forget(WifiNetwork network) => Did("forget " + network.Name);

    // Privacy
    PrivacyState IPrivacyStore.Read(PrivatePart part) => new(part != PrivatePart.Location, true, part != PrivatePart.Microphone, part == PrivatePart.Location);

    // The clock
    IReadOnlyList<TimeZoneChoice> ITimeZones.All() => [new("p", "(UTC-08:00) Pacific Time (US & Canada)"), new("c", "(UTC+01:00) Amsterdam, Berlin, Bern, Rome, Stockholm, Vienna")];
    string ITimeZones.Current() => "p";
    bool ITimeZones.Set(string id) => Did("zone " + id);
    string IClockFormats.Date() => "M/d/yyyy";
    string IClockFormats.Time() => "h:mm tt";
    public bool SetDate(string pattern) => Did("date format");
    public bool SetTime(string pattern) => Did("time format");
    TimeSyncState ITimeSync.Read() => Clock;
    public bool SetAutomatic(bool on) => Did("automatic " + on);
    public bool SyncNow() => Did("sync");
    public bool SetClock(DateTime time) => Did("clock");

    /// <summary>Puts made-up choices in KillerShell's own parts of Settings, which the main window fills in the program.</summary>
    internal static void FillOwn(AppSettingsDialog dialog)
    {
        foreach (var (box, choice) in new[]
        {
            (dialog.TaskbarMenuPlace, "Str_Taskbar_MenuAtBar"), (dialog.TaskbarAltTab, "Str_Switch_Windows"), (dialog.TaskbarWinTab, "Str_Switch_Flow"), (dialog.TaskbarTheme, "Str_Taskbar_SameAsWindows"),
            (dialog.TaskbarEdge, "Str_Taskbar_Bottom"), (dialog.TaskbarDock, "Str_Taskbar_FullWidth"), (dialog.TaskbarDate, "Str_Taskbar_WindowsFormat"), (dialog.TaskbarTime, "Str_Taskbar_WindowsFormat"),
            (dialog.TaskbarClockStyle, "Str_Taskbar_ClockFlip"), (dialog.TaskbarClockSize, "Str_Taskbar_ClockLarge"), (dialog.TaskbarClockFont, "Str_Taskbar_ClockTheme"),
            (dialog.TaskbarPreviews, "Str_Taskbar_ClockMedium"), (dialog.TaskbarClockColor, "Str_Taskbar_ClockTheme"),(dialog.MotionLevel, "Str_Motion_Full"),
        })
        {
            box.Items.Clear();
            box.Items.Add(new ComboBoxItem { Content = MainWindow.LocStatic(choice) });
            box.SelectedIndex = 0;
        }
        dialog.TaskbarNote.Text = MainWindow.LocStatic("Str_Taskbar_Keyboard");
        dialog.TaskbarHideNote.Visibility = Visibility.Collapsed;
        (dialog.TaskbarSize.Minimum, dialog.TaskbarSize.Maximum, dialog.TaskbarSize.Value) = (BarShape.Smallest, BarShape.Largest, 48);
        dialog.TaskbarSizeValue.Text = MainWindow.PixelText(48);
        bool mirrored = LayoutDirection.Current == FlowDirection.RightToLeft;
        (dialog.TaskbarPartBack.Content, dialog.TaskbarPartOn.Content) = mirrored ? ("\uE76C", "\uE76B") : ("\uE76B", "\uE76C");
        (dialog.MotionSpeed.Minimum, dialog.MotionSpeed.Maximum, dialog.MotionSpeed.Value) = (Motion.SlowestSpeed, Motion.FastestSpeed, 1);
        dialog.MotionSpeedValue.Text = MainWindow.SpeedText(1);
        dialog.TaskbarSameAccent.IsChecked = dialog.TaskbarSameEverywhere.IsChecked = dialog.TaskbarTray.IsChecked = dialog.TaskbarBox.IsChecked = true;
        dialog.TaskbarWhich.Visibility = Visibility.Collapsed;
        dialog.TaskbarParts.Fill(part => part switch
        {
            BarPart.Start => ("\uE71D", MainWindow.LocStatic("Str_Taskbar_PartStart")),
            BarPart.Apps => ("\uE8FD", MainWindow.LocStatic("Str_Taskbar_PartApps")),
            BarPart.Tray => ("\uE70E", MainWindow.LocStatic("Str_Taskbar_PartTray")),
            _ => ("\uE823", MainWindow.LocStatic("Str_Taskbar_PartClock")),
        });
        dialog.TaskbarParts.Order = BarShape.Read(_ => null).Order;
        MainWindow.ShowClockPreview(dialog, BarShape.Read(name => name == BarShape.ClockStyleSetting ? ClockFace.Flip : name == BarShape.ClockSizeSetting ? "Large" : null), new DateTime(2026, 12, 23, 12, 38, 0));
        dialog.KillerIconsBox.IsChecked = true;
        dialog.FolderColorDots.Children.Clear();
        foreach (var (name, top, _) in FolderColors.All)
            dialog.FolderColorDots.Children.Add(new MainWindow.AccentDot
            {
                Style = (Style)dialog.FindResource("CardSwatch"), Background = new SolidColorBrush((Color)ColorConverter.ConvertFromString(top)), Tag = name == FolderColors.All.First().Name ? "on" : null,
            });
        dialog.AssocExtList.Children.Clear();
        foreach (string ext in App.TextExtensions)
        {
            var item = new TextBlock { Text = BidiText.Isolate(ext), FontSize = 11, Margin = new Thickness(0, 0, 8, 0) };
            item.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            dialog.AssocExtList.Children.Add(item);
        }
        dialog.AssocStatus.Text = MainWindow.LocStatic("Str_Assoc_StateNone");
        MainWindow.MarkAssoc(dialog, "\uE946", "MutedTextBrush");
    }

    private sealed class PretendSound(Action<SoundState> changed) : ISound
    {
        public void Check() => changed(new("Example Speakers", 40, false));
        public void Look(Action<IReadOnlyList<ProgramSound>> found) => found([new("system", "", 100, false), new("browser", "Example Browser", 80, false), new("player", "Northwind Player", 25, true)]);
        public void LookAtDevices(Action<SoundDevices> found) => found(new([new("speakers", "Example Speakers"), new("headset", "Example Headset")], "speakers", [new("mic", "Example Microphone")], "mic", 90, false));
        public void Use(string device, Action<bool> done) => done(true);
        public void Set(int percent) { }
        public void Mute(bool muted) { }
        public void Set(string program, int percent) { }
        public void Mute(string program, bool muted) { }
        public void SetInput(int percent) { }
        public void MuteInput(bool muted) { }
        public void Stop() { }
    }
}
