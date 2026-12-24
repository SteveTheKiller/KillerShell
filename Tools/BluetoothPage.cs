using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The Bluetooth radio, the devices paired with it, and the ones nearby that could be.</summary>
    internal sealed class BluetoothPage : PcPage
    {
        /// <summary>Where the radio and devices come from. Tests put their own here.</summary>
        internal static Func<IBluetoothStore> Store { get; set; } = () => new WindowsBluetooth();

        private readonly CheckBox _on;
        private readonly StackPanel _paired = new(), _nearby = new(), _around = new();
        private readonly Border _card, _nearbyCard;
        private readonly PcRow _noRadio;
        private readonly TextBlock _note = Note("Str_Pc_LookingForDevices");
        private readonly Button _look;
        private IBluetoothStore? _store;
        private bool _looked;

        internal BluetoothPage()
        {
            _on = SwitchRow("BluetoothOn", "Str_Pc_Bluetooth", on => Change(store => store.SetOn(on)));
            _look = Action("BluetoothLook", "Str_Pc_LookForDevices", 0xE721, Look);
            _noRadio = new PcRow(0xE702, "MutedTextBrush") { Margin = new Thickness(9, 0, 9, 0) };
            _noRadio.Title.SetResourceReference(TextBlock.TextProperty, "Str_Pc_NoBluetooth");
            _card = Card(_on, _paired);
            _nearbyCard = Card(_nearby);
            _note.Margin = new Thickness(1, 0, 0, 0);
            AutomationProperties.SetAutomationId(_note, "BluetoothNearby");
            foreach (var hidden in new UIElement[] { _noRadio, _note, _nearbyCard }) hidden.Visibility = Visibility.Collapsed;
            foreach (var part in new UIElement[] { Title("Str_Pc_Nearby", _look), _note, _nearbyCard }) _around.Children.Add(part);
            Children.Add(new StackPanel { Children = { _card, _noRadio, _around } });
        }

        internal override string Id => "bluetooth";
        internal override string NameKey => "Str_Pc_Bluetooth";
        internal override int Glyph => 0xE702;
        internal override string WindowsPage => "bluetooth";
        internal override bool Rows => true;

        internal override void Refresh() => Change(_ => true);

        private void Look()
        {
            _looked = true;
            BusyUntilDone(_look);
            Tell("Str_Pc_LookingForDevices");
            Say(_note.Text);
            Change(_ => true, looking: true);
        }

        private void Change(Func<IBluetoothStore, bool> change, bool looking = false)
        {
            bool look = _looked;
            Run(() => change(_store ??= Store()), () => _store!.Read(look), state => Show(state, looking));
        }

        private void Tell(string key)
        {
            _note.SetResourceReference(TextBlock.TextProperty, key);
            _note.Visibility = Visibility.Visible;
        }

        private void Show(BluetoothState state, bool looked)
        {
            bool on = state.On == true;
            _noRadio.Visibility = Shown(state.On == null);
            _card.Visibility = Shown(state.On != null);
            Put(_on, on);
            _around.Visibility = Shown(on);

            _paired.Children.Clear();
            _nearby.Children.Clear();
            foreach (var device in state.Devices.OrderByDescending(device => device.Connected)) (device.Paired ? _paired : _nearby).Children.Add(Row(device));
            Bare(_card, _paired.Children.Count == 0);
            _nearbyCard.Visibility = Shown(_nearby.Children.Count > 0);
            _note.Visibility = Visibility.Collapsed;
            if (_looked && _nearby.Children.Count == 0) Tell("Str_Pc_NothingNearby");
            if (looked) Say(_nearby.Children.Count == 0 ? _note.Text : string.Join(", ", state.Devices.Where(device => !device.Paired).Select(device => device.Name)));
        }

        private PcRow Row(BluetoothDevice device)
        {
            Button button = null!;
            button = device.Paired
                ? Action("Forget:" + device.Name, "Str_Pc_Forget", 0xE711, () => Do(store => Forget(store, device)))
                : Action("Pair:" + device.Name, "Str_Pc_Pair", 0xE71B, () => Do(store => store.Pair(device.Id)));
            // Many rows have the same button, so it is read out with the name of what it is for.
            AutomationProperties.SetHelpText(button, device.Name);
            var (glyph, kind) = Kinds[device.Kind];
            string[] under = [.. new[] { kind == null ? "" : Loc(kind), device.Mark }.Where(words => words.Length > 0)];
            var row = new PcRow(glyph, "TextBrush", device.Connected ? [Standing(0xE73E, "OkBrush", "Str_Pc_Connected"), button] : [button]) { Under = string.Join(", ", under) };
            row.Title.Text = BidiText.Isolate(device.Name);
            return row;

            void Do(Func<IBluetoothStore, bool> change)
            {
                BusyUntilDone(button);
                Change(change);
            }
        }

        /// <summary>Windows has a pairing for each adapter it was paired through. One that stays would show the device again.</summary>
        private static bool Forget(IBluetoothStore store, BluetoothDevice device)
        {
            bool all = true;
            foreach (string id in device.Ids) all &= store.Forget(id);
            return all;
        }

        private static readonly Dictionary<BluetoothKind, (int Glyph, string? Name)> Kinds = new()
        {
            [BluetoothKind.Headphones] = (0xE7F6, "Str_Pc_Headphones"), [BluetoothKind.Speaker] = (0xE7F5, "Str_Pc_Speaker"), [BluetoothKind.Microphone] = (0xE720, "Str_Pc_Microphone"),
            [BluetoothKind.Keyboard] = (0xE765, "Str_Pc_Keyboard"), [BluetoothKind.Mouse] = (0xE962, "Str_Pc_Mouse"), [BluetoothKind.Gamepad] = (0xE7FC, "Str_Pc_Gamepad"),
            [BluetoothKind.Phone] = (0xE8EA, "Str_Pc_Phone"), [BluetoothKind.Computer] = (0xE977, "Str_Evt_Computer"), [BluetoothKind.Printer] = (0xE749, "Str_Pc_Printer"),
            [BluetoothKind.Other] = (0xE702, null),
        };
    }
}
