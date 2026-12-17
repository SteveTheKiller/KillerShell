using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TimePageTests
{
    [Fact]
    public Task TheTimePageShowsTheClockAndSetsTheZone() => RuntimeComponentProcess.Run(nameof(TimePageScenario), 120000);

    [Fact]
    public Task AZoneNameWiderThanThePageKeepsTheBoxOnThePage() => RuntimeComponentProcess.Run(nameof(TimePageLongZoneScenario), 60000);

    [ChangesWindowsFact]
    public Task AFormatChosenOnThePageReachesWindowsAndTheClocks() => RuntimeComponentProcess.Run(nameof(RealClockFormatScenario), 60000);

    [ChangesWindowsFact]
    public Task AZoneChosenOnThePageReachesWindowsAndTheClocks() => RuntimeComponentProcess.Run(nameof(RealTimeZoneScenario), 60000);
}

public static class TimePageScenario
{
    public static void Run()
    {
        var zones = new ZonesStandIn();
        TimePage.Zones = () => zones;
        var formats = new FormatsStandIn();
        TimePage.Formats = () => formats;
        var sync = new SyncStandIn();
        TimePage.Sync = () => sync;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("time");
        var dialog = MainWindow.PcSettingsWindow!;
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Box()?.SelectedItem != null);
        Views.Pump(200);
        dialog.UpdateLayout();
        double zoneWidth = Box()!.ActualWidth;
        Assert.Equal("Pacific Standard Time", Chosen());
        Assert.Empty(zones.Changes);
        // The name's first bracket jumped to its other end in a window that reads right to left.
        Assert.Equal(BidiText.Isolate("(UTC-10:00) Hawaii"), (string)Box()!.Items.Cast<ComboBoxItem>().First().Content);
        Assert.Equal("Time zone", UIElementAutomationPeer.CreatePeerForElement(Box()!).GetName());
        Assert.Contains(DateTime.Now.ToString("d", CultureInfo.CurrentCulture), Clock());

        // Typing a place finds it, though every name starts with its offset.
        Assert.Equal("Hawaii", TextSearch.GetText(Box()!.Items.Cast<ComboBoxItem>().First()));
        Choose("Hawaiian Standard Time");
        ShellWindowFixture.PumpUntil(() => zones.Changes.Count == 1 && Chosen() == "Hawaiian Standard Time");
        Assert.Equal(["Hawaiian Standard Time"], zones.Changes);
        // The box is as wide as its longest zone whichever is chosen, so choosing one moves nothing.
        dialog.UpdateLayout();
        Assert.Equal(zoneWidth, Box()!.ActualWidth);

        // One Windows refuses goes back to the zone in use, and the status line says so.
        zones.Refuses = true;
        Choose("Pacific Standard Time");
        ShellWindowFixture.PumpUntil(() => zones.Changes.Count == 2 && Chosen() == "Hawaiian Standard Time");
        zones.Refuses = false;

        // The formats are shown as a date and a time written in them, with the ones in use chosen.
        Assert.Equal(("Date format", "Time format"), (Name("DateFormat"), Name("TimeFormat")));
        Assert.Equal(("M/d/yyyy", "h:mm tt"), (Format("DateFormat"), Format("TimeFormat")));
        Assert.Contains(BidiText.Date(DateTime.Today.Year + "-12-31"), PowerPageScenario.Box(page, "DateFormat")!.Items.Cast<ComboBoxItem>().Select(item => item.Content));
        Assert.Empty(formats.Changes);
        Pick("DateFormat", "yyyy-MM-dd");
        ShellWindowFixture.PumpUntil(() => formats.Changes.Count == 1);
        Pick("TimeFormat", "HH:mm");
        ShellWindowFixture.PumpUntil(() => formats.Changes.Count == 2);
        Views.Pump(200);
        Assert.Equal(["yyyy-MM-dd", "HH:mm"], formats.Changes);
        Assert.Equal(("yyyy-MM-dd", "HH:mm"), (Format("DateFormat"), Format("TimeFormat")));
        formats.Refuses = true;
        Pick("DateFormat", "dd/MM/yyyy");
        ShellWindowFixture.PumpUntil(() => formats.Changes.Count == 3 && Format("DateFormat") == "yyyy-MM-dd");
        formats.Refuses = false;

