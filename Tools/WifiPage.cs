using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Wi-Fi on or off, and the networks in range: join one, typing its password once, leave it, or forget it.</summary>
    internal sealed class WifiPage : PcPage
    {
        /// <summary>Where the networks come from. Tests put their own here.</summary>
        internal static Func<IWifiStore> Store { get; set; } = () => new WindowsWifi();

        private readonly CheckBox _on;
        private readonly StackPanel _list = new();
        private readonly Border _card;
        private readonly PcRow _noAdapter = Line(0xE701, "Str_Pc_NoWifi"), _noNetworks = Line(0xE701, "Str_Pc_NoNetworks");
        private readonly DispatcherTimer _again = new() { Interval = TimeSpan.FromSeconds(10) };
        private IWifiStore? _store;
        private string? _asking;   // the network whose password box is open
        private PasswordBox? _typing;

        internal WifiPage()
        {
            _on = SwitchRow("WifiOn", "Str_Pc_Wifi", on => Change(store => store.SetOn(on)));
            _card = Card(_on, _list);
            _noAdapter.Visibility = _noNetworks.Visibility = Visibility.Collapsed;
            Children.Add(Stack(_card, _noNetworks, _noAdapter));
            // Networks come and go, so the list is read again while the page is in view.
            _again.Tick += (_, _) =>
            {
                (bool refresh, _asking) = OnTick(_asking, _typing?.IsKeyboardFocusWithin == true);
                if (refresh) Refresh();
            };
            IsVisibleChanged += (_, _) =>
            {
                if (IsVisible && !Closed) _again.Start();
                else { _again.Stop(); _asking = null; }   // a password box left open stays behind with the page
            };
        }

        /// <summary>What the timer does: refresh, unless a password is being typed. A password box the user walked away
        /// from closes, or the list would never be read again.</summary>
        internal static (bool Refresh, string? Asking) OnTick(string? asking, bool typing)
            => asking != null && typing ? (false, asking) : (true, null);

        /// <summary>Whether the page may take another place among its sections. Not while it asks for a password, because the
        /// box closes when the page is moved.</summary>
        internal static bool MayMove(string? asking, bool? on) => asking == null || on != true;

        internal override string Id => "wifi";
        internal override string NameKey => "Str_Pc_Wifi";
        internal override int Glyph => 0xE701;
        internal override string WindowsPage => "network-wifi";
        internal override bool AlwaysThere => false;

        internal override void Refresh() => Change(_ => true);

        internal override void Shutdown()
        {
            base.Shutdown();
            _again.Stop();
        }

        private void Change(Func<IWifiStore, bool> change) => Run(() => change(_store ??= Store()), () => _store!.Read(), Show);

        private bool Start(Func<IWifiStore, bool> change)
        {
            Change(change);
            return true;
        }

        private void Show(WifiState state)
        {
            if (MayMove(_asking, state.On)) Stands(present: state.On != null, inUse: state.Networks.Any(network => network.Connected));
            _noAdapter.Visibility = Shown(state.On == null);
            _card.Visibility = Shown(state.On != null);
            Put(_on, state.On == true);
            if (state.On == true && _typing?.IsKeyboardFocusWithin == true && _asking != null) return;   // so a password being typed isn't taken away

            _list.Children.Clear();
            if (state.On == true)
                foreach (var network in state.Networks) _list.Children.Add(RowFor(network));
            _noNetworks.Visibility = Shown(state.On == true && state.Networks.Count == 0);
        }

        private FrameworkElement RowFor(WifiNetwork network)
        {
            var buttons = new List<Button>();
            if (network.Connected) buttons.Add(Slow("Leave:" + network.Name, "Str_Pc_Disconnect", (0xE711, "disconnect"), () => Start(store => store.Leave())));
            else if (network.CanJoin) buttons.Add(Slow("Join:" + network.Name, "Str_Pc_Connect", 0xE71B, () =>
            {
                if (network.Known || !network.Secured) return Start(store => store.Join(network, null));
                _asking = network.Name;
                Refresh();
                return false;
            }));
            if (network.Known) buttons.Add(Slow("Forget:" + network.Name, "Str_Pc_Forget", 0xE74D, () => Start(store => store.Forget(network))));
            foreach (var button in buttons) AutomationProperties.SetHelpText(button, network.Name);   // many rows have the same button

            UIElement[] end = network.Connected ? [Standing(0xE73E, "OkBrush", "Str_Pc_Connected"), .. buttons] : [.. buttons];
            string signal = network.Signal + "%";
            var row = Called(new PcRow(Bars(network.Signal), "TextBrush", end) { Under = network.Secured ? signal + ", " + Loc("Str_Pc_Secured") : signal }, network.Name);
            return _asking == network.Name ? Stack(row, PasswordRow(network)) : row;
        }

        /// <summary>The password box for a network joined for the first time. The password goes to Windows and nowhere else.</summary>
        private PcRow PasswordRow(WifiNetwork network)
        {
            var password = _typing = new PasswordBox { Height = 26 };
            AutomationProperties.SetAutomationId(password, "WifiPassword");
            var join = Slow("WifiJoin", "Str_Pc_Connect", 0xE71B, () =>
            {
                string typed = password.Password;
                _asking = null;
                return Start(store => store.Join(network, typed));
            }, main: true);
            // Enter and Esc belong to the box here, not to the window's Close button.
            password.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Enter) { e.Handled = true; join.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); }
                else if (e.Key == Key.Escape) { e.Handled = true; _asking = null; Refresh(); }
            };
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => password.Focus()));
            return Set(0xE8D7, "Str_Pc_Password", With(password, join));
        }

        /// <summary>Segoe's Wi-Fi bars, one to four, for a signal out of 100.</summary>
        internal static int Bars(int signal) => signal switch
        {
            >= 75 => 0xE701,
            >= 50 => 0xE874,
            >= 25 => 0xE873,
            _ => 0xE872,
        };
    }
}
