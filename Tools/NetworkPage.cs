using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.NetworkInformation;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Each network connection and its addresses, which are for reading and copying only.</summary>
    internal sealed class NetworkPage : PcPage
    {
        /// <summary>Where the connections come from. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<Connection>> Source { get; set; } = Connections.Read;

        private readonly TextBlock _none = Note("Str_Tray_Offline");
        private readonly StackPanel _all = new();
        private IReadOnlyList<Connection> _shown = [];
        private bool _watching;

        internal NetworkPage()
        {
            _none.Visibility = Visibility.Collapsed;
            Children.Add(_all);
            Children.Add(_none);
            IsVisibleChanged += (_, _) => Watch(IsVisible && !Closed);
        }

        internal override string Id => "network";
        internal override string NameKey => "Str_Perf_Network";
        internal override int Glyph => 0xE968;
        internal override string WindowsPage => "network-status";

        internal override void Refresh() => Run(() => true, () => Source(), Show);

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
            _none.Visibility = Shown(connections.Count == 0);
            if (connections.SequenceEqual(_shown)) return;   // so an address being copied stays selected
            _shown = connections;
            _all.Children.Clear();
            foreach (var one in connections)
            {
                var name = NamedHeading(one.Name);
                if (_all.Children.Count == 0) name.Margin = new Thickness(0, 0, 0, 4);
                _all.Children.Add(name);
                if (one.Speed > 0) _all.Children.Add(Row("Str_Perf_Speed", Value(PerformanceMetricFormatter.LinkSpeed((ulong)one.Speed))));
                Add("IPv4", one.V4);
                Add("IPv6", one.V6);
                if (one.Gateway.Length > 0) _all.Children.Add(Row("Str_Pc_Gateway", Value(one.Gateway)));
                Add("DNS", one.Dns);
                Add("MAC", one.Mac);
            }
        }

        private void Add(string name, string value)
        {
            if (value.Length > 0) _all.Children.Add(NamedRow(name, Value(value)));
        }
    }
}
