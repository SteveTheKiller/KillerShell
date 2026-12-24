using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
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
        private readonly StackPanel _list = new(), _onCard, _listCard, _noAdapter;
        private readonly DispatcherTimer _again = new() { Interval = TimeSpan.FromSeconds(10) };
        private IWifiStore? _store;
        private string? _asking;   // the network whose password box is open
        private PasswordBox? _typing;

        internal WifiPage()
        {
            _on = Check("WifiOn", "Str_Pc_Wifi", on => Change(store => store.SetOn(on)));
            _noAdapter = Section(null, Note("Str_Pc_NoWifi"));
            _listCard = Section("Str_Pc_Networks", _list);
            _onCard = Section(null, _on);
            var all = new StackPanel();
            all.Children.Add(_onCard);
            all.Children.Add(_noAdapter);
            all.Children.Add(_listCard);
            Children.Add(all);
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

        private void Show(WifiState state)
        {
            Stands(present: state.On != null, inUse: state.Networks.Any(network => network.Connected));
            _noAdapter.Visibility = Shown(state.On == null);
            _onCard.Visibility = Shown(state.On != null);
            Put(_on, state.On == true);
            _listCard.Visibility = Shown(state.On == true);
            if (_typing?.IsKeyboardFocusWithin == true && _asking != null) return;   // so a password being typed isn't taken away

            _list.Children.Clear();
            foreach (var network in state.Networks) _list.Children.Add(RowFor(network));
            if (state.Networks.Count == 0) _list.Children.Add(Note("Str_Pc_NoNetworks"));
        }

        private FrameworkElement RowFor(WifiNetwork network)
        {
            var buttons = new List<Button>();
            if (network.Connected) buttons.Add(Action("Leave:" + network.Name, "Str_Pc_Disconnect", () => Change(store => store.Leave())));
            else if (network.CanJoin) buttons.Add(Action("Join:" + network.Name, "Str_Pc_Connect", () =>
            {
                if (network.Known || !network.Secured) Change(store => store.Join(network, null));
                else { _asking = network.Name; Refresh(); }
            }));
            if (network.Known) buttons.Add(Action("Forget:" + network.Name, "Str_Pc_Forget", () => Change(store => store.Forget(network))));

            var side = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
            var signal = new TextBlock { Text = Bars(network.Signal), FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), FontSize = 14, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            signal.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetName(signal, network.Signal + "%");
            side.Children.Add(signal);
            if (network.Secured)
            {
                var locked = new TextBlock { Text = "", FontFamily = signal.FontFamily, FontSize = 12, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
                locked.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                AutomationProperties.SetName(locked, Loc("Str_Pc_Secured"));
                side.Children.Add(locked);
            }
            if (network.Connected)
            {
                var connected = Note("Str_Pc_Connected");
                connected.VerticalAlignment = VerticalAlignment.Center;
                side.Children.Add(connected);
            }
            foreach (var button in buttons) { button.Margin = new Thickness(8, 0, 0, 0); side.Children.Add(button); }
            var row = new StackPanel();
            row.Children.Add(NamedRow(network.Name, side));
            if (_asking == network.Name) row.Children.Add(PasswordRow(network));
            return row;
        }

        /// <summary>The password box for a network joined for the first time. The password goes to Windows and nowhere else.</summary>
        private FrameworkElement PasswordRow(WifiNetwork network)
        {
            var password = _typing = new PasswordBox { Height = 26, FontSize = 13, MinWidth = 200, VerticalContentAlignment = VerticalAlignment.Center };
            AutomationProperties.SetAutomationId(password, "WifiPassword");
            void Join()
            {
                string typed = password.Password;
                _asking = null;
                Change(store => store.Join(network, typed));
            }
            // Enter and Esc belong to the box here, not to the window's Close button.
            password.PreviewKeyDown += (_, e) =>
            {
                if (e.Key == System.Windows.Input.Key.Enter) { e.Handled = true; Join(); }
                else if (e.Key == System.Windows.Input.Key.Escape) { e.Handled = true; _asking = null; Refresh(); }
            };
            var join = Action("WifiJoin", "Str_Pc_Connect", Join);
            join.Margin = new Thickness(8, 0, 0, 0);
            var line = new DockPanel();
            DockPanel.SetDock(join, Dock.Right);
            line.Children.Add(join);
            line.Children.Add(password);
            var row = Row("Str_Pc_Password", line);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => password.Focus()));
            return row;
        }

        /// <summary>Segoe's Wi-Fi bars, one to four, for a signal out of 100.</summary>
        internal static string Bars(int signal) => signal switch
        {
            >= 75 => "",
            >= 50 => "",
            >= 25 => "",
            _ => "",
        };
    }
}
