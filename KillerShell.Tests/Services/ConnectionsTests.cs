using System.Linq;
using System.Net;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

public sealed class ConnectionsTests
{
    [Fact]
    public void AHardwareAddressReadsInPairs()
    {
        Assert.Equal("00-1A-2B-3C-4D-5E", Connections.Pairs([0x00, 0x1A, 0x2B, 0x3C, 0x4D, 0x5E]));
        Assert.Equal("", Connections.Pairs([]));   // a VPN has none
    }

    /// <summary>Windows adds the number of the network card to a local IPv6 address, which isn't part of it.</summary>
    [Fact]
    public void AddressesAreSortedByKindWithoutTheCardsNumber()
    {
        IPAddress[] all = [IPAddress.Parse("fe80::1%12"), IPAddress.Parse("192.168.1.20"), IPAddress.Parse("10.0.0.4"), IPAddress.Parse("2001:db8::5")];
        Assert.Equal("192.168.1.20\n10.0.0.4", Connections.Of(all, six: false));
        Assert.Equal("fe80::1\n2001:db8::5", Connections.Of(all, six: true));
        Assert.Equal("", Connections.Of([], six: true));
    }

    [Fact]
    public void TheConnectionThatLeadsOutComesFirst()
    {
        Connection inside = new("a", "Between PCs", 0, "10.0.0.1", "", "", "", ""), home = new("b", "Home", 0, "192.168.1.20", "", "192.168.1.1", "", "");
        Assert.Equal(["Home", "Between PCs"], Connections.Sorted([inside, home]).Select(one => one.Name));
    }

    /// <summary>Reads this PC and changes nothing.</summary>
    [Fact]
    public void ThisPcsConnectionsAreRead()
        => Assert.All(Connections.Read(), one =>
        {
            Assert.NotEqual("", one.Id);
            Assert.NotEqual("", one.Name);
            Assert.DoesNotContain("127.0.0.1", one.V4);
        });
}
