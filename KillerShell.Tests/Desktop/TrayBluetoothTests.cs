using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Which devices the Bluetooth card lists and what it says of each, without Windows or a window.</summary>
public sealed class TrayDeviceTests
{
    private static readonly Guid Head = Guid.NewGuid(), Box = Guid.NewGuid(), Pen = Guid.NewGuid();

    [Fact]
    public void ADeviceIsMatchedToItsOwnSound()
    {
        BluetoothDevice[] paired =
        [
            new("a", "Speaker", true, false, Box), new("b", "Headphones", true, true, Head), new("c", "Headphones", true, false, Head),
            new("d", "Pen", true, true, Pen), new("e", "Neighbor's TV", false, false, Guid.NewGuid()),
        ];
        BluetoothSound[] sounds =
        [
            new(Head, "calls", true, Calls: true), new(Head, "music", true, Calls: false), new(Box, "box", false, Calls: false),
        ];

        var shown = TrayDevice.Of(paired, sounds, "speakers");

        // Connected ones first. Headphones paired with both kinds of Bluetooth are one row, and music goes to their better half.
        Assert.Equal(["Headphones", "Pen", "Speaker"], shown.Select(device => device.Name));
        Assert.Equal([(true, true, "music", false), (true, false, "", false), (false, true, "", false)],
            shown.Select(device => (device.Connected, device.Sounds, device.Output, device.Playing)));
        Assert.True(TrayDevice.Of(paired, sounds, "music")[0].Playing);
    }

    [Fact]
    public void TwoOfTheSameHeadphonesStayApart()
    {
        BluetoothDevice[] paired = [new("a", "Headphones", true, true, Head), new("b", "Headphones", true, true, Box), new("c", "Pen", true, true, Pen)];
        var shown = TrayDevice.Of(paired,
            [new(Head, "old", false, false, "Old ones (Headphones)"), new(Head, "old calls", false, true, "Headset (Headphones Hands-Free)"), new(Box, "new", true, false, "Headphones (2- Headphones)")], "");
        // Under the names they have in Windows' sound settings. The old ones are in reach, but no sound is.
        Assert.Equal([("Headphones (2- Headphones)", "new", true), ("Pen", "", true), ("Old ones (Headphones)", "", false)],
            shown.Select(device => (device.Name, device.Output, device.Connected)));
    }

    [Fact]
    public void DevicesWithNoContainerAreNotTakenForOne()
        => Assert.Equal(2, TrayDevice.Of([new("a", "Mouse", true, true), new("b", "Keyboard", true, true)], [new(Guid.Empty, "x", true, false)], "x")
            .Count(device => device is { Connected: true, Sounds: false, Playing: false }));
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TrayBluetoothWindowTests
{
    [Fact]
    public Task DevicesConnectFromTheTraysCards() => RuntimeComponentProcess.Run(nameof(TrayBluetoothScenario), 180000);
}

/// <summary>The Bluetooth and sound cards on the real bar, with devices the test made up.</summary>
public static class TrayBluetoothScenario
{
    private sealed class Devices : ITrayBluetooth
    {
        internal List<TrayDevice> All =
        [
            new("1", "Headphones", Guid.NewGuid(), true, true, "hp", false), new("2", "Mouse", Guid.NewGuid(), true, false, "", false),
            new("3", "Kitchen speaker", Guid.NewGuid(), false, true, "", false), new("4", "Speaker with a name that is a good deal longer than a card is wide", Guid.NewGuid(), false, true, "", false),
        ];
        internal readonly List<string> Asked = [];
        internal Action<bool>? Done;

        public void Look(Action<IReadOnlyList<TrayDevice>> found) => found([.. All]);
        public void Connect(TrayDevice device, Action<bool> done) => Ask("connect " + device.Id, done);
        public void Disconnect(TrayDevice device, Action<bool> done) => Ask("disconnect " + device.Id, done);
        public void Play(TrayDevice device, Action<bool> done) => Ask("play " + device.Id, done);

        private void Ask(string what, Action<bool> done)
        {
            Asked.Add(what);
            Done = done;
        }

        internal void Becomes(string id, Func<TrayDevice, TrayDevice> change) => All = [.. All.Select(device => device.Id == id ? change(device) : device)];
    }

    private sealed class Outputs : ISound
    {
        internal string Output = "a";
        internal int Volume = -1;

        public void LookAtDevices(Action<SoundDevices> found) => found(new(
            [new("hp", "Headphones (Wireless headphones)"), new("a", "Speakers (High Definition Audio Device)"), new("tv", "TV (Display Audio)")], Output, [], "", 0, false));
        public void Use(string device, Action<bool> done) { Output = device; done(true); }
        public void Set(int percent) => Volume = percent;
        public void Check() { }
        public void Mute(bool muted) { }
        public void Look(Action<IReadOnlyList<ProgramSound>> found) { }
        public void Set(string program, int percent) { }
        public void Mute(string program, bool muted) { }
        public void SetInput(int percent) { }
        public void MuteInput(bool muted) { }
        public void Stop() { }
    }

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.TrashPolka);
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        var network = new NetworkState(NetworkKind.Wired, true, "");
        var sound = new SoundState("Speakers (High Definition Audio Device)", 40, false);

