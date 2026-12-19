using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>What the Bluetooth page shows. On is null when there is no radio.</summary>
    internal sealed record BluetoothState(bool? On, IReadOnlyList<BluetoothDevice> Devices);

    /// <param name="Container">The thing itself, which Windows also gives to its sound devices. Empty when it has none.</param>
    internal sealed record BluetoothDevice(string Id, string Name, bool Paired, bool Connected, Guid Container = default);

    internal interface IBluetoothStore
    {
        /// <param name="look">Also looks for devices nearby that aren't paired, which takes several seconds.</param>
        BluetoothState Read(bool look);
        bool SetOn(bool on);
        bool Pair(string id);
        bool Forget(string id);
    }

    /// <summary>Windows' radio and pairing classes. Pairing asks for nothing, so a device that wants a PIN is left to Windows.</summary>
    internal sealed class WindowsBluetooth : IBluetoothStore
    {
        private const string Connected = "System.Devices.Aep.IsConnected", Container = "System.Devices.Aep.ContainerId";
        private static readonly Type Radios = WinRt.Class("Windows.Devices.Radios.Radio");
        private static readonly Type Infos = WinRt.Class("Windows.Devices.Enumeration.DeviceInformation");
        private static readonly Type Classic = WinRt.Class("Windows.Devices.Bluetooth.BluetoothDevice");
        private static readonly Type Low = WinRt.Class("Windows.Devices.Bluetooth.BluetoothLEDevice");

        public BluetoothState Read(bool look)
        {
            var radio = Radio();
            bool? on = radio == null ? null : (int)WinRt.Get(radio, "State")! == 1;   // RadioState.On
            var devices = new List<BluetoothDevice>();
            if (on == true)
                foreach (bool paired in look ? new[] { true, false } : [true])
                    foreach (var type in new[] { Classic, Low })
                        foreach (object info in Find((string)WinRt.Static(type, "GetDeviceSelectorFromPairingState", paired)!))
                        {
                            string name = (string)WinRt.Get(info, "Name")!;
                            string id = (string)WinRt.Get(info, "Id")!;
                            if (name.Length == 0 || devices.Any(device => device.Id == id)) continue;
                            var properties = (IReadOnlyDictionary<string, object>)WinRt.Get(info, "Properties")!;   // a read-only map in Windows
                            devices.Add(new(id, name, paired, properties.TryGetValue(Connected, out var yes) && yes is true,
                                properties.TryGetValue(Container, out var container) && container is Guid its ? its : Guid.Empty));
                        }
            return new(on, [.. devices.OrderByDescending(device => device.Paired).ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)]);
        }

        public bool SetOn(bool on)
        {
            if (Radio() is not { } radio) return false;
            if ((int)WinRt.Wait(WinRt.Static(Radios, "RequestAccessAsync")!)! != 1) return false;   // RadioAccessStatus.Allowed
            return (int)WinRt.Wait(WinRt.Call(radio, "SetStateAsync", WinRt.Enum(radio.GetType(), "SetStateAsync", 0, on ? 1 : 2))!)! == 1;
        }

        // DevicePairingResultStatus: Paired is 0, AlreadyPaired 3. DeviceUnpairingResultStatus: Unpaired 0, AlreadyUnpaired 1.
        public bool Pair(string id) => Pairing(id) is { } pairing
            && (int)WinRt.Get(WinRt.Wait(WinRt.Call(pairing, "PairAsync")!, 60)!, "Status")! is 0 or 3;

        public bool Forget(string id) => Pairing(id) is { } pairing
            && (int)WinRt.Get(WinRt.Wait(WinRt.Call(pairing, "UnpairAsync")!)!, "Status")! is 0 or 1;

        private static object? Pairing(string id)
            => WinRt.Wait(WinRt.Static(Infos, "CreateFromIdAsync", id)!) is { } info ? WinRt.Get(info, "Pairing") : null;

        private static object? Radio()
            => ((IEnumerable)WinRt.Wait(WinRt.Static(Radios, "GetRadiosAsync")!)!).Cast<object>()
                .FirstOrDefault(radio => (int)WinRt.Get(radio, "Kind")! == 3);   // RadioKind.Bluetooth

        private static IEnumerable<object> Find(string selector)
            => ((IEnumerable)WinRt.Wait(WinRt.Static(Infos, "FindAllAsync", selector, new List<string> { Connected, Container })!)!).Cast<object>();
    }
}
