using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerFamily.Controls;

namespace KillerShell.Desktop
{
    /// <summary>The bar's buttons beside the clock: Windows' hidden icons, the network, the sound, the battery when
    /// there is one, and Windows' notifications.</summary>
    internal sealed class BarTray : StackPanel
    {
        private readonly TrayStatus _status;
        private readonly Button _hidden, _network, _sound, _battery, _notifications;
        private BarShape _shape = null!;

        /// <summary>The Windows taskbar was brought out, and on a shared edge it is over the bar.</summary>
        internal event Action? Covered;

        internal BarTray(TrayStatus status)
        {
            _status = status;
            _hidden = Add("BarHiddenIcons", 0xE70E);
            _network = Add("BarNetwork", 0);
            _sound = Add("BarSound", 0);
            _battery = Add("BarBattery", 0);
            _notifications = Add("BarNotifications", 0xEA8F);
            _hidden.Click += (_, _) => HiddenIcons.Show(closed: () => Dispatcher.BeginInvoke(new Action(() => Covered?.Invoke())));
            _network.Click += (_, _) => BarCard.Open(_network, _shape, NetworkCard, atEnd: true);
            _sound.Click += (_, _) => BarCard.Open(_sound, _shape, SoundCard, atEnd: true);
            _battery.Click += (_, _) => BarCard.Open(_battery, _shape, BatteryCard, atEnd: true);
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
                    ((TextBlock)button.Content).FontSize = value.Size >= 48 ? 16 : 14;
                    button.Width = value.Upright ? double.NaN : 28;
                    button.Height = value.Upright ? 28 : double.NaN;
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
                Content = new TextBlock { FontFamily = new FontFamily("Segoe MDL2 Assets"), Text = Symbol(glyph), FlowDirection = FlowDirection.LeftToRight },
                Padding = new Thickness(0),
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
            if (glyph != 0) ((TextBlock)button.Content).Text = Symbol(glyph);
        }

        private static string Symbol(int glyph) => glyph == 0 ? "" : char.ConvertFromUtf32(glyph);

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
                [QuickSettings(opened), Settings(opened, 0xE713, "Str_Tray_NetworkSettings", "network-status")]);

        private ContextMenu BatteryCard(BarCard opened)
        {
            if (_status.Battery is not { } battery) return Card(Text("Str_Tray_PowerSettings"), null, [QuickSettings(opened)]);
            return Card(TrayLook.Words(battery, Text), TrayLook.Detail(battery, Text),
                [QuickSettings(opened), OurSettings(opened, 0xE7E8, "Str_Tray_PowerSettings", "power")]);
        }

        /// <summary>Opens a page of KillerShell's own PC Settings tab.</summary>
        private static CardTile OurSettings(BarCard opened, int glyph, string caption, string page)
            => new(Symbol(glyph), Text(caption), null, () =>
            {
                opened.HandOn();
                BarMenu.Start("--new-window " + Shell.MainWindow.PcSettingsFlag + ":" + page);
            });

        /// <summary>A slider that follows the volume while the card is open. Up, Down and the wheel move it too.</summary>
        private ContextMenu SoundCard(BarCard opened)
        {
            var settings = Settings(opened, 0xE713, "Str_Tray_SoundSettings", "sound");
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
            bool showing = false;
            void Follow()
            {
                showing = true;
                slider.Value = _status.Sound.Percent;
                number.Text = _status.Sound.Percent.ToString(System.Globalization.CultureInfo.InvariantCulture);
                AutomationProperties.SetName(slider, TrayLook.Words(_status.Sound, Text));
                showing = false;
                foreach (var tile in Inside<Button>(card).Where(tile => AutomationProperties.GetName(tile) == mute.Caption))
                    CardBuilder.ShowTileState(tile, _status.Sound.Muted);
            }
            slider.ValueChanged += (_, _) => { if (!showing) _status.SetVolume((int)Math.Round(slider.Value)); };
            card.PreviewMouseWheel += (_, e) => Turn(e);
            card.PreviewKeyDown += (_, e) =>
            {
                if (e.Key is not (Key.Up or Key.Down)) return;
                _status.SetVolume(TrayLook.Step(_status.Sound.Percent, e.Key == Key.Up ? 2 : -2));
                e.Handled = true;
            };
            _status.Changed += Follow;
            card.Closed += (_, _) => _status.Changed -= Follow;
            Follow();
            return card;
        }

        private static ContextMenu Card(string title, string? detail, CardTile[] tiles, UIElement? row = null)
        {
            var card = CardBuilder.Menu();
            card.Items.Add(CardBuilder.Header(title, detail));
            if (row != null) card.Items.Add(CardBuilder.Slot(row, new Thickness(0, 6, 0, 6)));
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Tray", [tiles]), new Thickness(0)));
            return card;
        }

        private static CardTile QuickSettings(BarCard opened)
            => new(Symbol(0xE9E9), Text("Str_Tray_QuickSettings"), null, () => { opened.HandOn(); DesktopNative.PressWindowsKey(0x41); });   // Win+A

        private static CardTile Settings(BarCard opened, int glyph, string caption, string page)
            => new(Symbol(glyph), Text(caption), null, () =>
            {
                opened.HandOn();
                try { using var started = Process.Start(new ProcessStartInfo("ms-settings:" + page) { UseShellExecute = true, ErrorDialog = false }); }
                catch (Exception error) when (error is Win32Exception or InvalidOperationException) { /* the Settings app is turned off by policy */ }
            });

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