        var devices = new Devices();
        BarTrayScenario.Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, null, true, new Outputs(), devices), bar =>
            BarTrayScenario.WithCard(bar, "BarBluetooth", card =>
            {
                Assert.Equal([
                    ("Headphones, Connected", "Play here"), ("Mouse, Connected", ""), ("Kitchen speaker, Not connected", "Connect"),
                    ("Speaker with a name that is a good deal longer than a card is wide, Not connected", "Connect")], Said(card));
                BarTrayScenario.Save(BarTrayScenario.Root(card), "bluetooth-card");
                foreach (var row in Rows(card))
                    Assert.True(((FrameworkElement)row.Header).TranslatePoint(new Point(((FrameworkElement)row.Header).ActualWidth, 0), row).X <= row.ActualWidth, AutomationProperties.GetName(row) + " runs off the card.");

                // Connected, but the sound is elsewhere: one click brings it here, and the next lets the headphones go.
                Press(card, 0);
                Assert.Equal("Headphones, Just a moment...", Said(card)[0].Name);
                Press(card, 0);   // once is enough
                Assert.Equal(["play 1"], devices.Asked);
                devices.Becomes("1", device => device with { Playing = true });
                Finish(true);
                Assert.Equal(("Headphones, Connected, playing sound", "Disconnect"), Said(card)[0]);
                Press(card, 0);
                Assert.Equal("disconnect 1", devices.Asked.Last());
                devices.Becomes("1", device => device with { Connected = false, Output = "", Playing = false });
                Finish(true);
                Assert.Equal(("Headphones, Not connected", "Connect"), Said(card)[0]);

                // One that is switched off says so, and can be tried again.
                Press(card, 2);
                Finish(false);
                Assert.Equal(("Kitchen speaker, Didn't respond. Is it on and nearby?", "Connect"), Said(card)[2]);
                BarTrayScenario.Save(BarTrayScenario.Root(card), "bluetooth-card-failed");
                Press(card, 2);
                devices.Becomes("3", device => device with { Connected = true, Output = "box", Playing = true });
                Finish(true);
                Assert.Equal(("Kitchen speaker, Connected, playing sound", "Disconnect"), Said(card)[2]);
                BarTrayScenario.Save(BarTrayScenario.Root(card), "bluetooth-card-playing");

                // A mouse connects by itself. Clicking it asks for nothing.
                int asked = devices.Asked.Count;
                Press(card, 1);
                Assert.Equal(asked, devices.Asked.Count);

                // One that is paired while the card is open turns up.
                devices.All.Add(new("5", "Pen", Guid.NewGuid(), true, false, "", false));
                BarTrayScenario.Pump(2300);
                Assert.Equal(5, Rows(card).Count);
            }));

        void Finish(bool done)
        {
            devices.Done!(done);
            BarTrayScenario.Pump(150);
        }

        BarTrayScenario.Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, null, true, null, new Devices { All = [] }), bar =>
            BarTrayScenario.WithCard(bar, "BarBluetooth", card => Assert.Equal("No paired devices", Said(card).Single().Name)));

        var outputs = new Outputs();
        BarTrayScenario.Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, null, true, outputs, devices), bar =>
            BarTrayScenario.WithCard(bar, "BarSound", card =>
            {
                BarTrayScenario.Save(BarTrayScenario.Root(card), "sound-card");
                Assert.Equal(3, Rows(card).Count);
                Press(card, 0);
                Assert.Equal("hp", outputs.Output);
                Assert.Equal("Headphones (Wireless headphones)", AutomationProperties.GetName(Rows(card).Single(row => row.Icon != null)));

                // Up and Down are the volume's, and the list's own once the keyboard is in it.
                Key(card, card);
                Assert.Equal(42, outputs.Volume);
                outputs.Volume = -1;
                Key(card, Rows(card)[1]);
                Assert.Equal(-1, outputs.Volume);
            }));

        foreach (var locale in new[] { Locale.De, Locale.Ar, Locale.RuRU })
            foreach (Theme theme in locale == Locale.De ? Enum.GetValues(typeof(Theme)).Cast<Theme>() : [Theme.Dark])
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(theme);
                BarTrayScenario.Open(screen, new BarShape(BarEdge.Bottom, 40), new TrayStatus(sound, network, null, true, outputs, devices), bar =>
                {
                    BarTrayScenario.WithCard(bar, "BarBluetooth", card => BarTrayScenario.Save(BarTrayScenario.Root(card), $"bluetooth-{locale}-{theme}".ToLowerInvariant()));
                    BarTrayScenario.WithCard(bar, "BarSound", card => BarTrayScenario.Save(BarTrayScenario.Root(card), $"outputs-{locale}-{theme}".ToLowerInvariant()));
                });
            }
    }

    private static List<MenuItem> Rows(ContextMenu card)
        => [.. card.Items.Cast<MenuItem>().Where(row => AutomationProperties.GetAutomationId(row).StartsWith("Device:", StringComparison.Ordinal))];

    private static List<(string Name, string Action)> Said(ContextMenu card) => [.. Rows(card).Select(row => (AutomationProperties.GetName(row), AutomationProperties.GetHelpText(row)))];

    private static void Press(ContextMenu card, int row)
    {
        Rows(card)[row].RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        BarTrayScenario.Pump(150);
    }

    private static void Key(ContextMenu card, UIElement on)
        => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(card), 0, System.Windows.Input.Key.Up) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
}
