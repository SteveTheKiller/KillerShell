using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;

namespace KillerShell.Services
{
    /// <summary>What the Bluetooth page shows. On is null when there is no radio.</summary>
    internal sealed record BluetoothState(bool? On, IReadOnlyList<BluetoothDevice> Devices);

    /// <param name="Container">The thing itself, which Windows also gives to its sound devices. Empty when it has none.</param>
    internal sealed record BluetoothDevice(string Id, string Name, bool Paired, bool Connected, Guid Container = default, BluetoothKind Kind = BluetoothKind.Other)
    {
        /// <summary>Every pairing Windows has for it.</summary>
        internal IReadOnlyList<string> Ids { get; init; } = [Id];

        /// <summary>What tells it apart from another one of the same name, or nothing when no other has it.</summary>
        internal string Mark { get; init; } = "";

        /// <summary>The device's own address, from an id such as Bluetooth#Bluetooth(adapter)-(device), or nothing.</summary>
        private static string Address(string id)
        {
            string last = id.Substring(id.LastIndexOf('-') + 1);
            return last.Length == 17 && last.Split(':').Length == 6 ? last.ToUpperInvariant() : "";
        }

        /// <summary>One for each device. Windows has an entry for every Bluetooth adapter it was ever paired through.</summary>
        internal static IReadOnlyList<BluetoothDevice> Each(IEnumerable<BluetoothDevice> entries)
        {
            var each = entries.GroupBy(one => (one.Paired, Address(one.Id) is { Length: > 0 } address ? address : one.Id)).Select(same =>
            {
                var first = same.OrderByDescending(one => one.Connected).ThenBy(one => one.Kind == BluetoothKind.Other).First();
                return first with { Ids = [.. same.Select(one => one.Id)] };
            }).ToList();
            return [.. each.Select(one => each.Count(other => other.Name == one.Name) > 1 ? one with { Mark = Address(one.Id) } : one)];
        }

        /// <param name="major">The class a classic device gives, with <paramref name="minor"/> under it.</param>
        /// <param name="look">The appearance a low energy device gives, with <paramref name="kindOfLook"/> under it.</param>
        internal static BluetoothKind KindOf(int major, int minor, int look, int kindOfLook) => (major, look) switch
        {
            (1, _) or (_, 2) => BluetoothKind.Computer,
            (2, _) or (_, 1) => BluetoothKind.Phone,
            (4, _) => minor switch { 1 or 2 or 6 => BluetoothKind.Headphones, 4 => BluetoothKind.Microphone, 5 or 7 or 8 => BluetoothKind.Speaker, _ => BluetoothKind.Other },
            (5, _) => (minor & 16) != 0 ? BluetoothKind.Keyboard : (minor & 32) != 0 ? BluetoothKind.Mouse : minor is 1 or 2 ? BluetoothKind.Gamepad : BluetoothKind.Other,
            (6, _) => (minor & 32) != 0 ? BluetoothKind.Printer : BluetoothKind.Other,
            (_, 15) => kindOfLook switch { 1 => BluetoothKind.Keyboard, 2 => BluetoothKind.Mouse, 3 or 4 => BluetoothKind.Gamepad, _ => BluetoothKind.Other },
            _ => BluetoothKind.Other,
        };
    }

    /// <summary>What a device is, from what it tells about itself.</summary>
    internal enum BluetoothKind { Other, Headphones, Speaker, Microphone, Keyboard, Mouse, Gamepad, Phone, Computer, Printer }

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
        private const string Connected = "System.Devices.Aep.IsConnected", Container = "System.Devices.Aep.ContainerId",
            Major = "System.Devices.Aep.Bluetooth.Cod.Major", Minor = "System.Devices.Aep.Bluetooth.Cod.Minor",
            Look = "System.Devices.Aep.Bluetooth.Le.Appearance.Category", KindOfLook = "System.Devices.Aep.Bluetooth.Le.Appearance.Subcategory";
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
                                properties.TryGetValue(Container, out var container) && container is Guid its ? its : Guid.Empty,
                                BluetoothDevice.KindOf(Number(Major), Number(Minor), Number(Look), Number(KindOfLook))));

                            int Number(string property) => properties.TryGetValue(property, out var number) && number is IConvertible ? Convert.ToInt32(number) : 0;
                        }
            return new(on, [.. BluetoothDevice.Each(devices).OrderByDescending(device => device.Paired).ThenBy(device => device.Name, StringComparer.CurrentCultureIgnoreCase)]);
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
            => ((IEnumerable)WinRt.Wait(WinRt.Static(Infos, "FindAllAsync", selector, new List<string> { Connected, Container, Major, Minor, Look, KindOfLook })!)!).Cast<object>();
    }
}