        // Windows keeps the time, or it is typed in as the PC writes it.
        var automatic = MenuBarTabBlendScenario.Descendants<CheckBox>(page).Single();
        Assert.Equal((true, true, false), (automatic.IsChecked, Button("TimeSyncNow").IsVisible, Button("ClockSet").IsVisible));
        Views.Click(Button("TimeSyncNow"));
        ShellWindowFixture.PumpUntil(() => sync.Changes.Count == 1);
        ((System.Windows.Automation.Provider.IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(automatic).GetPattern(PatternInterface.Toggle)).Toggle();
        ShellWindowFixture.PumpUntil(() => Button("ClockSet").IsVisible);
        Assert.Equal(DateTime.Now.ToString("yyyy-MM-dd"), Typed("ClockDate").Text);
        Views.Save((FrameworkElement)dialog.Content, "time-manual");
        Typed("ClockDate").Focus();
        Typed("ClockDate").Text = "2026-13-40";
        Assert.False(Button("ClockSet").IsEnabled);
        Typed("ClockDate").Text = "2027-02-03";
        Typed("ClockTime").Text = "16:05";
        Views.Pump(1500);   // the clock goes on without taking over the boxes
        Views.Click(Button("ClockSet"));
        ShellWindowFixture.PumpUntil(() => sync.Changes.Count == 3);
        Assert.Equal(["now", "False", "2027-02-03 16:05"], sync.Changes);

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Views.Save((FrameworkElement)dialog.Content, $"time-{locale}-{theme}".ToLowerInvariant());
        }
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        window.RelocalizeDynamicUi();
        Views.Pump(400);
        // A theme with a bigger drop button, chosen while the window is open, gets the boxes fitted to it.
        ThemeManager.Apply(Theme.SE98);
        Views.Pump(400);
        dialog.Width = dialog.MinWidth;
        Views.Pump(400);
        Views.Save((FrameworkElement)dialog.Content, "time-narrow");

        // Every choice shows whole when it is chosen, even in the narrowest window, and choosing one moves nothing.
        foreach (string id in new[] { "TimeZone", "DateFormat", "TimeFormat" })
        {
            var box = PowerPageScenario.Box(page, id)!;
            dialog.UpdateLayout();
            double width = box.ActualWidth;
            foreach (object tag in box.Items.Cast<ComboBoxItem>().Select(item => item.Tag).ToArray())
            {
                box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => tag.Equals(item.Tag));
                ShellWindowFixture.PumpUntil(() => tag.Equals((box.SelectedItem as ComboBoxItem)?.Tag));
                Views.Pump(200);
                dialog.UpdateLayout();
                string text = (string)((ComboBoxItem)box.SelectedItem).Content;
                var shown = MenuBarTabBlendScenario.Descendants<TextBlock>(box).Single(block => block.Text == text);
                double room = shown.ActualWidth;
                shown.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                Assert.True(shown.DesiredSize.Width <= room + 0.5, $"{id}: \"{text}\" is cut to {room:0} of {shown.DesiredSize.Width:0}.");
                Assert.Equal((id, text, width), (id, text, box.ActualWidth));
            }
        }

        Button Button(string id) => MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => System.Windows.Automation.AutomationProperties.GetAutomationId(button) == id);
        TextBox Typed(string id) => MenuBarTabBlendScenario.Descendants<TextBox>(page).Single(box => System.Windows.Automation.AutomationProperties.GetAutomationId(box) == id);
        string Name(string id) => UIElementAutomationPeer.CreatePeerForElement(PowerPageScenario.Box(page, id)!).GetName();
        string? Format(string id) => (PowerPageScenario.Box(page, id)?.SelectedItem as ComboBoxItem)?.Tag as string;
        void Pick(string id, string pattern)
        {
            var box = PowerPageScenario.Box(page, id)!;
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => pattern.Equals(item.Tag));
        }
        ComboBox? Box() => PowerPageScenario.Box(page, "TimeZone");
        string? Chosen() => (Box()?.SelectedItem as ComboBoxItem)?.Tag as string;
        void Choose(string id) => Box()!.SelectedItem = Box()!.Items.Cast<ComboBoxItem>().Single(item => id.Equals(item.Tag));
        string Clock() => string.Join("|", MenuBarTabBlendScenario.Descendants<TextBlock>(page).Where(text => text.IsVisible).Select(text => text.Text));
    }

    private sealed class SyncStandIn : ITimeSync
    {
        internal readonly List<string> Changes = [];
        private TimeSyncState _state = TimeSyncState.On;

        public TimeSyncState Read() => _state;
        public bool SyncNow() => Say("now");
        public bool SetClock(DateTime time) => Say(time.ToString("yyyy-MM-dd HH:mm"));

        public bool SetAutomatic(bool on)
        {
            _state = on ? TimeSyncState.On : TimeSyncState.Off;
            return Say(on.ToString());
        }

        private bool Say(string change)
        {
            Changes.Add(change);
            return true;
        }
    }

    private sealed class FormatsStandIn : IClockFormats
    {
        private string _date = "M/d/yyyy", _time = "h:mm tt";
        internal readonly List<string> Changes = [];
        internal bool Refuses;

        public string Date() => _date;
        public string Time() => _time;
        public bool SetDate(string pattern) => Set(ref _date, pattern);
        public bool SetTime(string pattern) => Set(ref _time, pattern);

        private bool Set(ref string kept, string pattern)
        {
            Changes.Add(pattern);
            if (!Refuses) kept = pattern;
            return !Refuses;
        }
    }

    private sealed class ZonesStandIn : ITimeZones
    {
        private string _current = "Pacific Standard Time";
        internal readonly List<string> Changes = [];
        internal bool Refuses;

        public IReadOnlyList<TimeZoneChoice> All() => [new("Hawaiian Standard Time", "(UTC-10:00) Hawaii"),
            new("Pacific Standard Time", "(UTC-08:00) Pacific Time (US & Canada)"),
            new("Central Europe Standard Time", "(UTC+01:00) Belgrade, Bratislava, Budapest, Ljubljana, Prague")];
        public string Current() => _current;

        public bool Set(string id)
        {
            Changes.Add(id);
            if (!Refuses) _current = id;
            return !Refuses;
        }
    }
}

