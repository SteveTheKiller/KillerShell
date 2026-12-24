using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>A network connection that is up. A speed of zero is one Windows doesn't know, and where there are several
    /// addresses each has its own line.</summary>
    /// <param name="Virtual">No card or cable of this PC, as with a VPN or a switch for virtual machines.</param>
    internal sealed record Connection(string Id, string Name, long Speed, string V4, string V6, string Gateway, string Dns, string Mac, Ipv4Setup? Setup = null, bool Virtual = false);

    /// <summary>How a connection gets its IPv4 addresses. Index is the number Windows knows the connection by.</summary>
    internal sealed record Ipv4Setup(int Index, bool Automatic, string Address, string Mask, string Gateway, bool AutomaticDns, string Dns1, string Dns2)
    {
        /// <summary>Further addresses ("address mask") and DNS servers, one to a line. The page shows no boxes for
        /// them, and they are put back when it rewrites the first ones.</summary>
        internal string MoreAddresses { get; init; } = "";
        internal string MoreDns { get; init; } = "";

        /// <summary>Whether Windows could use this. An address has four parts here, though .NET takes fewer.</summary>
        internal bool IsValid => (Automatic || (IsAddress(Address) && IsMask(Mask) && (Gateway.Length == 0 || IsAddress(Gateway))))
            // The network hands out DNS servers with its address, so a typed address needs typed servers.
            && (AutomaticDns ? Automatic : IsAddress(Dns1) && (Dns2.Length == 0 || IsAddress(Dns2)));

        private static bool IsAddress(string text) => text.Split('.').Length == 4 && IPAddress.TryParse(text, out var address)
            && address.GetAddressBytes() is { Length: 4 } parts && parts[0] is > 0 and < 224 && address.ToString() == text;

        private static bool IsMask(string text)
        {
            if (text.Split('.').Length != 4 || !IPAddress.TryParse(text, out var address) || address.ToString() != text) return false;
            uint bits = address.GetAddressBytes().Aggregate(0u, (all, part) => all << 8 | part);
            return bits != 0 && (~bits & (~bits + 1)) == 0;   // ones, and then zeros
        }

        /// <summary>The change from how it is now, for Windows' own netsh. Every part is a number or a checked address.</summary>
        internal string Script(Ipv4Setup now)
        {
            var steps = new List<string>();
            if (Automatic) { if (!now.Automatic) steps.Add($"set address {Index} dhcp"); }   // netsh refuses what is so already
            else if ((now.Automatic, now.Address, now.Mask, now.Gateway) != (false, Address, Mask, Gateway))
            {
                steps.Add($"set address {Index} static {Address} {Mask} {(Gateway.Length == 0 ? "none" : Gateway)}");
                if (!now.Automatic)   // the network's own extras are not the user's to keep
                    foreach (var more in Each(now.MoreAddresses)) steps.Add($"add address {Index} {more}");
            }
            if (AutomaticDns) { if (!now.AutomaticDns) steps.Add($"set dnsservers {Index} dhcp"); }
            else if ((now.AutomaticDns, now.Dns1, now.Dns2) != (false, Dns1, Dns2))
            {
                steps.Add($"set dnsservers {Index} static {Dns1} primary no");
                if (Dns2.Length > 0) steps.Add($"add dnsservers {Index} {Dns2} 2 no");
                int place = Dns2.Length > 0 ? 3 : 2;
                if (!now.AutomaticDns)
                    foreach (var more in Each(now.MoreDns)) steps.Add($"add dnsservers {Index} {more} {place++} no");
            }
            return string.Join(";", steps.Select(step => $"&([Environment]::SystemDirectory+'\\netsh.exe') interface ipv4 {step};if($LASTEXITCODE){{exit 1}}"));
        }

        private static string[] Each(string lines) => lines.Split(['\n'], StringSplitOptions.RemoveEmptyEntries);

        internal static bool Save(Ipv4Setup setup, Ipv4Setup now) => setup.IsValid && (setup.Script(now) is not { Length: > 0 } script || AdminTask.Run(script));
    }

    /// <summary>The PC's network connections, as Windows has them now.</summary>
    internal static class Connections
    {
        internal static IReadOnlyList<Connection> Read()
        {
            var found = new List<Connection>();
            try
            {
                foreach (var card in NetworkInterface.GetAllNetworkInterfaces())
                    if (card.OperationalStatus == OperationalStatus.Up && card.NetworkInterfaceType != NetworkInterfaceType.Loopback && From(card) is { } one)
                        found.Add(one);
            }
            catch (NetworkInformationException) { /* Windows' network services are off, which is no connection */ }
            return Sorted(found);
        }

        private static Connection? From(NetworkInterface card)
        {
            try
            {
                var about = card.GetIPProperties();
                var addresses = about.UnicastAddresses.Select(one => one.Address).ToArray();
                var connection = new Connection(card.Id, card.Name, Math.Max(0, card.Speed), Of(addresses, six: false), Of(addresses, six: true),
                    Lines(about.GatewayAddresses.Select(one => one.Address)), Lines(about.DnsAddresses), Pairs(card.GetPhysicalAddress().GetAddressBytes()),
                    card.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wireless80211 ? SetupOf(card.Id, about) : null, IsVirtual(card.Id));
                return addresses.Length == 0 ? null : connection;   // part of another connection, or not in use
            }
            catch (NetworkInformationException) { return null; }   // unplugged while it was being read
        }

        private static Ipv4Setup? SetupOf(string id, IPInterfaceProperties about)
        {
            try
            {
                var ip = about.GetIPv4Properties();
                var address = about.UnicastAddresses.FirstOrDefault(one => one.Address.AddressFamily == AddressFamily.InterNetwork);
                string gateway = Of(about.GatewayAddresses.Select(one => one.Address), six: false).Split('\n')[0];
                string[] dns = Of(about.DnsAddresses, six: false).Split('\n');
                return new Ipv4Setup(ip.Index, ip.IsDhcpEnabled, address?.Address.ToString() ?? "", address?.IPv4Mask?.ToString() ?? "", gateway == "0.0.0.0" ? "" : gateway,
                    HasOwnDns(id) == false, dns[0], dns.Length > 1 ? dns[1] : "")
                {
                    MoreAddresses = string.Join("\n", about.UnicastAddresses.Where(one => one.Address.AddressFamily == AddressFamily.InterNetwork)
                        .Skip(1).Select(one => one.Address + " " + one.IPv4Mask)),
                    MoreDns = string.Join("\n", dns.Skip(2)),
                };
            }
            catch (NetworkInformationException) { return null; }   // IPv4 is off for this one
        }

        // Servers someone typed in are kept apart from the ones the network gave.
        private static bool HasOwnDns(string id)
        {
            try
            {
                using var key = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\Tcpip\Parameters\Interfaces\" + id);
                return key?.GetValue("NameServer") is string { Length: > 0 };
            }
            catch (Exception error) when (error is System.Security.SecurityException or UnauthorizedAccessException or System.IO.IOException) { return false; }
        }

        /// <summary>The ones that lead off this network first, as they are the ones the internet comes through, and the PC's own
        /// cards before virtual ones.</summary>
        internal static IReadOnlyList<Connection> Sorted(IEnumerable<Connection> all) => [.. all.OrderBy(one => one.Gateway.Length == 0).ThenBy(one => one.Virtual)];

        /// <summary>Windows knows which connections have hardware of their own: HardwareInterface, the first bit of the flags in MIB_IF_ROW2.</summary>
        private static bool IsVirtual(string id)
        {
            var row = new byte[1352];
            if (!Guid.TryParse(id, out var card) || ConvertInterfaceGuidToLuid(ref card, out ulong luid) != 0) return false;
            BitConverter.GetBytes(luid).CopyTo(row, 0);
            return GetIfEntry2(row) == 0 && (row[1152] & 1) == 0;
        }

        [DllImport("iphlpapi.dll")]
        private static extern int ConvertInterfaceGuidToLuid(ref Guid card, out ulong luid);

        [DllImport("iphlpapi.dll")]
        private static extern int GetIfEntry2([In, Out] byte[] row);

        internal static string Of(IEnumerable<IPAddress> all, bool six)
            => Lines(all.Where(one => one.AddressFamily == (six ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork)));

        private static string Lines(IEnumerable<IPAddress> all) => string.Join("\n", all.Select(Plain).Distinct());

        private static string Plain(IPAddress address) => address.ToString().Split('%')[0];

        internal static string Pairs(byte[] address) => BitConverter.ToString(address);
    }
}
