using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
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

        private readonly TextBlock _none = Note("Str_Tray_Offline");
        private readonly StackPanel _all = new();
        private IReadOnlyList<Connection> _shown = [];
        private bool _watching, _editing;

        internal NetworkPage()
        {
            _none.Visibility = Visibility.Collapsed;
            var page = new StackPanel();
            page.Children.Add(_all);
            page.Children.Add(_none);
            var vpn = WindowsButton("Vpn", "Str_Pc_OpenWindows", "network-vpn");
            vpn.Content = "VPN";
            page.Children.Add(Buttons(vpn));
            Children.Add(page);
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
                var rows = new List<UIElement>();
                if (one.Speed > 0) rows.Add(Row("Str_Perf_Speed", Value(PerformanceMetricFormatter.LinkSpeed((ulong)one.Speed))));
                Add("IPv4", one.V4);
                Add("IPv6", one.V6);
                if (one.Gateway.Length > 0) rows.Add(Row("Str_Pc_Gateway", Value(one.Gateway)));
                Add("DNS", one.Dns);
                Add("MAC", one.Mac);
                if (one.Setup is { } setup) rows.Add(Editor(setup));
                _all.Children.Add(NamedSection(one.Name, [.. rows]));

                void Add(string name, string value)
                {
                    if (value.Length > 0) rows.Add(NamedRow(name, Value(value)));
                }
            }
        }

        /// <summary>The choices between automatic and manual, with the boxes to type in under the manual ones.</summary>
        private StackPanel Editor(Ipv4Setup now)
        {
            TextBox address = Address("Address", now.Address), mask = Address("Mask", now.Mask), gateway = Address("Gateway", now.Gateway),
                first = Address("Dns1", now.Dns1), second = Address("Dns2", now.Dns2);
            UIElement[] own = [Row("Str_Pc_IpAddress", address), Row("Str_Pc_SubnetMask", mask), Row("Str_Pc_Gateway", gateway)], ownDns = [NamedRow("DNS 1", first), NamedRow("DNS 2", second)];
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

            save = Action("SaveNetwork:" + now.Index, "Str_Card_Save", () =>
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
            });
            var rows = new StackPanel();
            rows.Children.Add(Row("Str_Pc_IpAssignment", ip));
            foreach (var row in own) rows.Children.Add(row);
            rows.Children.Add(Row("Str_Pc_DnsAssignment", dns));
            foreach (var row in ownDns) rows.Children.Add(row);
            rows.Children.Add(Buttons(save));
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
