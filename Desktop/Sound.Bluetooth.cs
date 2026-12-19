using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>A speaker or headphones on Bluetooth, also while it isn't connected. Container is the device it is part
    /// of, the same one its pairing names. Calls is the poorer half a headset has for phone calls.</summary>
    internal sealed record BluetoothSound(Guid Container, string Id, bool Active, bool Calls, string Name = "");

    internal sealed partial class Sound
    {
        private const int ConnectedOrNot = 1 | 8;   // DEVICE_STATE_ACTIVE, DEVICE_STATE_UNPLUGGED

        /// <summary>Asks for the Bluetooth ones, and which device sound comes out of. Called on the sound thread.</summary>
        internal void LookAtBluetooth(Action<IReadOnlyList<BluetoothSound>, string> found) => Do(() =>
        {
            IReadOnlyList<BluetoothSound> all = [];
            string output = "";
            try
            {
                if (_all != null) (all, output) = ([.. OnBluetooth().Select(one => one.Sound)], InUse(Out));
            }
            catch (Exception error) when (error is COMException or InvalidCastException) { /* gone while it was being read */ }
            found(all, output);
        });

        /// <summary>Asks the Bluetooth audio driver to connect a device or let it go, as Windows' own panel does.
        /// <paramref name="done"/> is told whether it took the request. Connecting itself takes a few seconds more.</summary>
        internal void Link(Guid container, bool connect, Action<bool> done) => Do(() =>
        {
            bool taken = false;
            try
            {
                if (_all != null)
                    foreach (var (sound, driver) in OnBluetooth())
                    {
                        if (sound.Container != container) continue;
                        var request = new KsProperty { Set = new Guid("7FA06C40-B8F6-4C7E-8556-E8C33A12E54D"), Id = connect ? 0 : 1, Flags = 1 };
                        taken |= driver.KsProperty(ref request, Marshal.SizeOf(typeof(KsProperty)), IntPtr.Zero, 0, out _) >= 0;
                    }
            }
            catch (Exception error) when (error is COMException or InvalidCastException) { /* gone while it was being asked */ }
            done(taken);
        });

        /// <summary>Behind each endpoint is the driver's own device, whose name says Bluetooth and which takes the requests.</summary>
        private List<(BluetoothSound Sound, IKsControl Driver)> OnBluetooth()
        {
            var found = new List<(BluetoothSound, IKsControl)>();
            if (_all!.EnumAudioEndpoints(Out, ConnectedOrNot, out var all) != 0 || all.GetCount(out int count) != 0) return found;
            Guid topology = typeof(IDeviceTopology).GUID, control = typeof(IKsControl).GUID;
            for (int i = 0; i < count; i++)
            {
                if (all.Item(i, out var device) != 0 || device.GetId(out string id) != 0 || device.GetState(out int state) != 0
                    || device.Activate(ref topology, 23, IntPtr.Zero, out object parts) != 0
                    || ((IDeviceTopology)parts).GetConnector(0, out var connector) != 0
                    || connector.GetDeviceIdConnectedTo(out string behind) != 0
                    || behind.IndexOf(@"\\?\bth", StringComparison.OrdinalIgnoreCase) < 0
                    || _all.GetDevice(behind, out var driver) != 0
                    || driver.Activate(ref control, 23, IntPtr.Zero, out object requests) != 0) continue;
                bool calls = behind.IndexOf("bthhf", StringComparison.OrdinalIgnoreCase) >= 0;
                try { found.Add((new BluetoothSound(ContainerOf(device), id, state == Connected, calls, NameOf(device)), (IKsControl)requests)); }
                catch (COMException) { /* gone while it was being read */ }
            }
            return found;
        }

        private static Guid ContainerOf(IMMDevice device)
        {
            var container = new PropertyKey { Set = new Guid("8C7ED206-3F8A-4827-B3AB-AE9E1FAEFC6C"), Id = 2 };
            if (device.OpenPropertyStore(0, out var properties) != 0 || properties.GetValue(ref container, out var value) != 0) return Guid.Empty;
            try { return value.Type == 72 && value.Text != IntPtr.Zero ? Marshal.PtrToStructure<Guid>(value.Text) : Guid.Empty; }   // VT_CLSID
            finally { PropVariantClear(ref value); }
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct KsProperty
        {
            internal Guid Set;
            internal int Id, Flags;
        }

        // The members called here, with the ones before them standing in for their places.
        [ComImport, Guid("2A07407E-6497-4A18-9787-32F79BD0D98F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDeviceTopology
        {
            [PreserveSig] int GetConnectorCount(out int count);
            [PreserveSig] int GetConnector(int index, out IConnector connector);
        }

        [ComImport, Guid("9C2C4058-23F5-41DE-877A-DF3AF236A09E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IConnector
        {
            [PreserveSig] int GetConnectorType();
            [PreserveSig] int GetDataFlow();
            [PreserveSig] int ConnectTo();
            [PreserveSig] int Disconnect();
            [PreserveSig] int IsConnected();
            [PreserveSig] int GetConnectedTo();
            [PreserveSig] int GetConnectorIdConnectedTo();
            [PreserveSig] int GetDeviceIdConnectedTo([MarshalAs(UnmanagedType.LPWStr)] out string id);
        }

        [ComImport, Guid("28F54685-06FD-11D2-B27A-00A0C9223196"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IKsControl
        {
            [PreserveSig] int KsProperty(ref KsProperty property, int length, IntPtr data, int dataLength, out int returned);
        }
    }
}
