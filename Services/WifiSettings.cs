using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security;
using System.Text;

namespace KillerShell.Services
{
    /// <summary>What the Wi-Fi page shows. On is null when there is no Wi-Fi adapter.</summary>
    internal sealed record WifiState(bool? On, IReadOnlyList<WifiNetwork> Networks);

    /// <param name="Signal">0 to 100.</param>
    /// <param name="Known">Windows has a profile for it, so it joins without asking for anything.</param>
    /// <param name="CanJoin">False for a kind of security, such as a company login, that only Windows' own settings can join.</param>
    internal sealed record WifiNetwork(string Name, byte[] Ssid, int Signal, bool Secured, bool Connected, bool Known, bool CanJoin, string Profile, WifiSecurity Security);

    internal enum WifiSecurity { Open, Wpa, Wpa2, Wpa3, Other }

    internal interface IWifiStore
    {
        WifiState Read();
        bool SetOn(bool on);
        /// <param name="password">Null for a known or open network.</param>
        bool Join(WifiNetwork network, string? password);
        bool Leave();
        bool Forget(WifiNetwork network);
    }

    /// <summary>The profile Windows is given for a network joined here: the same XML its own settings write.</summary>
    internal static class WifiProfile
    {
        internal static string Xml(WifiNetwork network, string? password)
        {
            string name = SecurityElement.Escape(network.Name);
            string hex = string.Concat(network.Ssid.Select(b => b.ToString("X2", System.Globalization.CultureInfo.InvariantCulture)));
            var (auth, encryption) = network.Security switch
            {
                WifiSecurity.Open => ("open", "none"),
                WifiSecurity.Wpa => ("WPAPSK", "TKIP"),   // first-generation WPA routers mostly speak only TKIP
                WifiSecurity.Wpa3 => ("WPA3SAE", "AES"),
                _ => ("WPA2PSK", "AES"),
            };
            var xml = new StringBuilder()
                .Append("<?xml version=\"1.0\"?><WLANProfile xmlns=\"http://www.microsoft.com/networking/WLAN/profile/v1\">")
                .Append("<name>").Append(name).Append("</name><SSIDConfig><SSID><hex>").Append(hex).Append("</hex><name>").Append(name).Append("</name></SSID></SSIDConfig>")
                .Append("<connectionType>ESS</connectionType><connectionMode>auto</connectionMode><MSM><security><authEncryption>")
                .Append("<authentication>").Append(auth).Append("</authentication><encryption>").Append(encryption).Append("</encryption><useOneX>false</useOneX></authEncryption>");
            if (network.Security != WifiSecurity.Open)
                xml.Append("<sharedKey><keyType>passPhrase</keyType><protected>false</protected><keyMaterial>")
                   .Append(SecurityElement.Escape(password ?? "")).Append("</keyMaterial></sharedKey>");
            return xml.Append("</security></MSM></WLANProfile>").ToString();
        }

        /// <summary>Windows' authentication number for a network, as the page groups them.</summary>
        internal static WifiSecurity Kind(int authentication, bool secured) => !secured ? WifiSecurity.Open : authentication switch
        {
            1 => WifiSecurity.Other,   // DOT11_AUTH_ALGO_80211_OPEN with a secured flag is old WEP, left to Windows
            4 => WifiSecurity.Wpa,     // WPA_PSK
            7 => WifiSecurity.Wpa2,    // RSNA_PSK
            9 => WifiSecurity.Wpa3,    // WPA3_SAE
            _ => WifiSecurity.Other,
        };
    }

    /// <summary>Windows' native Wi-Fi functions, for the first wireless adapter.</summary>
    internal sealed class WindowsWifi : IWifiStore
    {
        public WifiState Read()
        {
            bool? on = Radio() is { } radio ? (int)WinRt.Get(radio, "State")! == 1 : null;
            return With((handle, adapter) =>
            {
                if (on != true) return new WifiState(on, []);
                WlanScan(handle, ref adapter, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);   // the list fills in over the next seconds
                if (WlanGetAvailableNetworkList(handle, ref adapter, 0, IntPtr.Zero, out IntPtr list) != 0) return new WifiState(on, []);
                try
                {
                    int count = Marshal.ReadInt32(list);
                    var found = new List<WifiNetwork>();
                    for (int i = 0; i < count; i++)
                    {
                        var item = Marshal.PtrToStructure<Available>(list + 8 + i * Marshal.SizeOf<Available>());
                        var ssid = item.Ssid.Take((int)Math.Min(item.SsidLength, 32)).ToArray();
                        string name = Encoding.UTF8.GetString(ssid);
                        if (name.Length == 0) continue;   // hidden networks name themselves only once joined
                        var security = WifiProfile.Kind(item.Authentication, item.Secured);
                        var network = new WifiNetwork(name, ssid, (int)item.Signal, item.Secured, (item.Flags & 1) != 0, (item.Flags & 2) != 0,
                            security != WifiSecurity.Other || (item.Flags & 2) != 0, item.Profile, security);
                        // A network is listed once per profile and once more without one. Keep the best of each name.
                        int same = found.FindIndex(one => one.Name == name);
                        if (same < 0) found.Add(network);
                        else if (Rank(network) > Rank(found[same])) found[same] = network;
                    }
                    return new WifiState(on, [.. found.OrderByDescending(one => one.Connected).ThenByDescending(one => one.Signal)]);
                }
                finally { WlanFreeMemory(list); }
            }) ?? new WifiState(null, []);

            static int Rank(WifiNetwork one) => (one.Connected ? 4 : 0) + (one.Known ? 2 : 0);
        }

