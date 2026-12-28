using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Microsoft.Win32;
using Xunit;
using static KillerShell.Tests.Terminal.NewPcPagesScenario;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class WindowsPagesTests
{
    [Fact]
    public Task TheNewerPagesReachTheirStores() => RuntimeComponentProcess.Run(nameof(WindowsPagesScenario), 240000);

    [Fact]
    public Task WindowsAnswersWhatThePagesAsk() => RuntimeComponentProcess.Run(nameof(WindowsAnswersScenario), 300000);

    [ChangesWindowsFact]
    public Task WindowsTakesTheColorsAndNotificationsChosen() => RuntimeComponentProcess.Run(nameof(RealWindowsPagesScenario), 120000);
}

/// <summary>Colors, Notifications, Storage, About, Printers, Installed apps, Privacy and Windows Update, each over a stand-in
/// for Windows. With KILLERSHELL_UI_EVIDENCE set, each page is saved as a picture.</summary>
public static class WindowsPagesScenario
{
    public static void Run()
    {
        var windows = new StandIn();
        var modes = new ModesStandIn();
        var asked = new List<string>();
        var opened = new List<string>();
        bool agrees = false;
        ColorsPage.Modes = modes;
        ColorsPage.Accents = windows;
        NotificationsPage.Store = () => windows;
        StoragePage.Drives = () => [new("System (C:)", 120L << 30, 476L << 30), new("Archive (D:)", 40L << 30, 1863L << 30)];
        StoragePage.Bin = windows;
        StoragePage.Analyze = () => opened.Add("analyzer");
        StoragePage.CleanUp = () => opened.Add("cleanup");
        AboutPage.Source = () => windows.Pc;
        AboutPage.Rename = name => { windows.Pc = windows.Pc with { NextName = name }; return true; };
        AboutPage.Restart = () => windows.Changes.Add("restart");
        PrintersPage.Store = () => windows;
        InstalledAppsPage.Source = () => windows.Programs;
        InstalledAppsPage.Remove = program => { windows.Programs = [.. windows.Programs.Where(one => one != program)]; return true; };
        PrivacyPage.Store = windows;
        UpdatePage.Store = () => windows;
        UpdatePage.Restart = () => windows.Changes.Add("restart for updates");
        PcPage.OpenWindows = opened.Add;
        PcPage.Confirm = (_, question, _) => { asked.Add(Plain(question)); return agrees; };
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;

        // Colors: Windows' own mix is shown while it is in use. Light or dark sets apps and Windows together, and the mix goes away.
        window.OpenPcSettings("colors");
        var dialog = MainWindow.PcSettingsWindow!;
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<ComboBox>(page, "ColorMode")?.SelectedItem != null);
        Assert.Equal(["Light", "Dark", "Dark Windows, light apps"], Find<ComboBox>(page, "ColorMode")!.Items.Cast<ComboBoxItem>().Select(item => (string)item.Content));
        Assert.Equal("Dark Windows, light apps", PowerPageScenario.Chosen(Find<ComboBox>(page, "ColorMode")!));
        Assert.Empty(modes.Set);
        Find<ComboBox>(page, "ColorMode")!.SelectedIndex = 1;
        ShellWindowFixture.PumpUntil(() => Find<ComboBox>(page, "ColorMode")!.Items.Count == 2);
        Assert.Equal([new ColorModes(true, true)], modes.Set);
        Dot("Teal").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        ShellWindowFixture.PumpUntil(() => Dot("Teal").Tag as string == "on");
        Toggle(Find<CheckBox>(page, "AccentBars")!);
        ShellWindowFixture.PumpUntil(() => windows.Look.OnTitleBars);
        Toggle(Find<CheckBox>(page, "Transparency")!);
        ShellWindowFixture.PumpUntil(() => !windows.Look.Transparent);
        Assert.Equal(Color.FromRgb(0x03, 0x83, 0x87), windows.Look.Accent);

