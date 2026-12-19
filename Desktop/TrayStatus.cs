using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;
using Microsoft.Win32;

namespace KillerShell.Desktop
{
    /// <summary>The sound, network, Bluetooth and battery as they are now, read once for every bar.</summary>
    internal sealed class TrayStatus
    {
        private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
        private readonly ISound? _sound;
        private readonly ITrayBluetooth? _bluetooth;
        private readonly Timer? _look;

        internal SoundState Sound { get; private set; } = SoundState.None;
        internal NetworkState Network { get; private set; } = new(NetworkKind.None, false, "");
        internal BatteryState? Battery { get; private set; }

        /// <summary>Whether this PC has Bluetooth and it is on.</summary>
        internal bool Bluetooth { get; private set; }

        /// <summary>The paired devices, as last looked at. Null until then.</summary>
        internal IReadOnlyList<TrayDevice>? Paired { get; private set; }

        /// <summary>What sound can come out of, as last looked at. Null until then.</summary>
        internal SoundDevices? Outputs { get; private set; }

        /// <summary>The devices being connected, with null, and the ones that couldn't be, with false.</summary>
        internal Dictionary<string, bool?> Links { get; } = [];

        /// <summary>Raised on the bar's own thread.</summary>
        internal event Action? Changed;

        internal TrayStatus()
        {
            var sound = new Sound(sound => Take(() => Sound = sound));
            (_sound, _bluetooth) = (sound, new TrayBluetooth(sound));
            // Windows says when an address or the power changes. Whether the internet can be reached, and how much
            // battery is left, change without a word, so both are also looked at now and then.
            _look = new Timer(_ => Look(), null, 0, 15000);
            NetworkChange.NetworkAddressChanged += (_, _) => Soon();
            NetworkChange.NetworkAvailabilityChanged += (_, _) => Soon();
            SystemEvents.PowerModeChanged += (_, _) => Soon();
        }

        /// <summary>One that stays as it is given, for drawing a bar without the PC's own.</summary>
        internal TrayStatus(SoundState sound, NetworkState network, BatteryState? battery, bool bluetooth = false, ISound? device = null, ITrayBluetooth? paired = null)
            => (Sound, Network, Battery, Bluetooth, _sound, _bluetooth) = (sound, network, battery, bluetooth, device, paired);

        internal void SetVolume(int percent) => _sound?.Set(percent);

        internal void Mute(bool muted) => _sound?.Mute(muted);

        internal void LookAtOutputs() => _sound?.LookAtDevices(found => { if (!found.SameAs(Outputs)) Take(() => Outputs = found); });

        /// <summary>Moves the sound to another device.</summary>
        internal void Play(string output) => _sound?.Use(output, _ => LookAtOutputs());

        private int _lookingAtPaired;

        internal void LookAtPaired()
        {
            if (_bluetooth == null || Interlocked.Exchange(ref _lookingAtPaired, 1) == 1) return;
            _bluetooth.Look(found =>
            {
                Volatile.Write(ref _lookingAtPaired, 0);
                if (Paired?.SequenceEqual(found) != true) Take(() => Paired = found);
            });
        }

        internal void Connect(TrayDevice device) => Link(device, done => _bluetooth?.Connect(device, done));

        internal void Disconnect(TrayDevice device) => Link(device, done => _bluetooth?.Disconnect(device, done));

        internal void Play(TrayDevice device) => Link(device, done => _bluetooth?.Play(device, done));

        /// <summary>A card that opens again starts without the last one's failures.</summary>
        internal void ForgetFailures()
        {
            foreach (string id in Links.Where(link => link.Value == false).Select(link => link.Key).ToList()) Links.Remove(id);
        }

        /// <summary>A second click while the first is still at work does nothing.</summary>
        private void Link(TrayDevice device, Action<Action<bool>> link)
        {
            if (Links.TryGetValue(device.Id, out bool? state) && state == null) return;
            Links[device.Id] = null;
            Changed?.Invoke();
            link(done => Take(() =>
            {
                if (done) Links.Remove(device.Id);
                else Links[device.Id] = false;
                LookAtPaired();
            }));
        }

