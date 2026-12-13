using System;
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
        private readonly Sound? _sound;
        private readonly Timer? _look;

        internal SoundState Sound { get; private set; } = SoundState.None;
        internal NetworkState Network { get; private set; } = new(NetworkKind.None, false, "");
        internal BatteryState? Battery { get; private set; }

        /// <summary>Whether this PC has Bluetooth and it is on.</summary>
        internal bool Bluetooth { get; private set; }

        /// <summary>Raised on the bar's own thread.</summary>
        internal event Action? Changed;

        internal TrayStatus()
        {
            _sound = new Sound(sound => Take(() => Sound = sound));
            // Windows says when an address or the power changes. Whether the internet can be reached, and how much
            // battery is left, change without a word, so both are also looked at now and then.
            _look = new Timer(_ => Look(), null, 0, 15000);
            NetworkChange.NetworkAddressChanged += (_, _) => Soon();
            NetworkChange.NetworkAvailabilityChanged += (_, _) => Soon();
            SystemEvents.PowerModeChanged += (_, _) => Soon();
        }

        /// <summary>One that stays as it is given, for drawing a bar without the PC's own.</summary>
        internal TrayStatus(SoundState sound, NetworkState network, BatteryState? battery, bool bluetooth = false)
            => (Sound, Network, Battery, Bluetooth) = (sound, network, battery, bluetooth);

        internal void SetVolume(int percent) => _sound?.Set(percent);

        internal void Mute(bool muted) => _sound?.Mute(muted);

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
                dynamic networks = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DCB00C01-570F-4A9B-8D69-199FDBA5723B")))!;
                string name = "";
                foreach (dynamic network in networks.GetNetworks(1))   // the connected ones
                    if (name.Length == 0 || (bool)network.IsConnectedToInternet) name = network.GetName();
                return new(kind, (bool)networks.IsConnectedToInternet, name);
            }
            catch (Exception error) when (error is NetworkInformationException or COMException or InvalidCastException
                or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException)
            { return new(NetworkKind.None, false, ""); }
        }

        private static bool ReadBluetooth()
        {
            try
            {
                int size = sizeof(int);
                IntPtr found = BluetoothFindFirstRadio(ref size, out IntPtr radio);
                if (found == IntPtr.Zero) return false;
                CloseHandle(radio);
                BluetoothFindRadioClose(found);
                return true;
            }
            catch (Exception error) when (error is DllNotFoundException or EntryPointNotFoundException) { return false; }   // Windows Server can be without it
        }

        // The structure it is given holds nothing but its own size.
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("bthprops.cpl")] private static extern IntPtr BluetoothFindFirstRadio(ref int parameters, out IntPtr radio);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("bthprops.cpl")] private static extern bool BluetoothFindRadioClose(IntPtr found);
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