/// <summary>A time zone whose name is wider than the page in the narrowest window: the box grows to the page's
/// edge and no further, rather than running off it.</summary>
public static class TimePageLongZoneScenario
{
    public static void Run()
    {
        TimePage.Zones = () => new LongZones();
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        fixture.Window.OpenPcSettings("time");
        var dialog = MainWindow.PcSettingsWindow!;
        dialog.Width = dialog.MinWidth;
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "TimeZone")?.SelectedItem != null);
        Views.Pump(400);
        dialog.UpdateLayout();
        var box = PowerPageScenario.Box(page, "TimeZone")!;
        var row = (FrameworkElement)box.Parent;
        double right = box.TranslatePoint(new Point(box.ActualWidth, 0), row).X;
        Assert.True(box.ActualWidth > 0 && right <= row.ActualWidth + 0.5, $"The box ends at {right:0} on a row {row.ActualWidth:0} wide.");
    }

    private sealed class LongZones : ITimeZones
    {
        public IReadOnlyList<TimeZoneChoice> All() => [new("Long", "(UTC+08:00) " + string.Join(", ", Enumerable.Repeat("Beijing, Chongqing, Hong Kong, Urumqi", 4)))];
        public string Current() => "Long";
        public bool Set(string id) => true;
    }
}

/// <summary>Changes the date and time formats for real, on a test VM, and puts them back.</summary>
public static class RealClockFormatScenario
{
    private const string AnotherProgram =
        "$w = Add-Type -PassThru -Namespace K -Name W -MemberDefinition '[DllImport(\"kernel32.dll\", CharSet = CharSet.Unicode)] public static extern bool SetLocaleInfoW(int l, int t, string s);"
        + "[DllImport(\"user32.dll\", CharSet = CharSet.Unicode)] public static extern IntPtr SendMessageTimeoutW(IntPtr h, int m, IntPtr w, string l, int f, int t, out IntPtr r);';"
        + "[void]$w::SetLocaleInfoW(0x400, 0x1F, 'yyyy/MM/dd'); $r = [IntPtr]::Zero; [void]$w::SendMessageTimeoutW([IntPtr]0xFFFF, 0x1A, [IntPtr]::Zero, 'intl', 2, 2000, [ref]$r)";

    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsClockFormats();
        string date = windows.Date(), time = windows.Time();
        Assert.True(date.Length > 0 && time.Length > 0);
        try
        {
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("time");
            var page = MainWindow.PcSettingsWindow!.Settings.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "DateFormat")?.SelectedItem != null);
            var clock = new BarClock { Shape = new BarShape(BarEdge.Bottom, 48) };
            ((Panel)page).Children.Add(clock);   // the taskbar's clock, which turns once a minute

            foreach (var (newDate, newTime) in new[] { ("yyyy-MM-dd", "HH:mm"), ("dd.MM.yyyy", "h:mm tt") })
            {
                Pick("DateFormat", newDate);
                ShellWindowFixture.PumpUntil(() => windows.Date() == newDate);
                Pick("TimeFormat", newTime);
                ShellWindowFixture.PumpUntil(() => windows.Time() == newTime);
                Follows(newDate + " " + newTime);
            }

            // Another program changes it, and neither the clock nor the page was told by this one.
            string script = Convert.ToBase64String(System.Text.Encoding.Unicode.GetBytes(AnotherProgram));
            using (var other = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -EncodedCommand " + script) { UseShellExecute = false, CreateNoWindow = true })!)
                ShellWindowFixture.PumpUntil(() => other.HasExited);
            Assert.Equal("yyyy/MM/dd", windows.Date());
            Follows("yyyy'/'MM'/'dd h:mm tt");
            ShellWindowFixture.PumpUntil(() => "yyyy/MM/dd".Equals((PowerPageScenario.Box(page, "DateFormat")!.SelectedItem as ComboBoxItem)?.Tag));

            void Pick(string id, string pattern)
            {
                var box = PowerPageScenario.Box(page, id)!;
                box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => pattern.Equals(item.Tag));
            }
            void Follows(string pattern)
            {
                string Now() => BidiText.Date(DateTime.Now.ToString(pattern, CultureInfo.GetCultureInfo("en-US")))!;
                ShellWindowFixture.PumpUntil(() => clock.Text == Now(), diagnostic: () => $"{clock.Text} and not {Now()}");
            }
        }
        finally
        {
            Assert.True(windows.SetDate(date) & windows.SetTime(time));
        }
        Assert.Equal((date, time), (windows.Date(), windows.Time()));
    }
}