        // Notifications: with them off there is nothing else to choose.
        Open("notifications", () => Find<CheckBox>(page, "NotifyOn")?.IsChecked == true);
        Toggle(Find<CheckBox>(page, "NotifyOn")!);
        ShellWindowFixture.PumpUntil(() => !Find<CheckBox>(page, "NotifySound")!.IsEnabled);
        Toggle(Find<CheckBox>(page, "NotifyOn")!);
        ShellWindowFixture.PumpUntil(() => Find<CheckBox>(page, "NotifySound")!.IsEnabled);

        // Storage: emptying the bin asks first, and stays undone when the answer is no.
        Open("storage", () => Find<Button>(page, "EmptyBin")?.IsEnabled == true);
        Click(Find<Button>(page, "StorageAnalyzer")!);
        Click(Find<Button>(page, "StorageSense")!);
        Click(Find<Button>(page, "EmptyBin")!);
        Assert.Contains("2 item", asked.Single());
        Assert.Empty(windows.Changes);
        agrees = true;
        Click(Find<Button>(page, "EmptyBin")!);
        ShellWindowFixture.PumpUntil(() => !Find<Button>(page, "EmptyBin")!.IsEnabled);
        Assert.Equal(["empty"], windows.Changes);
        Assert.Equal(["analyzer", "storagepolicies"], opened);

