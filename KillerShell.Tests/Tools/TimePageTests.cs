using System;
using System.Collections.Generic;
using System.Diagnostics;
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

    [ChangesWindowsFact]
    public Task AZoneChosenOnThePageReachesWindowsAndTheClocks() => RuntimeComponentProcess.Run(nameof(RealTimeZoneScenario), 60000);
}

public static class TimePageScenario
{
    public static void Run()
    {
        var zones = new ZonesStandIn();
        TimePage.Zones = () => zones;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("time");
        var tab = window.Pane.Active!;
        var page = tab.PcSettings!.Page;
        ShellWindowFixture.PumpUntil(() => Box()?.SelectedItem != null);
        Assert.Equal("Pacific Standard Time", Chosen());
        Assert.Empty(zones.Changes);
        // The name's first bracket jumped to its other end in a window that reads right to left.
        Assert.Equal(BidiText.Isolate("(UTC-10:00) Hawaii"), (string)Box()!.Items.Cast<ComboBoxItem>().First().Content);
        Assert.Equal("Time zone", UIElementAutomationPeer.CreatePeerForElement(Box()!).GetName());
        Assert.Contains(DisplayTime.Minutes(DateTime.Now).Substring(0, 13), Clock());

        // Typing a place finds it, though every name starts with its offset.
        Assert.Equal("Hawaii", TextSearch.GetText(Box()!.Items.Cast<ComboBoxItem>().First()));
        Choose("Hawaiian Standard Time");
        ShellWindowFixture.PumpUntil(() => zones.Changes.Count == 1 && Chosen() == "Hawaiian Standard Time");
        Assert.Equal(["Hawaiian Standard Time"], zones.Changes);

        // One Windows refuses goes back to the zone in use, and the status line says so.
        zones.Refuses = true;
        Choose("Pacific Standard Time");
        ShellWindowFixture.PumpUntil(() => zones.Changes.Count == 2 && Chosen() == "Hawaiian Standard Time");
        zones.Refuses = false;

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Views.Save((FrameworkElement)window.Content, $"time-{locale}-{theme}".ToLowerInvariant());
        }
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        window.RelocalizeDynamicUi();
        window.Width = window.MinWidth;
        Views.Pump(400);
        Views.Save((FrameworkElement)window.Content, "time-narrow");

        ComboBox? Box() => PowerPageScenario.Box(page, "TimeZone");
        string? Chosen() => (Box()?.SelectedItem as ComboBoxItem)?.Tag as string;
        void Choose(string id) => Box()!.SelectedItem = Box()!.Items.Cast<ComboBoxItem>().Single(item => id.Equals(item.Tag));
        string Clock() => string.Join("|", MenuBarTabBlendScenario.Descendants<TextBlock>(page).Where(text => text.IsVisible).Select(text => text.Text));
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
            var page = fixture.Window.Pane.Active!.PcSettings!.Page;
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

            string Hour() => clock.Text.Substring(0, 13);
            static string In(string zone) => DisplayTime.Minutes(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById(zone))).Substring(0, 13);
        }
        finally
        {
            if (windows.Current() != before) Assert.True(windows.Set(before));
        }
        Assert.Equal(before, windows.Current());
    }
}
