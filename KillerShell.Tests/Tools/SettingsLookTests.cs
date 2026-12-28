using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
                foreach (string state in new[] { "checking", "waiting", "installing", "uptodate", "restart", "failed", "declined" })
                {
                    using var windows = new UpdatesStandIn();
                    UpdatePage.Store = () => windows;
                    var look = new SettingsLook("update");
                    windows.Bring(look, state);
                    look.Save($"update-{state}-{name}");
                    look.Close();
                }
                foreach (string state in new[] { "devices", "looking", "nearby", "off" })
                {
                    using var bluetooth = new BluetoothDevicesStandIn();
                    BluetoothPage.Store = () => bluetooth;
                    var look = new SettingsLook("bluetooth");
                    bluetooth.Bring(look, state);
                    look.Save($"bluetooth-{state}-{name}");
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
            var measured = new SettingsLook("bluetooth");
            System.IO.File.WriteAllText(System.IO.Path.Combine(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE")!, "tabs.txt"),
                $"room {measured.Dialog.TabsScroll.ActualHeight}, tabs {measured.Dialog.SettingsTabs.ActualHeight}, foot {measured.Dialog.SettingsFoot.ActualHeight}");
            measured.Close();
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
        new("switch", "vEthernet (Default Switch)", 10_000_000_000, "172.20.0.1", "", "", "", "00-15-5D-00-00-01", Virtual: true),
        new("cable", "Ethernet", 1_000_000_000, "192.0.2.20", "", "192.0.2.1", "192.0.2.1", "00-1A-2B-3C-4D-5E"),
    ];

    internal AppSettingsDialog Dialog { get; } = new();
    private readonly FrameworkElement _content;

    internal SettingsLook(string? page)
    {
        _content = (FrameworkElement)Dialog.Content;
        Dialog.Open(page ?? "");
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

    /// <summary>Lays out the list that hangs from the search box. On the screen it has a window of its own, which isn't there in a test.</summary>
    internal void LayList(double scale = 1)
    {
        var card = Dialog.FindCard;
        VisualTreeHelper.SetRootDpi(card, new DpiScale(scale, scale));
        card.InvalidateMeasure();
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
    }

    /// <summary>A picture of the window with the list in its place under the search box.</summary>
    internal void SaveWithList(string name, double scale = 1)
    {
        Lay();
        var window = Views.Picture(_content, scale);
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawImage(window, new Rect(_content.RenderSize));
            if (Dialog.IsListing)
            {
                // The box's place first: laying out the list lays out the window too, and one that was never shown has no size then.
                Rect box = Dialog.FindBox.TransformToAncestor(_content).TransformBounds(new Rect(Dialog.FindBox.RenderSize));
                double width = _content.ActualWidth;
                LayList(scale);
                var card = Dialog.FindCard;
                var list = new RenderTargetBitmap((int)Math.Ceiling(card.DesiredSize.Width * scale), (int)Math.Ceiling(card.DesiredSize.Height * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
                list.Render(card);
                double left = box.Left - card.Margin.Left;
                if (Dialog.FlowDirection == FlowDirection.RightToLeft) left = width - left - card.DesiredSize.Width;
                context.DrawImage(list, new Rect(left, box.Bottom - 1, list.Width, list.Height));
            }
        }
        var bitmap = new RenderTargetBitmap(window.PixelWidth, window.PixelHeight, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        Views.Write(bitmap, name);
    }

    internal void Close() => Dialog.Settings.Shutdown();
}

/// <summary>Windows Update with made-up updates, whose work goes on until it is let go.</summary>
internal sealed class UpdatesStandIn : IUpdateStore, IDisposable
{
    private readonly ManualResetEventSlim _go = new(true);
    private Action<UpdateStep> _told = _ => { };

    internal static readonly PcUpdate[] Waiting =
    [
        new("a", "2026-12 Cumulative Update for Windows 11, version 25H2 for x64-based Systems (KB5000003)", false, PcUpdateKind.Security),
        new("b", "Security Intelligence Update for Microsoft Defender Antivirus - KB2267602 (Version 1.467.0.0)", false, PcUpdateKind.Security),
        new("c", "Example - Net - 2.1.0.4", false, PcUpdateKind.Driver),
        new("d", "Example Studio 2026 (18.13.1)", false, PcUpdateKind.Other),
    ];
    internal IReadOnlyList<PcUpdate> Updates = [];
    /// <summary>Declines: the user says no when Windows asks for an administrator.</summary>
    internal bool Fails, Restarts, Declines, Closed;
    private bool _products = true;
    internal int OnlineLooks;

    /// <summary>What Windows is asked to do from now on goes on until <see cref="LetGo"/>.</summary>
    internal void Hold() => _go.Reset();
    internal void LetGo() => _go.Set();

    /// <summary>Windows says how far it is.</summary>
    internal void Tell(UpdateStep step) => _told(step);

    public WindowsUpdateState Read() => new(new DateTime(2026, 12, 23, 12, 38, 0), Restarts, _products, false, false, null, (17, 22),
    [
        new("2026-12 Security Update (KB5000002)", new DateTime(2026, 12, 11), true, ""),
        new("Example Studio 2026 Security Update (18.13.0)", new DateTime(2026, 12, 9), false, ""),
        new("Example - Display - 31.0.15", new DateTime(2026, 11, 30), true, ""),
    ]);
    public IReadOnlyList<PcUpdate>? Find(bool online)
    {
        if (online)
        {
            OnlineLooks++;
            _go.Wait();
        }
        return online && Fails ? null : Updates;
    }
    public AdminAnswer Install(IReadOnlyList<string> ids, Action<UpdateStep> told)
    {
        _told = told;
        _go.Wait();
        return Declines ? AdminAnswer.Declined : Fails ? AdminAnswer.Failed : AdminAnswer.Done;
    }
    public AdminAnswer SetOtherProducts(bool on)
    {
        if (Declines) return AdminAnswer.Declined;
        _products = on;
        return AdminAnswer.Done;
    }

    internal void Bring(SettingsLook look, string state)
    {
        if (state is "waiting" or "installing" or "declined") Updates = Waiting;
        Restarts = state == "restart";
        look.Page.Refresh();
        look.Settle(500);
        if (state is "waiting" or "uptodate" or "restart") return;
        Fails = state == "failed";
        Declines = state == "declined";
        if (!Fails && !Declines) Hold();
        Views.Click(look.Part<Button>(state is "installing" or "declined" ? "InstallAll" : "CheckUpdates"));
        look.Settle(500);
        if (state != "installing") return;
        Tell(new("b", false, 43));
        look.Settle();
    }

    public void Dispose()
    {
        Closed = true;
        _go.Set();
    }
}

/// <summary>Bluetooth devices as Windows lists them: one entry for every adapter the PC ever paired a device through.</summary>
internal sealed class BluetoothDevicesStandIn : IBluetoothStore, IDisposable
{
    private readonly ManualResetEventSlim _go = new(true);

    internal bool? On = true;
    internal bool Throws;
    internal readonly List<string> Forgotten = [];

    /// <summary>Looking for devices goes on until <see cref="LetGo"/>.</summary>
    internal void Hold() => _go.Reset();
    internal void LetGo() => _go.Set();

    private static BluetoothDevice Entry(int adapter, int device, string name, BluetoothKind kind, bool connected = false, bool paired = true)
        => new($"Bluetooth#Bluetoothaa:00:00:00:00:0{adapter}-02:00:00:00:00:{device}", name, paired, connected, default, kind);

    internal static readonly BluetoothDevice[] Entries =
    [
        Entry(1, 11, "Desk Speaker", BluetoothKind.Speaker), Entry(2, 11, "Desk Speaker", BluetoothKind.Speaker),
        Entry(1, 12, "Example Headset", BluetoothKind.Headphones), Entry(2, 12, "Example Headset", BluetoothKind.Headphones, connected: true), Entry(2, 13, "Example Headset", BluetoothKind.Headphones),
        Entry(2, 14, "Example Keyboard", BluetoothKind.Keyboard, connected: true),
        Entry(2, 15, "Example Mouse", BluetoothKind.Mouse),
        Entry(2, 16, "Example Phone", BluetoothKind.Phone),
        Entry(2, 17, "HX-20", BluetoothKind.Other),
    ];

    public BluetoothState Read(bool look)
    {
        if (Throws) throw new System.Runtime.InteropServices.COMException();
        if (look) _go.Wait();
        return new(On, On != true ? [] : [.. BluetoothDevice.Each(Entries.Where(entry => !Forgotten.Contains(entry.Id))).OrderBy(device => device.Name), .. look ? new[] { Entry(2, 21, "Example Gamepad", BluetoothKind.Gamepad, paired: false), Entry(2, 22, "TV 55", BluetoothKind.Other, paired: false) } : []]);
    }

    public bool SetOn(bool on) { On = on; return true; }
    public bool Pair(string id) => true;
    public bool Forget(string id) { Forgotten.Add(id); return true; }

    internal void Bring(SettingsLook look, string state)
    {
        if (state == "off") On = false;
        look.Page.Refresh();
        look.Settle(500);
        if (state is not ("looking" or "nearby")) return;
        if (state == "looking") _go.Reset();
        Views.Click(look.Part<Button>("BluetoothLook"));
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
internal sealed class WifiStandIn(bool? on, params WifiNetwork[] networks) : IWifiStore
{
    public WifiState Read() => new(on, networks);
    public bool SetOn(bool on) => true;
    public bool Join(WifiNetwork network, string? password) => true;
    public bool Leave() => true;
    public bool Forget(WifiNetwork network) => true;
}