        // About: only a name Windows takes can be given, and a new one waits for a restart.
        Open("about", () => Find<TextBox>(page, "PcName")?.Text == "OFFICE-PC");
        Assert.False(Find<Button>(page, "RenamePc")!.IsEnabled);
        Find<TextBox>(page, "PcName")!.Text = "no spaces";
        Assert.False(Find<Button>(page, "RenamePc")!.IsEnabled);
        Assert.Null(Find<Button>(page, "RestartPc"));
        Find<TextBox>(page, "PcName")!.Text = "STUDIO-PC";
        Click(Find<Button>(page, "RenamePc")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "RestartPc") != null);
        Assert.True(Says("STUDIO-PC."));
        Click(Find<Button>(page, "RestartPc")!);
        Assert.Equal(["empty", "restart"], windows.Changes);

        // Printers.
        Open("printers", () => Find<Button>(page, "DefaultPrinter:Laser") != null);
        Assert.Null(Find<Button>(page, "DefaultPrinter:Photo"));   // it is the default, and says so
        Click(Find<Button>(page, "DefaultPrinter:Laser")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "DefaultPrinter:Laser") == null && Find<Button>(page, "DefaultPrinter:Photo") != null);
        Assert.False(Find<CheckBox>(page, "ManagedPrinter")!.IsChecked);
        Click(Find<Button>(page, "RemovePrinter:Photo")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "RemovePrinter:Photo") == null);
        Assert.Equal("Remove Photo?", asked.Last());

        // Installed apps: typing narrows the list, and uninstalling asks first.
        Open("installed", () => MenuBarTabBlendScenario.Descendants<DataGrid>(page).Any() && Table().Items.Count == 4);
        Assert.False(Find<Button>(page, "UninstallProgram")!.IsEnabled);

        // A sorted list stays sorted, arrow included, and the next click on its header turns it around. The version has a header only in a wide window.
        double usual = dialog.Width;
        dialog.Width = 1100;
        Views.Pump(200);
        Sort(2);
        Find<TextBox>(page, "FindInstalled")!.Text = "northwind";
        Assert.Equal(("Northwind Player, Northwind Reader", System.ComponentModel.ListSortDirection.Ascending), (Names(), Table().Columns[2].SortDirection));
        Sort(2);
        Assert.Equal("Northwind Reader, Northwind Player", Names());
        dialog.Width = usual;
        Views.Pump(200);
        Assert.Equal("Northwind Reader, Northwind Player", Names());
        Sort(0);
        Assert.Equal("Northwind Player, Northwind Reader", Names());
        Table().SelectedIndex = 1;
        agrees = false;
        Click(Find<Button>(page, "UninstallProgram")!);
        Assert.Equal((4, "Uninstall Northwind Reader?"), (windows.Programs.Count, asked.Last()));
        agrees = true;
        Click(Find<Button>(page, "UninstallProgram")!);
        ShellWindowFixture.PumpUntil(() => Table().Items.Count == 1);
        Find<TextBox>(page, "FindInstalled")!.Text = "";
        Assert.Equal(3, Table().Items.Count);

        // Privacy: what is off for the whole PC is off for every app, and each part opens its own page of Windows Settings.
        Open("privacy", () => State("Camera").StartsWith("On"));
        Assert.Equal(["On On Off", "Off Off Off"], new[] { State("Microphone"), State("Location") });
        Assert.True(Says(MainWindow.LocStatic("Str_Pc_Policy")));
        Click(Find<Button>(page, "Change:Microphone")!);
        Assert.Equal("privacy-microphone", opened.Last());

        // Windows Update: the first visit asks only this PC, the button asks Windows Update, and a required one goes in without the optional one.
        Open("update", () => Find<TextBlock>(page, "UpdateStatus")?.Text == "No updates found.");
        Assert.Equal([false], windows.Looks);
        Click(Find<Button>(page, "CheckUpdates")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "InstallAll") != null);
        Assert.Equal([false, true], windows.Looks);
        Assert.NotNull(Find<Button>(page, "Install:driver"));
        Pictures();
        Click(Find<Button>(page, "InstallAll")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "RestartForUpdates") != null);
        Assert.Equal(["monthly"], windows.Installed);
        Assert.Null(Find<Button>(page, "InstallAll"));
        Click(Find<Button>(page, "RestartForUpdates")!);
        Assert.Equal("restart for updates", windows.Changes.Last());
        BarTrayScenario.Save((FrameworkElement)dialog.Content, "windows-update-restart");
        windows.Fails = true;
        Click(Find<Button>(page, "Install:driver")!);
        ShellWindowFixture.PumpUntil(() => Find<TextBlock>(page, "UpdateStatus")!.Text.StartsWith("Windows couldn't finish"));
        Assert.True(Find<Button>(page, "CheckUpdates")!.IsEnabled);

        // A look that ends is over, even when the rest of the page can't be read again.
        (windows.Fails, windows.Unreadable) = (false, true);
        Click(Find<Button>(page, "CheckUpdates")!);
        Assert.Equal("Checking for updates...", Find<TextBlock>(page, "UpdateStatus")!.Text);
        ShellWindowFixture.PumpUntil(() => Find<TextBlock>(page, "UpdateStatus")!.Text == "Ready to install: 1");
        windows.Unreadable = false;

        // An organization that runs the updates itself leaves them to be read.
        windows.Blocked = true;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => !Find<Button>(page, "CheckUpdates")!.IsEnabled);
        Assert.True(Says(MainWindow.LocStatic("Str_Pc_Policy")));

        void Open(string id, Func<bool> ready)
        {
            dialog.Settings.Open(id);
            page = dialog.Settings.Page;
            ShellWindowFixture.PumpUntil(ready);
        }
        // How the three lines under a part's name end: for this PC, for apps, for desktop apps.
        string State(string part) => Find<Button>(page, "Change:" + part) is not { } button ? "" : string.Join(" ", MenuBarTabBlendScenario.Descendants<PcRow>(page)
            .Single(row => MenuBarTabBlendScenario.Descendants<Button>(row).Contains(button)).Under.Split('\n').Select(line => line.Trim().Split(' ').Last()));
        DataGrid Table() =>MenuBarTabBlendScenario.Descendants<DataGrid>(page).Single();
        string Names() => string.Join(", ", Table().Items.Cast<InstalledAppsPage.Row>().Select(row => row.Name));
        void Sort(int column) => typeof(System.Windows.Controls.Primitives.ButtonBase).GetMethod("OnClick", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(MenuBarTabBlendScenario.Descendants<System.Windows.Controls.Primitives.DataGridColumnHeader>(page).Single(header => header.Column == Table().Columns[column]), null);
        MainWindow.AccentDot Dot(string name) => MenuBarTabBlendScenario.Descendants<MainWindow.AccentDot>(page).Single(dot => AutomationProperties.GetName(dot) == name);
        bool Says(string text) => MenuBarTabBlendScenario.Descendants<TextBlock>(page).Any(block => block.IsVisible && Plain(block.Text).Contains(text));

        void Pictures()
        {
            string[] pages = ["colors", "notifications", "storage", "about", "printers", "installed", "privacy", "update"];
            foreach (string id in pages) Picture(id, Locale.EnUS, Theme.Dark);
            foreach (string id in pages) Picture(id, Locale.De, Theme.Light);
            foreach (string id in new[] { "storage", "update", "installed" })
                foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka), (Locale.Ar, Theme.Dark), (Locale.RuRU, Theme.Black) }) Picture(id, locale, theme);
            double width = dialog.Width;
            dialog.Width = dialog.MinWidth;
            foreach (string id in pages) Picture(id, Locale.De, Theme.Dark, "-narrow");
            dialog.Width = width;
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Dark);
            window.RelocalizeDynamicUi();
            dialog.Settings.Open("update");
            ShellWindowFixture.PumpUntil(() => Find<Button>(page, "InstallAll")?.IsEnabled == true && Find<TextBlock>(page, "UpdateStatus")!.Text == "Ready to install: 1");

            void Picture(string id, Locale locale, Theme theme, string more = "")
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(theme);
                window.RelocalizeDynamicUi();
                dialog.Settings.Open(id);
                Views.Pump(400);
                Views.Save((FrameworkElement)dialog.Content, $"windows-{id}-{locale}-{theme}{more}".ToLowerInvariant());
            }
        }
    }

    // At once: an automation click waits its turn.
    private static void Click(Button button)
    {
        Assert.True(button.IsEnabled);
        button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    // Without the marks that keep a name in reading order.
    private static string Plain(string text) => new([.. text.Where(c => c < 0x2000 || c > 0x206F)]);

    private sealed class StandIn : IAccentStore, INotificationStore, IRecycleBin, IPrinterStore, IPrivacyStore, IUpdateStore
    {
        internal readonly List<string> Changes = [], Installed = [];
        internal readonly List<bool> Looks = [];
        internal volatile bool Fails, Blocked, Unreadable;

        internal AccentState Look = new(Color.FromRgb(0x00, 0x78, 0xD4), false, true);
        AccentState IAccentStore.Read() => Look;
        public bool SetAccent(Color color) { Look = Look with { Accent = color }; return true; }
        public bool SetOnTitleBars(bool on) { Look = Look with { OnTitleBars = on }; return true; }
        public bool SetTransparent(bool on) { Look = Look with { Transparent = on }; return true; }

        private NotificationState _notices = new(true, true, false);
        NotificationState INotificationStore.Read() => _notices;
        public bool SetOn(bool on) { _notices = _notices with { On = on }; return true; }
        public bool SetSound(bool on) { _notices = _notices with { Sound = on }; return true; }
        public bool SetLockScreen(bool on) { _notices = _notices with { LockScreen = on }; return true; }
        private IReadOnlyList<BinItem> _bin = [new("a", "old.zip", "C:\\Files", DateTime.UtcNow, 700L << 20, false), new("b", "notes.txt", "C:\\Files", DateTime.UtcNow, 4096, false)];
        public IReadOnlyList<BinItem> List() => _bin;
        public FileOpResult Restore(IReadOnlyList<BinItem> items) => throw new NotSupportedException();
        public FileOpResult Delete(IReadOnlyList<BinItem> items) => throw new NotSupportedException();
        public bool Empty() { _bin = []; Changes.Add("empty"); return true; }

        internal volatile PcInfo Pc = new("OFFICE-PC", "OFFICE-PC", "Windows 11 Pro 25H2 (26200.7000)", "Example Processor 8-Core @ 3.60 GHz", "32 GB DDR5", "Example Graphics 16 GB");

        private PrinterState _printers = new([new("Laser", false), new("Photo", true)], true);
        PrinterState IPrinterStore.Read() => _printers;
        public bool SetDefault(string name) { _printers = new([.. _printers.Printers.Select(one => one with { IsDefault = one.Name == name })], false); return true; }
        public bool SetManaged(bool on) { _printers = _printers with { Managed = on }; return true; }
        public bool Remove(string name) { _printers = _printers with { Printers = [.. _printers.Printers.Where(one => one.Name != name)] }; return true; }
        public void OpenQueue(string name) { }
        public void Add() { }

        internal volatile IReadOnlyList<InstalledProgram> Programs =
        [
            new("Example Editor", "Example Software", "4.2.1", 214L << 20, new DateTime(2026, 10, 3), "C:\\Program Files\\Editor\\uninstall.exe", "", ""),
            new("Northwind Player", "Northwind", "12.0", 96L << 20, new DateTime(2026, 8, 21), "msiexec.exe /X{0}", "", ""),
            new("Northwind Reader", "Northwind", "3.1.0.0", 0, new DateTime(2026, 11, 30), "", "Northwind.Reader_3.1.0.0_x64__abc", ""),
            new("Photo Tools", "Contoso", "2026.2", 1400L << 20, null, "C:\\Program Files\\Photo\\setup.exe /remove", "", ""),
        ];

        private readonly Dictionary<PrivatePart, PrivacyState> _private = new()
        {
            [PrivatePart.Camera] = new(true, true, true, false), [PrivatePart.Microphone] = new(true, true, false, false), [PrivatePart.Location] = new(false, true, true, true),
        };
        PrivacyState IPrivacyStore.Read(PrivatePart part) => _private[part];

        private IReadOnlyList<PcUpdate> _updates = [];
        private bool _restart;
        private static readonly PastUpdate[] Before =
        [
            new("2026-11 Cumulative Update for Windows 11, version 25H2 for x64-based Systems (KB5000002)", new DateTime(2026, 11, 11), true, ""),
            new("Example - Net - 2.1.0.4", new DateTime(2026, 10, 30), false, ""),
        ];
        WindowsUpdateState IUpdateStore.Read() => Unreadable ? throw new System.Runtime.InteropServices.COMException() : new(new DateTime(2026, 12, 18, 9, 30, 0), _restart, false, Blocked, Blocked, null, (8, 17), Before);
        public IReadOnlyList<PcUpdate>? Find(bool online)
        {
            Looks.Add(online);
            if (online) _updates = [new("monthly", "2026-12 Cumulative Update for Windows 11, version 25H2 for x64-based Systems (KB5000003)", false), new("driver", "Example - Display - 31.0.15", true)];
            return _updates;
        }
        public AdminAnswer Install(IReadOnlyList<string> ids, Action<UpdateStep> told)
        {
            if (Fails) return AdminAnswer.Failed;
            Installed.AddRange(ids);
            _updates = [.. _updates.Where(update => !ids.Contains(update.Id))];
            _restart = true;
            return AdminAnswer.Done;
        }
        public AdminAnswer SetOtherProducts(bool on) => AdminAnswer.Done;
        public void Dispose() { }
    }
}