/// <summary>Changes the time zone for real, on a test VM, and puts it back.</summary>
public static class RealTimeZoneScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsTimeZones();
        string before = windows.Current();
        string other = before == "Hawaiian Standard Time" ? "Tokyo Standard Time" : "Hawaiian Standard Time";
        Assert.NotEqual("", before);
        try
        {
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("time");
            var page = MainWindow.PcSettingsWindow!.Settings.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "TimeZone")?.SelectedItem != null);
            var clock = new BarClock { Shape = new BarShape(BarEdge.Bottom, 48) };
            ((Panel)page).Children.Add(clock);   // the taskbar's clock, which turns once a minute

            var box = PowerPageScenario.Box(page, "TimeZone")!;
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => other.Equals(item.Tag));
            ShellWindowFixture.PumpUntil(() => windows.Current() == other);
            ShellWindowFixture.PumpUntil(() => Hour() == In(other), diagnostic: () => $"{clock.Text} and not {In(other)}");

            // Another program puts it back, and neither the clock nor the page was told by this one.
            using (var tool = Process.Start(new ProcessStartInfo("tzutil.exe", $"/s \"{before}\"") { UseShellExecute = false, CreateNoWindow = true })!) tool.WaitForExit();
            Assert.Equal(before, windows.Current());
            ShellWindowFixture.PumpUntil(() => Hour() == In(before), diagnostic: () => $"{clock.Text} and not {In(before)}");
            ShellWindowFixture.PumpUntil(() => before.Equals((box.SelectedItem as ComboBoxItem)?.Tag));

            string Hour() => clock.Text;
            static string In(string zone) => BidiText.Date(ClockFormats.Minutes(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone))))!;
        }
        finally
        {
            if (windows.Current() != before) Assert.True(windows.Set(before));
        }
        Assert.Equal(before, windows.Current());
    }
}
