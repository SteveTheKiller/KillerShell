using System;
using System.Linq;
using System.Windows;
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
        private readonly StackPanel _paired = new(), _nearby = new(), _onCard, _pairedCard, _nearbyCard, _noRadio;
        private readonly Button _look;
        private IBluetoothStore? _store;
        private bool _looked;

        internal BluetoothPage()
        {
            _on = Check("BluetoothOn", "Str_Pc_Bluetooth", on => Change(store => store.SetOn(on)));
            _look = Action("BluetoothLook", "Str_Pc_LookForDevices", () => { _looked = true; _look!.IsEnabled = false; Change(_ => true); });
            _noRadio = Section(null, Note("Str_Pc_NoBluetooth"));
            _pairedCard = Section("Str_Pc_MyDevices", _paired);
            _nearbyCard = Section("Str_Pc_Nearby", _nearby, Buttons(_look));
            _onCard = Section(null, _on);
            var all = new StackPanel();
            all.Children.Add(_onCard);
            all.Children.Add(_noRadio);
            all.Children.Add(_pairedCard);
            all.Children.Add(_nearbyCard);
            Children.Add(all);
        }

        internal override string Id => "bluetooth";
        internal override string NameKey => "Str_Pc_Bluetooth";
        internal override int Glyph => 0xE702;
        internal override string WindowsPage => "bluetooth";

        internal override void Refresh() => Change(_ => true);

        private void Change(Func<IBluetoothStore, bool> change)
        {
            bool look = _looked;
            Run(() => change(_store ??= Store()), () => _store!.Read(look), Show);
        }

        private void Show(BluetoothState state)
        {
            _noRadio.Visibility = Shown(state.On == null);
            _onCard.Visibility = Shown(state.On != null);
            Put(_on, state.On == true);
            _pairedCard.Visibility = Shown(state.On == true && state.Devices.Any(device => device.Paired));
            _nearbyCard.Visibility = Shown(state.On == true);
            _look.IsEnabled = true;

            _paired.Children.Clear();
            _nearby.Children.Clear();
            foreach (var device in state.Devices)
            {
                var button = device.Paired
                    ? Action("Forget:" + device.Name, "Str_Pc_Forget", () => Change(store => store.Forget(device.Id)))
                    : Action("Pair:" + device.Name, "Str_Pc_Pair", () => Change(store => store.Pair(device.Id)));
                var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
                if (device.Connected)
                {
                    var connected = Note("Str_Pc_Connected");
                    connected.VerticalAlignment = VerticalAlignment.Center;
                    connected.Margin = new Thickness(0, 0, 8, 0);
                    row.Children.Add(connected);
                }
                row.Children.Add(button);
                (device.Paired ? _paired : _nearby).Children.Add(NamedRow(device.Name, row));
            }
            if (_looked && _nearby.Children.Count == 0) _nearby.Children.Add(Note("Str_Pc_NothingNearby"));
        }
    }
}