/// <summary>The real places the pages read from, only read.</summary>
public static class WindowsAnswersScenario
{
    public static void Run()
    {
        var updates = new WindowsUpdates();
        var state = updates.Read();
        var found = updates.Find(online: false);
        Console.WriteLine($"updates: checked {state.Checked}, restart {state.Restart}, other {state.OtherProducts}, managed {state.Managed}, hours {state.ActiveHours}, {state.History.Count} past, {found?.Count} waiting");
        Assert.NotNull(found);

        var programs = InstalledPrograms.Read();
        Console.WriteLine($"programs: {programs.Count(one => one.Package.Length == 0)} desktop, {programs.Count(one => one.Package.Length > 0)} from the Store");
        Assert.NotEmpty(programs);
        Assert.All(programs, one => Assert.True(one.Name.Length > 0 && one.Command.Length + one.Package.Length > 0));
        Assert.Equal(programs.OrderBy(one => one.Name, StringComparer.CurrentCultureIgnoreCase).Select(one => one.Name), programs.Select(one => one.Name));

        var pc = PcInfo.Read();
        Console.WriteLine($"pc: {pc}");
        Assert.Equal(Environment.MachineName, pc.Name, ignoreCase: true);
        Assert.StartsWith("Windows", pc.Windows);
        Assert.NotEmpty(pc.Processor);
        Assert.Contains(" GB", pc.Memory);

        Console.WriteLine($"printers: {new WindowsPrinters().Read().Printers.Count}");
        Console.WriteLine($"notifications: {new WindowsNotifications().Read()}");
        foreach (PrivatePart part in Enum.GetValues(typeof(PrivatePart))) Console.WriteLine($"{part}: {new WindowsPrivacy().Read(part)}");
        Console.WriteLine($"accent: {new WindowsAccent().Read()}");
        Assert.NotEmpty(StoragePage.Drives());
    }
}

