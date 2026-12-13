using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace KillerShell.Services
{
    /// <summary>A network connection that is up. A speed of zero is one Windows doesn't know, and where there are several
    /// addresses each has its own line.</summary>
    internal sealed record Connection(string Id, string Name, long Speed, string V4, string V6, string Gateway, string Dns, string Mac);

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
                    Lines(about.GatewayAddresses.Select(one => one.Address)), Lines(about.DnsAddresses), Pairs(card.GetPhysicalAddress().GetAddressBytes()));
                return addresses.Length == 0 ? null : connection;   // part of another connection, or not in use
            }
            catch (NetworkInformationException) { return null; }   // unplugged while it was being read
        }

        /// <summary>The ones that lead off this network first, as they are the ones the internet comes through.</summary>
        internal static IReadOnlyList<Connection> Sorted(IEnumerable<Connection> all) => [.. all.OrderBy(one => one.Gateway.Length == 0)];

        internal static string Of(IEnumerable<IPAddress> all, bool six)
            => Lines(all.Where(one => one.AddressFamily == (six ? AddressFamily.InterNetworkV6 : AddressFamily.InterNetwork)));

        private static string Lines(IEnumerable<IPAddress> all) => string.Join("\n", all.Select(Plain).Distinct());

        private static string Plain(IPAddress address) => address.ToString().Split('%')[0];

        internal static string Pairs(byte[] address) => BitConverter.ToString(address);
    }
}
