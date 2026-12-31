using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Each network connection, its addresses to read and copy, and whether it gets them by itself or uses ones typed in here.</summary>
    internal sealed class NetworkPage : PcPage
    {
        /// <summary>Where the connections come from, and what saves one's addresses. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<Connection>> Source { get; set; } = Connections.Read;
        internal static Func<Ipv4Setup, Ipv4Setup, bool> Save { get; set; } = Ipv4Setup.Save;

        private readonly PcRow _none = Line(0xE774, "Str_Tray_Offline");
        private readonly StackPanel _all = new();
        private IReadOnlyList<Connection> _shown = [];
        private bool _watching, _editing;

        internal NetworkPage()
        {
            _none.Visibility = Visibility.Collapsed;
            var vpn = WindowsButton("Vpn", "Str_Pc_OpenWindows", 0xE705, "network-vpn");
            var word = (TextBlock)((Panel)vpn.Content).Children[1];
            word.Text = "VPN";
            AutomationProperties.SetName(vpn, word.Text);
            Children.Add(Stack(_all, _none, Card(Buttons(vpn))));
            IsVisibleChanged += (_, _) =>
            {
                Watch(IsVisible && !Closed);
                if (IsVisible || !_editing) return;
                _editing = false;   // what was typed and not saved doesn't wait for the next visit
                _shown = [];
            };
        }

        internal override string Id => "network";
        internal override string NameKey => "Str_Pc_Addresses";
        internal override int Glyph => 0xE968;
        internal override string WindowsPage => "network-status";

        internal override void Refresh() => Run(() => true, () => Connections.Sorted(Source()), Show);

        internal override void Shutdown()
        {
            base.Shutdown();
            Watch(false);
        }

        private void Watch(bool on)
        {
            if (_watching == on) return;
            _watching = on;
            if (on) NetworkChange.NetworkAddressChanged += Changed;
            else NetworkChange.NetworkAddressChanged -= Changed;
        }

        private void Changed(object? sender, EventArgs e) => Dispatcher.BeginInvoke(new Action(() => { if (!Closed) Refresh(); }));

        private void Show(IReadOnlyList<Connection> connections)
        {
            if (_editing) return;   // so an address being typed isn't taken away
            _none.Visibility = Shown(connections.Count == 0);
            if (connections.SequenceEqual(_shown)) return;   // so an address being copied stays selected
            _shown = connections;
            _all.Children.Clear();
            foreach (var one in connections)
            {
                Controls.IconCode glyph = one.Virtual ? (0xE8CE, "network-card") : 0xE839;
                // A connection with a gateway leads somewhere, so it is one the PC uses.
                var rows = new List<UIElement> { Called(one.Gateway.Length > 0 ? new PcRow(glyph, "TextBrush", Standing(0xE73E, "OkBrush", "Str_Pc_Connected")) : new PcRow(glyph), one.Name) };
                if (one.Speed > 0) rows.Add(Fact(0, "Str_Perf_Speed", Value(PerformanceMetricFormatter.LinkSpeed((ulong)one.Speed))));
                Add("IPv4", one.V4);
                Add("IPv6", one.V6);
                if (one.Gateway.Length > 0) rows.Add(Fact(0, "Str_Pc_Gateway", Value(one.Gateway)));
                Add("DNS", one.Dns);
                Add("MAC", one.Mac);
                if (one.Setup is { } setup) rows.Add(Editor(setup));
                _all.Children.Add(Card([.. rows]));

                void Add(string name, string value)
                {
                    if (value.Length > 0) rows.Add(FactFor(0, name, Value(value)));
                }
            }
        }

        /// <summary>The choices between automatic and manual, with the boxes to type in under the manual ones.</summary>
        private StackPanel Editor(Ipv4Setup now)
        {
            TextBox address = Address("Address", now.Address), mask = Address("Mask", now.Mask), gateway = Address("Gateway", now.Gateway),
                first = Address("Dns1", now.Dns1), second = Address("Dns2", now.Dns2);
            UIElement[] own = [Set(0, "Str_Pc_IpAddress", address), Set(0, "Str_Pc_SubnetMask", mask), Set(0, "Str_Pc_Gateway", gateway)], ownDns = [SetFor(0, "DNS 1", first), SetFor(0, "DNS 2", second)];
            ComboBox ip = null!, dns = null!;
            Button save = null!;
            ip = Box<bool>("IpAssignment:" + now.Index, _ =>
            {
                if (!Chosen(ip) && Chosen(dns)) dns.SelectedIndex = 1;   // a typed address brings no DNS servers with it
                Edited();
            });
            dns = Box<bool>("DnsAssignment:" + now.Index, _ => Edited());
            foreach (var (box, automatic) in new[] { (ip, now.Automatic), (dns, now.AutomaticDns) })
                Quietly(() => Fill(box, [(Loc("Str_Pc_Automatic"), true), (Loc("Str_Pc_Manual"), false)], automatic));

            save = Slow("SaveNetwork:" + now.Index, "Str_Card_Save", 0xE74E, () =>
            {
                var setup = Typed();
                bool done = false;
                // Compared with the connection as it is now: a save that only half worked has already changed it.
                Run(() => done = Save(setup, Source().Select(c => c.Setup).FirstOrDefault(c => c?.Index == now.Index) ?? now), () => Source(), connections =>
                {
                    if (!done) return;   // what was typed stays, to be put right or tried again
                    _editing = false;
                    _shown = [];
                    Show(connections);
                });
                return true;
            }, main: true);
            var rows = Stack([Set(0xE70F, "Str_Pc_IpAssignment", ip), .. own, Set(0xE70F, "Str_Pc_DnsAssignment", dns), .. ownDns, Buttons(save)]);
            foreach (var field in new[] { address, mask, gateway, first, second }) field.TextChanged += (_, _) => Edited();
            Arrange();
            return rows;

            bool Chosen(ComboBox box) => (box.SelectedItem as ComboBoxItem)?.Tag is true;

            Ipv4Setup Typed() => now with
            {
                Automatic = Chosen(ip), Address = address.Text.Trim(), Mask = mask.Text.Trim(), Gateway = gateway.Text.Trim(),
                AutomaticDns = Chosen(dns), Dns1 = first.Text.Trim(), Dns2 = second.Text.Trim(),
            };

            void Edited()
            {
                _editing = true;
                Arrange();
            }

            void Arrange()
            {
                foreach (var row in own) row.Visibility = Shown(!Chosen(ip));
                foreach (var row in ownDns) row.Visibility = Shown(!Chosen(dns));
                var setup = Typed();
                save.IsEnabled = setup.IsValid && setup.Script(now).Length > 0;
            }

            TextBox Address(string id, string text)
            {
                var field = Field(id + ":" + now.Index);
                field.Text = text;
                field.FlowDirection = FlowDirection.LeftToRight;
                return field;
            }
        }
    }
}