        public bool SetOn(bool on)
        {
            if (Radio() is not { } radio) return false;
            var radios = WinRt.Class("Windows.Devices.Radios.Radio");
            if ((int)WinRt.Wait(WinRt.Static(radios, "RequestAccessAsync")!)! != 1) return false;
            return (int)WinRt.Wait(WinRt.Call(radio, "SetStateAsync", WinRt.Enum(radio.GetType(), "SetStateAsync", 0, on ? 1 : 2))!)! == 1;
        }

        public bool Join(WifiNetwork network, string? password) => With((handle, adapter) =>
        {
            string profile = network.Profile;
            if (!network.Known)
            {
                if (!network.CanJoin) return false;
                if (WlanSetProfile(handle, ref adapter, 0, WifiProfile.Xml(network, password), null, true, IntPtr.Zero, out _) != 0) return false;
                profile = network.Name;
            }
            var how = new Connection { Mode = 0, Profile = profile, BssType = 1 };   // by profile, an access point
            if (WlanConnect(handle, ref adapter, ref how, IntPtr.Zero) == 0) return true;
            // A profile made just now for a join that never started isn't left behind looking like a known network.
            if (!network.Known) WlanDeleteProfile(handle, ref adapter, profile, IntPtr.Zero);
            return false;
        }) == true;

        public bool Leave() => With((handle, adapter) => WlanDisconnect(handle, ref adapter, IntPtr.Zero) == 0) == true;

        public bool Forget(WifiNetwork network) => With((handle, adapter) => WlanDeleteProfile(handle, ref adapter, network.Profile, IntPtr.Zero) == 0) == true;

        private static object? Radio()
        {
            var radios = WinRt.Class("Windows.Devices.Radios.Radio");
            return ((System.Collections.IEnumerable)WinRt.Wait(WinRt.Static(radios, "GetRadiosAsync")!)!).Cast<object>()
                .FirstOrDefault(radio => (int)WinRt.Get(radio, "Kind")! == 1);   // RadioKind.WiFi
        }

        /// <summary>Runs <paramref name="work"/> with the first wireless adapter. Null when there is none.</summary>
        private static T? With<T>(Func<IntPtr, Guid, T> work)
        {
            if (WlanOpenHandle(2, IntPtr.Zero, out _, out IntPtr handle) != 0) return default;
            try
            {
                if (WlanEnumInterfaces(handle, IntPtr.Zero, out IntPtr list) != 0) return default;
                try
                {
                    if (Marshal.ReadInt32(list) == 0) return default;
                    var adapter = Marshal.PtrToStructure<Guid>(list + 8);   // the first WLAN_INTERFACE_INFO starts with its GUID
                    return work(handle, adapter);
                }
                finally { WlanFreeMemory(list); }
            }
            finally { WlanCloseHandle(handle, IntPtr.Zero); }
        }

        // WLAN_AVAILABLE_NETWORK, as wlanapi.h lays it out.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Available
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)] public string Profile;
            public uint SsidLength;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)] public byte[] Ssid;
            public int BssType;
            public uint Bssids;
            public bool Connectable;
            public uint NotConnectableReason, PhyTypeCount;
            [MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)] public int[] PhyTypes;
            public bool MorePhyTypes;
            public uint Signal;
            public bool Secured;
            public int Authentication, Cipher;
            public uint Flags, Reserved;
        }

        // WLAN_CONNECTION_PARAMETERS.
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct Connection
        {
            public int Mode;
            public string Profile;
            public IntPtr Ssid, Bssids;
            public int BssType;
            public uint Flags;
        }

        [DllImport("wlanapi.dll")] private static extern int WlanOpenHandle(uint version, IntPtr reserved, out uint negotiated, out IntPtr handle);
        [DllImport("wlanapi.dll")] private static extern int WlanCloseHandle(IntPtr handle, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern int WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll")] private static extern int WlanScan(IntPtr handle, ref Guid adapter, IntPtr ssid, IntPtr ie, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern int WlanGetAvailableNetworkList(IntPtr handle, ref Guid adapter, uint flags, IntPtr reserved, out IntPtr list);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanSetProfile(IntPtr handle, ref Guid adapter, uint flags, string xml, string? security, bool overwrite, IntPtr reserved, out uint reason);
        [DllImport("wlanapi.dll", CharSet = CharSet.Unicode)] private static extern int WlanDeleteProfile(IntPtr handle, ref Guid adapter, string profile, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern int WlanConnect(IntPtr handle, ref Guid adapter, ref Connection parameters, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern int WlanDisconnect(IntPtr handle, ref Guid adapter, IntPtr reserved);
        [DllImport("wlanapi.dll")] private static extern void WlanFreeMemory(IntPtr memory);
    }
}
