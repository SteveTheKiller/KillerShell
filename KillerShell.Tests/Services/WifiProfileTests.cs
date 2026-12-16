using System.Linq;
using System.Text;
using System.Xml.Linq;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services;

/// <summary>The profile handed to Windows when a network is joined from the Wi-Fi page.</summary>
public sealed class WifiProfileTests
{
    private static readonly XNamespace Wlan = "http://www.microsoft.com/networking/WLAN/profile/v1";

    private static WifiNetwork Network(string name, WifiSecurity security)
        => new(name, Encoding.UTF8.GetBytes(name), 80, security != WifiSecurity.Open, false, false, true, "", security);

    [Fact]
    public void NamesAndPasswordsWithMarkupStayText()
    {
        var profile = XDocument.Parse(WifiProfile.Xml(Network("Tom & Jerry's <cafe>", WifiSecurity.Wpa2), "p<a>ss&\"word'"));
        Assert.Equal("Tom & Jerry's <cafe>", profile.Root!.Element(Wlan + "name")!.Value);
        Assert.Equal(string.Concat(System.Array.ConvertAll(Encoding.UTF8.GetBytes("Tom & Jerry's <cafe>"), b => b.ToString("X2"))),
            profile.Root.Descendants(Wlan + "hex").Single().Value);
        Assert.Equal("p<a>ss&\"word'", profile.Root.Descendants(Wlan + "keyMaterial").Single().Value);
        Assert.Equal("WPA2PSK", profile.Root.Descendants(Wlan + "authentication").Single().Value);
    }

    [Fact]
    public void AnOpenNetworkHasNoKey()
    {
        var profile = XDocument.Parse(WifiProfile.Xml(Network("Library", WifiSecurity.Open), null));
        Assert.Equal("open", profile.Root!.Descendants(Wlan + "authentication").Single().Value);
        Assert.Empty(profile.Root.Descendants(Wlan + "sharedKey"));
    }

    [Theory]
    [InlineData(7, true, "Wpa2")]
    [InlineData(9, true, "Wpa3")]
    [InlineData(4, true, "Wpa")]
    [InlineData(1, false, "Open")]
    [InlineData(1, true, "Other")]   // old WEP needs a key the profile can't carry
    [InlineData(4, false, "Open")]
    [InlineData(8, true, "Other")]   // a company login is left to Windows
    public void SecurityKinds(int authentication, bool secured, string kind) => Assert.Equal(kind, WifiProfile.Kind(authentication, secured).ToString());
}
