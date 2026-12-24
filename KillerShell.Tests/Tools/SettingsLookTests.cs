using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The Settings window's content, laid out and drawn without a window, over stand-ins for Windows.</summary>
public sealed class SettingsLookTests
{
    [EvidenceFact]
    public Task PicturesOfTheSettingsPages() => RuntimeComponentProcess.Run(nameof(SettingsPicturesScenario), 240000);
}

/// <summary>Runs only when pictures are asked for, with KILLERSHELL_UI_EVIDENCE.</summary>
public sealed class EvidenceFactAttribute : FactAttribute
{
    public EvidenceFactAttribute()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) Skip = "KILLERSHELL_UI_EVIDENCE is not set.";
    }
}

public static class SettingsPicturesScenario
{
    private static readonly (string Name, Theme Theme, Accent Accent)[] Looks = [("dark", Theme.Dark, Accent.Blue), ("light", Theme.Light, Accent.Blue), ("98se", Theme.SE98, Accent.Blue)];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            foreach (var (name, theme, accent) in Looks)
            {
                ThemeManager.LoadDict(theme, accent);
                foreach (string state in new[] { "checking", "waiting", "installing", "uptodate", "failed" })
                {
                    using var windows = new UpdatesStandIn();
                    UpdatePage.Store = () => windows;
                    var look = new SettingsLook("update");
                    windows.Bring(look, state);
                    look.Save($"update-{state}-{name}");
                    look.Close();
                }
                PrivacyPage.Store = new PrivacyStandIn();
                Picture("privacy");
                TimePage.Zones = () => new ZonesStandIn();
                TimePage.Formats = () => new FormatsStandIn();
                TimePage.Sync = () => new SyncStandIn();
                Picture("time");
                WifiPage.Store = () => new WifiStandIn(false);
                NetworkPage.Source = () => SettingsLook.Cable;
                Picture("wifi");
                Picture("network");

                void Picture(string page)
                {
                    var look = new SettingsLook(page);
                    look.Page.Refresh();
                    look.Settle();
                    look.Save($"{page}-{name}");
                    look.Close();
                }
            }
        }
        finally { app.Shutdown(); }
    }
}

/// <summary>The Settings window at its usual size, with one page open, that is never shown.</summary>
internal sealed class SettingsLook
{
    /// <summary>A PC on a cable whose Wi-Fi isn't connected, and with a virtual switch.</summary>
    internal static readonly IReadOnlyList<Connection> Cable =
    [
        new("switch", "vEthernet (Default Switch)", 10_000_000_000, "172.20.0.1", "", "", "", "00-15-5D-00-00-01"),
        new("cable", "Ethernet", 1_000_000_000, "192.0.2.20", "", "192.0.2.1", "192.0.2.1", "00-1A-2B-3C-4D-5E"),
    ];

    internal AppSettingsDialog Dialog { get; } = new();
    private readonly FrameworkElement _content;

    internal SettingsLook(string? page)
    {
        _content = (FrameworkElement)Dialog.Content;
        if (page != null) Dialog.OpenWindowsPage(page);
        Lay();
    }

    internal PcPage Page => Dialog.Settings.Page;

    internal T Part<T>(string id) where T : FrameworkElement => MenuBarTabBlendScenario.Descendants<T>(_content).Single(part => AutomationProperties.GetAutomationId(part) == id);

    internal IEnumerable<T> Parts<T>() where T : DependencyObject => MenuBarTabBlendScenario.Descendants<T>(_content);

    internal void Lay()
    {
        var size = new Size(Dialog.Width, Dialog.Height);
        _content.Measure(size);
        _content.Arrange(new Rect(size));
        _content.UpdateLayout();
    }

    internal void Settle(int milliseconds = 300)
    {
        Views.Pump(milliseconds);
        Lay();
    }

    internal void Until(Func<bool> ready) => ShellWindowFixture.PumpUntil(() => { Lay(); return ready(); });

    internal void Save(string name)
    {
        Lay();
        Views.Save(_content, name);
    }

    internal void Close() => Dialog.Settings.Shutdown();
}

/// <summary>Windows Update with made-up updates, whose work goes on until it is let go.</summary>
internal sealed class UpdatesStandIn : IUpdateStore, IDisposable
{
    private readonly ManualResetEventSlim _go = new(true);
    private bool _fails;

    internal static readonly PcUpdate[] Waiting =
    [
        new("a", "2026-12 Cumulative Update for Windows 11, version 25H2 for x64-based Systems (KB5000003)", false),
        new("b", "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.0.0)", false),
        new("c", "Example - Net - 2.1.0.4", false),
        new("d", "Example Studio 2026 (18.13.1)", false),
    ];
    internal IReadOnlyList<PcUpdate> Updates = [];

    public WindowsUpdateState Read() => new(new DateTime(2026, 12, 23, 12, 38, 0), false, true, false, false, null, (17, 22),
    [
        new("2026-12 Security Update (KB5000002)", new DateTime(2026, 12, 11), true, ""),
        new("Example Studio 2026 Security Update (18.13.0)", new DateTime(2026, 12, 9), false, ""),
        new("Example - Display - 31.0.15", new DateTime(2026, 11, 30), true, ""),
    ]);
    public IReadOnlyList<PcUpdate>? Find(bool online)
    {
        if (online) _go.Wait();
        return online && _fails ? null : Updates;
    }
    public bool Install(IReadOnlyList<string> ids) { _go.Wait(); return true; }
    public bool SetOtherProducts(bool on) => true;

    internal void Bring(SettingsLook look, string state)
    {
        if (state is "waiting" or "installing") Updates = Waiting;
        look.Page.Refresh();
        look.Settle(500);
        if (state is "waiting" or "uptodate") return;
        _fails = state == "failed";
        if (!_fails) _go.Reset();
        Views.Click(look.Part<Button>(state == "installing" ? "InstallAll" : "CheckUpdates"));
        look.Settle(500);
    }

    public void Dispose() => _go.Set();
}

internal sealed class PrivacyStandIn : IPrivacyStore
{
    public PrivacyState Read(PrivatePart part) => new(true, true, part != PrivatePart.Microphone, false);
}

internal sealed class ZonesStandIn : ITimeZones
{
    public IReadOnlyList<TimeZoneChoice> All() => [new("p", "(UTC-08:00) Pacific Time (US & Canada)")];
    public string Current() => "p";
    public bool Set(string id) => true;
}

internal sealed class FormatsStandIn : IClockFormats
{
    public string Date() => "M/d/yyyy";
    public string Time() => "h:mm tt";
    public bool SetDate(string pattern) => true;
    public bool SetTime(string pattern) => true;
}

internal sealed class SyncStandIn : ITimeSync
{
    public TimeSyncState Read() => TimeSyncState.On;
    public bool SetAutomatic(bool on) => true;
    public bool SyncNow() => true;
    public bool SetClock(DateTime time) => true;
}

/// <param name="on">Null for a PC without a Wi-Fi adapter.</param>
internal sealed class WifiStandIn(bool? on) : IWifiStore
{
    public WifiState Read() => new(on, []);
    public bool SetOn(bool on) => true;
    public bool Join(WifiNetwork network, string? password) => true;
    public bool Leave() => true;
    public bool Forget(WifiNetwork network) => true;
}
