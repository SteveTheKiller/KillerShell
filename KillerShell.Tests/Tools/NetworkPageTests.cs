using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class NetworkPageTests
{
    [Fact]
    public Task TheNetworkPageShowsEachConnection() => RuntimeComponentProcess.Run(nameof(NetworkPageScenario), 120000);
}

public static class NetworkPageScenario
{
    public static void Run()
    {
        IReadOnlyList<Connection> connections = [];
        NetworkPage.Source = () => connections;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("network");
        var page = window.Pane.Active!.PcSettings!.Page;
        ShellWindowFixture.PumpUntil(() => Says("Str_Tray_Offline"));
        Assert.Empty(Values());
        Views.Save((FrameworkElement)window.Content, "network-none");

        connections =
        [
            new("{1}", "Ethernet (Home)", 2_500_000_000, "192.168.1.20", "fe80::1\n2001:db8:85a3:8d3:1319:8a2e:370:7348", "192.168.1.1", "192.168.1.1\n9.9.9.9", "00-1A-2B-3C-4D-5E"),
            new("{2}", "Work VPN", 0, "10.8.0.6", "", "", "", ""),
        ];
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => Values().Count() == 7);
        Assert.Equal(["2.5 Gbps", "192.168.1.20", connections[0].V6, "192.168.1.1", connections[0].Dns, "00-1A-2B-3C-4D-5E", "10.8.0.6"], Values().Select(value => value.Text.Replace("\r", "")));
        Assert.Equal(["Speed", "IPv4", "IPv6", "Gateway", "DNS", "MAC", "IPv4"], Values().Select(value => UIElementAutomationPeer.CreatePeerForElement(value).GetName()));
        Assert.Contains(MenuBarTabBlendScenario.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == BidiText.Isolate("Ethernet (Home)"));
        Assert.False(Says("Str_Tray_Offline"));

        // An address can be selected and copied, and not typed over. One that hasn't changed keeps what was selected.
        var address = Values().ElementAt(1);
        Assert.True(address.IsReadOnly);
        address.Focus();
        address.SelectAll();
        page.Refresh();
        Views.Pump(400);
        Assert.Same(address, Values().ElementAt(1));
        Assert.Equal("192.168.1.20", address.SelectedText);
        address.Select(0, 0);

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Views.Save((FrameworkElement)window.Content, $"network-{locale}-{theme}".ToLowerInvariant());
        }
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        window.RelocalizeDynamicUi();
        window.Width = window.MinWidth;
        Views.Pump(400);
        Views.Save((FrameworkElement)window.Content, "network-narrow");

        IEnumerable<TextBox> Values() => MenuBarTabBlendScenario.Descendants<TextBox>(page).Where(value => value.IsVisible);
        bool Says(string key) => MenuBarTabBlendScenario.Descendants<TextBlock>(page).Any(text => text.IsVisible && text.Text == MainWindow.LocStatic(key));
    }
}
