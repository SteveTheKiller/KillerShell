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

    /// <summary>A switch for virtual machines isn't what someone looks for, except when the PC itself goes online through it.</summary>
    [Fact]
    public void AVirtualConnectionComesAfterTheRealOnes()
    {
        Connection machines = new("a", "vEthernet", 0, "172.20.0.1", "", "", "", "", Virtual: true), inside = new("b", "Between PCs", 0, "10.0.0.1", "", "", "", ""),
            home = new("c", "Home", 0, "192.168.1.20", "", "192.168.1.1", "", ""), vpn = new("d", "VPN", 0, "10.8.0.2", "", "10.8.0.1", "", "", Virtual: true);
        Assert.Equal(["Home", "VPN", "Between PCs", "vEthernet"], Connections.Sorted([machines, vpn, inside, home]).Select(one => one.Name));
        Assert.Equal(["VPN", "Between PCs"], Connections.Sorted([inside, vpn]).Select(one => one.Name));
    }

    private static readonly Ipv4Setup Automatic = new(7, true, "192.168.1.20", "255.255.255.0", "192.168.1.1", true, "192.168.1.1", "");

    [Theory]
    [InlineData("10.0.0.5", "255.255.255.0", "10.0.0.1", true)]
    [InlineData("10.0.0.5", "255.255.252.0", "", true)]          // no way out of the network
    [InlineData("10.0.5", "255.255.255.0", "", false)]           // .NET would read this as 10.0.0.5
    [InlineData("10.0.0.256", "255.255.255.0", "", false)]
    [InlineData("224.0.0.1", "255.255.255.0", "", false)]
    [InlineData("10.0.0.5", "255.0.255.0", "", false)]
    [InlineData("10.0.0.5", "0.0.0.0", "", false)]
    [InlineData("10.0.0.5; shutdown", "255.255.255.0", "", false)]
    [InlineData("10.0.0.5", "255.255.255.0", "fe80::1", false)]
    [InlineData("", "", "", false)]
    public void OnlyAWholeAddressCanBeSaved(string address, string mask, string gateway, bool valid)
        => Assert.Equal(valid, (Automatic with { Automatic = false, Address = address, Mask = mask, Gateway = gateway, AutomaticDns = false }).IsValid);

    [Fact]
    public void ATypedAddressNeedsTypedDnsServers()
        => Assert.False((Automatic with { Automatic = false, Address = "10.0.0.5" }).IsValid);

    [Fact]
    public void WhatTheNetworkHandedOutIsNotMadePermanent()
    {
        var now = Automatic with { MoreAddresses = "10.0.0.9 255.255.255.0", MoreDns = "8.8.8.8" };
        string script = (now with { Automatic = false, Address = "10.0.0.5", AutomaticDns = false, Dns1 = "1.1.1.1" }).Script(now);
        Assert.DoesNotContain("10.0.0.9", script);
        Assert.DoesNotContain("8.8.8.8", script);
    }

    [Fact]
    public void FurtherAddressesAndServersSurviveASave()
    {
        var now = Automatic with { Automatic = false, AutomaticDns = false, Dns1 = "9.9.9.9", MoreAddresses = "10.0.0.9 255.255.255.0", MoreDns = "8.8.8.8" };
        string script = (now with { Address = "10.0.0.5", Dns1 = "1.1.1.1" }).Script(now);
        Assert.Contains("add address 7 10.0.0.9 255.255.255.0;", script);
        Assert.Contains("add dnsservers 7 8.8.8.8 2 no;", script);
    }

    [Fact]
    public void OnlyWhatChangedIsAskedOfWindows()
    {
        Assert.Equal([], Steps(Automatic, Automatic));
        var manual = Automatic with { Automatic = false, Address = "10.0.0.5", Gateway = "" };
        Assert.Equal(["set address 7 static 10.0.0.5 255.255.255.0 none"], Steps(manual, Automatic));
        Assert.Equal(["set address 7 dhcp"], Steps(Automatic, manual));
        var servers = Automatic with { AutomaticDns = false, Dns1 = "9.9.9.9", Dns2 = "1.1.1.1" };
        Assert.Equal(["set dnsservers 7 static 9.9.9.9 primary no", "add dnsservers 7 1.1.1.1 2 no"], Steps(servers, Automatic));
        Assert.Equal(["set dnsservers 7 dhcp"], Steps(Automatic, servers));

        static string[] Steps(Ipv4Setup setup, Ipv4Setup now)
            => [.. System.Text.RegularExpressions.Regex.Matches(setup.Script(now), @"interface ipv4 ([^;]*);if\(\$LASTEXITCODE\)\{exit 1\}").Cast<System.Text.RegularExpressions.Match>().Select(step => step.Groups[1].Value)];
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
