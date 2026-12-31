using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerFamily.Controls;

namespace KillerShell.Desktop
{
    /// <summary>The bar's buttons beside the clock: Windows' hidden icons, the network, the sound, Bluetooth and the
    /// battery when there is one, and Windows' notifications. A right-click opens more (TrayMenus.cs).</summary>
    internal sealed class BarTray : StackPanel
    {
        private readonly TrayStatus _status;
        private readonly Button _hidden, _network, _bluetooth, _sound, _battery, _notifications;
        private BarShape _shape = null!;

        /// <summary>The Windows taskbar was brought out, and on a shared edge it is over the bar.</summary>
        internal event Action? Covered;

        internal BarTray(TrayStatus status)
        {
            _status = status;
            _hidden = Add("BarHiddenIcons", 0xE70E);
            ((CutIcon)_hidden.Content).Arrows = true;
            _network = Add("BarNetwork", 0);
            _bluetooth = Add("BarBluetooth", 0xE702);
            _sound = Add("BarSound", 0);
            _battery = Add("BarBattery", 0);
            _notifications = Add("BarNotifications", 0xEA8F);
            _hidden.Click += (_, _) => HiddenIcons.Show(closed: () => Dispatcher.BeginInvoke(new Action(() => Covered?.Invoke())));
            void Open(Button button, Func<BarCard, ContextMenu> card) => BarCard.Open(button, _shape, card, _shape.AtEnd(BarPart.Tray));
            _network.Click += (_, _) => Open(_network, NetworkCard);
            _bluetooth.Click += (_, _) => Open(_bluetooth, BluetoothCard);
            _sound.Click += (_, _) => Open(_sound, SoundCard);
            _battery.Click += (_, _) => Open(_battery, BatteryCard);
            BarCard.OnRightClick(_hidden, () => Open(_hidden, TrayMenus.HiddenIcons));
            BarCard.OnRightClick(_network, () => Open(_network, opened => TrayMenus.Network(opened, _status)));
            BarCard.OnRightClick(_bluetooth, () => Open(_bluetooth, TrayMenus.Bluetooth));
            BarCard.OnRightClick(_sound, () => Open(_sound, opened => TrayMenus.Sound(opened, _status)));
            BarCard.OnRightClick(_battery, () => Open(_battery, opened => TrayMenus.Battery(opened, _status)));
            BarCard.OnRightClick(_notifications, () => Open(_notifications, TrayMenus.Notifications));
            // Windows 11 gave notifications a key of their own. Before it, they share a panel with the quick settings.
            _notifications.Click += (_, _) => DesktopNative.PressWindowsKey(DesktopNative.IsWindows11 ? (ushort)0x4E : (ushort)0x41);
            _sound.MouseWheel += (_, e) => Turn(e);
            Loaded += (_, _) => { _status.Changed += Refresh; Refresh(); };
            Unloaded += (_, _) => _status.Changed -= Refresh;
        }

        internal BarShape Shape
        {
            set
            {
                _shape = value;
                Orientation = value.Upright ? Orientation.Vertical : Orientation.Horizontal;
                HorizontalAlignment = value.Upright ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
                foreach (Button button in Children)
                {
                    // As large as the programs' icons up to 24, and 20 fits the thinnest bar. The font size is for 98SE.
                    var icon = (Controls.Sign)button.Content;
                    icon.Size = Math.Max(CutIcon.Smallest, Math.Min(24, value.IconSize));
                    TextElement.SetFontSize(icon, value.Size >= 48 ? 16 : 14);
                    button.Padding = value.Upright ? new Thickness(0, 6, 0, 6) : new Thickness(6, 0, 6, 0);
                    button.MinWidth = value.Upright ? 0 : 28;
                    button.MinHeight = value.Upright ? 28 : 0;
                }
            }
        }

        /// <summary>Also after the language changes, which the words don't follow by themselves.</summary>
        internal void Refresh()
        {
            Say(_hidden, Text("Str_Tray_HiddenIcons"));
            Say(_notifications, Text("Str_Tray_Notifications"));
            Say(_network, Join(_status.Network.Name, TrayLook.Words(_status.Network, Text)), TrayLook.Glyph(_status.Network));
            Say(_sound, Join(_status.Sound.Device, TrayLook.Words(_status.Sound, Text)), TrayLook.Glyph(_status.Sound));
            Say(_bluetooth, "Bluetooth");
            _bluetooth.Visibility = _status.Bluetooth ? Visibility.Visible : Visibility.Collapsed;
            var battery = _status.Battery;
            _battery.Visibility = battery == null ? Visibility.Collapsed : Visibility.Visible;
            if (battery == null) return;
            Say(_battery, Join(TrayLook.Words(battery, Text), TrayLook.Detail(battery, Text)), TrayLook.Glyph(battery));
            _battery.Tag = battery.Low ? "attention" : null;
        }