        private void Soon() => _look?.Change(500, 15000);   // changes come in bursts

        private int _looking;

        private void Look()
        {
            if (Interlocked.Exchange(ref _looking, 1) == 1) return;   // the last look is still waiting for Windows
            try
            {
                _sound?.Check();
                var network = ReadNetwork();
                var battery = GetSystemPowerStatus(out var power) ? BatteryState.From(power.Line, power.Flags, power.Percent, power.SecondsLeft) : null;
                bool bluetooth = ReadBluetooth();
                if (bluetooth && Paired == null) LookAtPaired();   // so the card has them the first time it opens
                if (Outputs == null) LookAtOutputs();
                if (network != Network || battery != Battery || bluetooth != Bluetooth) Take(() => (Network, Battery, Bluetooth) = (network, battery, bluetooth));
            }
            finally { Volatile.Write(ref _looking, 0); }
        }

        private void Take(Action change) => _dispatcher.BeginInvoke(new Action(() =>
        {
            change();
            Changed?.Invoke();
        }));

        /// <summary>The connection that leads off this PC, and Windows' own name for it and answer about the internet.</summary>
        private static NetworkState ReadNetwork()
        {
            try
            {
                var kind = NetworkInterface.GetAllNetworkInterfaces()
                    .Where(one => one.OperationalStatus == OperationalStatus.Up && one.NetworkInterfaceType != NetworkInterfaceType.Loopback
                        && one.GetIPProperties().GatewayAddresses.Count > 0)
                    .Select(one => one.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 ? NetworkKind.Wireless : NetworkKind.Wired)
                    .DefaultIfEmpty(NetworkKind.None).Min();   // a cable before Wi-Fi, as Windows does
                if (kind == NetworkKind.None) return new(kind, false, "");
                // This runs every 15 seconds and on every change, so each COM object goes back as soon as it is read
                // rather than piling up until the collector gets to it.
                dynamic networks = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")))!;
                object? list = null;
                try
                {
                    string name = "";
                    list = networks.GetNetworks(1);   // the connected ones
                    foreach (object one in (System.Collections.IEnumerable)list!)
                    {
                        try
                        {
                            dynamic network = one;
                            if (name.Length == 0 || (bool)network.IsConnectedToInternet) name = network.GetName();
                        }
                        finally { Release(one); }
                    }
                    return new(kind, (bool)networks.IsConnectedToInternet, name);
                }
                finally
                {
                    Release(list);
                    Release((object)networks);
                }
            }
            catch (Exception error) when (error is NetworkInformationException or COMException or InvalidCastException
                or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            { return new(NetworkKind.None, false, ""); }
        }

        private static void Release(object? com)
        {
            if (com != null && Marshal.IsComObject(com)) Marshal.ReleaseComObject(com);
        }

        private static bool ReadBluetooth()
        {
            try
            {
                int size = sizeof(int);
                IntPtr found = BluetoothFindFirstRadio(ref size, out IntPtr radio);
                if (found == IntPtr.Zero) return false;
                // Some drivers still list a radio that is switched off in Settings. One that is off takes no connections.
                bool on = BluetoothIsConnectable(radio);
                CloseHandle(radio);
                BluetoothFindRadioClose(found);
                return on;
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return false; }   // Windows Server can be without it
        }

        // The structure it is given holds nothing but its own size.
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("bthprops.cpl")] private static extern IntPtr BluetoothFindFirstRadio(ref int parameters, out IntPtr radio);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("bthprops.cpl")] private static extern bool BluetoothFindRadioClose(IntPtr found);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("bthprops.cpl")] private static extern bool BluetoothIsConnectable(IntPtr radio);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerStatus
        {
            internal byte Line, Flags, Percent, Saver;
            internal int SecondsLeft, SecondsWhenFull;
        }

        [DllImport("kernel32.dll")] [return: MarshalAs(UnmanagedType.Bool)] private static extern bool GetSystemPowerStatus(out PowerStatus status);
    }
}