/// <summary>What the pages write is what Windows itself then says, through its own interfaces rather than the registry.</summary>
public static class RealWindowsPagesScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        const string accents = @"Software\Microsoft\Windows\CurrentVersion\Explorer\Accent", frames = @"Software\Microsoft\Windows\DWM",
            personalize = @"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize", push = @"Software\Microsoft\Windows\CurrentVersion\PushNotifications";
        var before = new[] { (accents, "AccentPalette"), (accents, "StartColorMenu"), (accents, "AccentColorMenu"), (frames, "AccentColor"), (frames, "ColorizationColor"),
                (frames, "ColorizationAfterglow"), (frames, "ColorPrevalence"), (@"Control Panel\Desktop", "AutoColorization"), (personalize, "EnableTransparency"), (push, "ToastEnabled") }
            .Select(place => (Path: place.Item1, Name: place.Item2, Value: Registry.GetValue(@"HKEY_CURRENT_USER\" + place.Item1, place.Item2, null))).ToList();
        try
        {
            var colors = new WindowsAccent();
            Assert.True(colors.SetAccent(Color.FromRgb(0xCA, 0x50, 0x10)));
            Until(() => Said(5) == Color.FromRgb(0xCA, 0x50, 0x10), "accent");   // UIColorType.Accent
            Assert.Equal(Color.FromRgb(0xCA, 0x50, 0x10), colors.Read().Accent);
            bool clear = colors.Read().Transparent;
            Assert.True(colors.SetTransparent(!clear));
            Until(() => (bool)WinRt.Get(Settings(), "AdvancedEffectsEnabled")! == !clear, "transparency");

            var notices = new WindowsNotifications();
            const string app = "Windows.SystemToast.AutoPlay";   // a part of Windows every PC has
            Assert.True(notices.SetOn(false));
            Until(() => Toasts(app) == 2, "notifications off");   // DisabledForUser
            Assert.True(notices.SetOn(true));
            Until(() => Toasts(app) == 0, "notifications on");
        }
        finally
        {
            foreach (var (path, name, value) in before)
                using (var key = Registry.CurrentUser.CreateSubKey(path)!)
                    if (value == null) key.DeleteValue(name, throwOnMissingValue: false);
                    else key.SetValue(name, value);
            WindowsColorMode.Announce();
        }

        static object Settings() => Activator.CreateInstance(WinRt.Class("Windows.UI.ViewManagement.UISettings"))!;
        static Color Said(int which)
        {
            object settings = Settings();
            object color = WinRt.Call(settings, "GetColorValue", WinRt.Enum(settings.GetType(), "GetColorValue", 0, which))!;
            byte Part(string name) => (byte)WinRt.Get(color, name)!;
            return Color.FromRgb(Part("R"), Part("G"), Part("B"));
        }
        static int Toasts(string app)
        {
            var manager = WinRt.Class("Windows.UI.Notifications.ToastNotificationManager");
            return Convert.ToInt32(WinRt.Get(WinRt.Static(manager, "CreateToastNotifier", app)!, "Setting"));
        }
        static void Until(Func<bool> true_, string what)
        {
            var end = DateTime.UtcNow.AddSeconds(15);
            while (!true_())
            {
                Assert.True(DateTime.UtcNow < end, "Windows never took: " + what);
                System.Threading.Thread.Sleep(200);
            }
        }
    }
}