        private Button Add(string id, int glyph)
        {
            var button = new Button
            {
                Content = new Controls.Sign(glyph, 14),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            button.SetResourceReference(StyleProperty, "BarButton");
            AutomationProperties.SetAutomationId(button, id);
            Children.Add(button);
            return button;
        }

        private static void Say(Button button, string words, int glyph = 0)
        {
            button.ToolTip = words;
            AutomationProperties.SetName(button, words.Replace("\n", ", "));
            if (glyph != 0) ((Controls.Sign)button.Content).Show(glyph);
        }

        private static string Symbol(int glyph) => TrayMenus.Symbol(glyph);

        private static string Join(params string[] lines) => string.Join("\n", lines.Where(line => line.Length > 0));

        private static string Text(string key) => Shell.MainWindow.LocStatic(key);

        private void Turn(MouseWheelEventArgs e)
        {
            if (_status.Sound.Device.Length > 0) _status.SetVolume(TrayLook.Step(_status.Sound.Percent, e.Delta > 0 ? 2 : -2));
            e.Handled = true;
        }

        private ContextMenu NetworkCard(BarCard opened)
            => Card(_status.Network.Name.Length > 0 ? _status.Network.Name : TrayLook.Words(_status.Network, Text),
                _status.Network.Name.Length > 0 ? TrayLook.Words(_status.Network, Text) : null,
                [QuickSettings(opened), OurSettings(opened, 0xE713, "Str_Tray_NetworkSettings", "network")]);

        private ContextMenu BatteryCard(BarCard opened)
        {
            if (_status.Battery is not { } battery) return Card(Text("Str_Tray_PowerSettings"), null, [QuickSettings(opened)]);
            return Card(TrayLook.Words(battery, Text), TrayLook.Detail(battery, Text),
                [QuickSettings(opened), OurSettings(opened, 0xE83F, "Str_Tray_PowerSettings", "power") with { Drawing = KillerFamily.Controls.IconDrawing.Plug }]);
        }

        private ContextMenu BluetoothCard(BarCard opened)
        {
            var card = Card("Bluetooth", null, [QuickSettings(opened), TrayMenus.AddDevice(opened), TrayMenus.BluetoothSettings(opened)]);
            TrayRows.Paired(card, _status, at: 1);
            return card;
        }

        private static CardTile OurSettings(BarCard opened, int glyph, string caption, string page) => TrayMenus.Ours(opened, glyph, caption, page);

        /// <summary>A slider that follows the volume while the card is open. Up, Down and the wheel move it too.</summary>
        private ContextMenu SoundCard(BarCard opened)
        {
            var settings = OurSettings(opened, 0xE713, "Str_Tray_SoundSettings", "sound");
            if (_status.Sound.Device.Length == 0) return Card(Text("Str_Tray_NoDevice"), null, [QuickSettings(opened), settings]);

            var mute = new CardTile(Symbol(0xE74F), Text("Str_Tray_Mute"), null, () => _status.Mute(!_status.Sound.Muted))
            { Checked = _status.Sound.Muted, KeepsOpen = true };
            var slider = new Slider { Maximum = 100, SmallChange = 2, LargeChange = 10, Margin = new Thickness(8, 0, 8, 0) };
            slider.SetResourceReference(StyleProperty, "ThinSlider");
            var number = new TextBlock { Width = 28, TextAlignment = TextAlignment.Right, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            number.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            DockPanel.SetDock(number, Dock.Right);
            var row = new DockPanel();
            row.Children.Add(number);
            row.Children.Add(slider);

            var card = Card(_status.Sound.Device, null, [mute, settings], row);
            TrayRows.Outputs(card, _status, at: 2);
            string device = _status.Sound.Device;
            bool showing = false;
            void Follow()
            {
                showing = true;
                slider.Value = _status.Sound.Percent;
                number.Text = _status.Sound.Percent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                AutomationProperties.SetName(slider, TrayLook.Words(_status.Sound, Text));
                showing = false;
                if (device != _status.Sound.Device && _status.Sound.Device.Length > 0) TrayMenus.Rename(card, device = _status.Sound.Device);
                foreach (var tile in Inside<Button>(card).Where(tile => AutomationProperties.GetName(tile) == mute.Caption))
                    CardBuilder.ShowTileState(tile, _status.Sound.Muted);
            }
            slider.ValueChanged += (_, _) => { if (!showing) _status.SetVolume((int)Math.Round(slider.Value)); };
            card.PreviewMouseWheel += (_, e) => Turn(e);
            card.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down) || TrayRows.Has(e.OriginalSource)) return;   // the list of devices has those keys itself
                _status.SetVolume(TrayLook.Step(_status.Sound.Percent, e.Key == Key.Up ? 2 : -2));
                e.Handled = true;
            };
            _status.Changed += Follow;
            card.Closed += (_, _) => _status.Changed -= Follow;
            Follow();
            return card;
        }

        private static ContextMenu Card(string title, string? detail, CardTile[] tiles, UIElement? row = null) => TrayMenus.Card(title, detail, row, tiles);

        private static CardTile QuickSettings(BarCard opened)
            => new(Symbol(0xE9E9), Text("Str_Tray_QuickSettings"), null, () => { opened.HandOn(); DesktopNative.PressWindowsKey(0x41); });   // Win+A

        private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
            {
                var child = VisualTreeHelper.GetChild(from, i);
                if (child is T found) yield return found;
                foreach (var deeper in Inside<T>(child)) yield return deeper;
            }
        }
    }
}
