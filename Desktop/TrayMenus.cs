using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The cards a right-click opens on the clock and the buttons beside it. A page of PC Settings where
    /// KillerShell has one, and Windows' own for the rest.</summary>
    internal static class TrayMenus
    {
        internal static ContextMenu HiddenIcons(BarCard opened)
            => Card(Text("Str_Tray_HiddenIcons"), null, Windows(opened, 0xE713, "Str_Tray_ChooseIcons", "ms-settings:taskbar"));

        internal static ContextMenu Network(BarCard opened, TrayStatus status)
        {
            string state = TrayLook.Words(status.Network, Text), name = status.Network.Name;
            return Card(name.Length > 0 ? name : state, name.Length > 0 ? state : null,
                Ours(opened, 0xE713, "Str_Tray_NetworkSettings", "network"),
                Windows(opened, 0xE839, "Str_Tray_Adapters", "control.exe", "ncpa.cpl"));
        }

        internal static ContextMenu Bluetooth(BarCard opened)
            => Card("Bluetooth", null,
                AddDevice(opened),
                Windows(opened, 0xE724, "Str_Tray_SendFile", "fsquirt.exe", "-send"),
                Windows(opened, 0xE896, "Str_Tray_ReceiveFile", "fsquirt.exe", "-receive"),
                BluetoothSettings(opened));

        internal static CardTile AddDevice(BarCard opened) => Windows(opened, 0xE710, "Str_Tray_AddDevice", "DevicePairingWizard.exe");

        internal static CardTile BluetoothSettings(BarCard opened) => Windows(opened, 0xE713, "Str_Tray_BluetoothSettings", "ms-settings:bluetooth");

        internal static ContextMenu Sound(BarCard opened, TrayStatus status)
        {
            bool any = status.Sound.Device.Length > 0;
            return Card(any ? status.Sound.Device : Text("Str_Tray_NoDevice"), any ? TrayLook.Words(status.Sound, Text) : null,
                new CardTile(Symbol(0xE74F), Text("Str_Tray_Mute"), null, () => status.Mute(!status.Sound.Muted)) { Checked = status.Sound.Muted, Enabled = any },
                Windows(opened, 0xE9E9, "Str_Tray_Mixer", "ms-settings:apps-volume"),
                Windows(opened, 0xE7F5, "Str_Tray_SoundDevices", "control.exe", "mmsys.cpl"),
                Ours(opened, 0xE713, "Str_Tray_SoundSettings", "sound"));
        }

        internal static ContextMenu Battery(BarCard opened, TrayStatus status)
            => Card(status.Battery is { } battery ? TrayLook.Words(battery, Text) : Text("Str_Pc_Power"), status.Battery is { } now ? TrayLook.Detail(now, Text) : null,
                Ours(opened, 0xE83F, "Str_Tray_PowerSettings", "power") with { Drawing = IconDrawing.Plug },
                Windows(opened, 0xE945, "Str_Tray_PowerOptions", "control.exe", "powercfg.cpl"));

        /// <summary>Windows gives programs no way to turn Do not disturb on or off, so its tile opens the page with the switch.</summary>
        internal static ContextMenu Notifications(BarCard opened)
            => Card(Text("Str_Tray_Notifications"), null, Windows(opened, 0xE7ED, "Str_Pc_Dnd", "ms-settings:notifications"), NotificationSettings(opened));

        internal static ContextMenu Clock(BarCard opened, string now)
            => Card(now, null, Month(), [Ours(opened, 0xE823, "Str_Pc_Time", "time"), NotificationSettings(opened)]);

        /// <summary>This month, with today marked, as Windows' own clock shows it.</summary>
        internal static Calendar Month()
        {
            var month = new Calendar
            {
                DisplayDate = DateTime.Today,
                SelectedDate = DateTime.Today,
                HorizontalAlignment = HorizontalAlignment.Center,
                IsTodayHighlighted = true,
            };
            month.SetResourceReference(FrameworkElement.StyleProperty, "GrungeCalendar");
            // Month and day names in the app's language, not Windows'.
            month.Language = System.Windows.Markup.XmlLanguage.GetLanguage(LocaleManager.LanguageTag);
            month.Background = System.Windows.Media.Brushes.Transparent;
            month.BorderThickness = new Thickness(0);
            System.Windows.Automation.AutomationProperties.SetAutomationId(month, "ClockMonth");
            // The days slide in from the side the new month lies on.
            month.DisplayDateChanged += (_, change) =>
            {
                if (month.Template?.FindName("PART_CalendarItem", month) is not System.Windows.Controls.Primitives.CalendarItem item
                    || item.Template?.FindName("PART_MonthView", item) is not UIElement days) return;
                bool later = change.AddedDate > change.RemovedDate;
                Controls.Anim.SlideInX(days, later ? 24 : -24);
            };
            // A calendar keeps the mouse after a click, and the next click anywhere would only give it back.
            month.PreviewMouseUp += (_, _) => { if (System.Windows.Input.Mouse.Captured is System.Windows.Controls.Primitives.CalendarItem) System.Windows.Input.Mouse.Capture(null); };
            return month;
        }

        /// <summary>The bar's own card, for a right-click beside its buttons.</summary>
        /// <param name="save">Takes the name of a setting of the bar's shape, and its value.</param>
        internal static ContextMenu Taskbar(BarCard opened, BarShape shape, Action<string, string> save)
        {
            var edges = new[] { BarEdge.Bottom, BarEdge.Top, BarEdge.Left, BarEdge.Right }.Select(edge =>
                new CardTile(Symbol(EdgeArrow(edge)), Text("Str_Taskbar_" + edge), null, () => save(BarShape.EdgeSetting, edge.ToString()))
                    { Checked = shape.Edge == edge, Icon = "pane-" + edge.ToString().ToLowerInvariant() }).ToList();
            // The bar's own switches in one row, then the windows it opens in the next.
            return Card(Text("Str_Settings_Taskbar"), null, null,
            [
                [
                    new CardTile(Symbol(0xE8D2), Text("Str_Taskbar_NamesShort"), null, () => save(BarShape.NamesSetting, shape.Names ? "0" : "1")) { Checked = shape.Names },
                    new CardTile(Symbol(0xED1A), Text("Str_Taskbar_AutoHideShort"), null, () => save(BarShape.HidesSetting, shape.Hides ? "0" : "1")) { Checked = shape.Hides, Drawing = IconDrawing.EyeOff },
                    new CardTile(Symbol(0xE90E), Text("Str_Taskbar_Edge"), null, null) { FlyoutTiles = [edges] },
                ],
                [
                    Program(opened, 0xE8FD, "Str_TabTitle_Processes", "--processes"),
                    Program(opened, 0xE713, "Str_Taskbar_Settings", Shell.MainWindow.AppSettingsFlag + ":" + Shell.MainWindow.TaskbarSettingsTab),
                ],
            ]);
        }

        /// <summary>An arrow toward the side of the screen.</summary>
        private static int EdgeArrow(BarEdge edge) => edge switch
        {
            BarEdge.Bottom => 0xE74B,
            BarEdge.Top => 0xE74A,
            BarEdge.Left => 0xE72B,
            _ => 0xE72A,
        };

        private static CardTile Program(BarCard opened, int glyph, string caption, string arguments)
            => new(Symbol(glyph), Text(caption), null, () => { opened.HandOn(); BarMenu.Start("--new-window " + arguments); });

        private static CardTile NotificationSettings(BarCard opened) => Ours(opened, 0xEA8F, "Str_Tray_NotificationSettings", "notifications");

        /// <summary>One of KillerShell's own pages.</summary>
        internal static CardTile Ours(BarCard opened, int glyph, string caption, string page)
            => new(Symbol(glyph), Text(caption), null, () => { opened.HandOn(); BarMenu.OpenPcSettings(page); });

        private static CardTile Windows(BarCard opened, int glyph, string caption, string what, string arguments = "")
            => new(Symbol(glyph), Text(caption), null, () => { opened.HandOn(); Start(what, arguments); });

        internal static ContextMenu Card(string title, string? detail, params CardTile[] tiles) => Card(title, detail, null, tiles);

        /// <param name="row">Goes between the name and the tiles.</param>
        internal static ContextMenu Card(string title, string? detail, UIElement? row, CardTile[] tiles) => Card(title, detail, row, [tiles]);

        /// <param name="groups">Each group starts a row of its own.</param>
        private static ContextMenu Card(string title, string? detail, UIElement? row, CardTile[][] groups)
        {
            var card = CardBuilder.Menu();
            card.Items.Add(Header(title, detail));
            if (row != null) card.Items.Add(CardBuilder.Slot(row, new Thickness(0, 6, 0, 6)));
            double full = card.MaxWidth;
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Tray", groups), new Thickness(0)));
            // With few tiles a card is only as wide as they are, and the name has to fit as well.
            Widen(card, Math.Max(WidthOf(title, 14, FontWeights.SemiBold), WidthOf(detail ?? "", 11, FontWeights.Normal)) + BesideTheWords, full);
            return card;
        }

        private static MenuItem Header(string title, string? detail)
        {
            var header = CardBuilder.Header(BidiText.Isolate(title)!, string.IsNullOrEmpty(detail) ? null : detail);
            System.Windows.Automation.AutomationProperties.SetName(header, title);
            return header;
        }

        private static void Widen(ContextMenu card, double words, double full)
        {
            if (words > card.MaxWidth) card.MinWidth = card.MaxWidth = Math.Min(words, Math.Max(full, card.MaxWidth));
        }

        /// <summary>Puts another name on a card that is open.</summary>
        internal static void Rename(ContextMenu card, string title)
        {
            card.Items.RemoveAt(0);
            card.Items.Insert(0, Header(title, null));
            Widen(card, WidthOf(title, 14, FontWeights.SemiBold) + BesideTheWords, CardBuilder.Menu().MaxWidth);
        }

        /// <summary>Makes room for rows of these names, up to the width of a full card.</summary>
        internal static void RoomFor(ContextMenu card, IEnumerable<string> names)
            => Widen(card, names.Select(name => WidthOf(name, 13, FontWeights.SemiBold)).DefaultIfEmpty(0).Max() + BesideTheWords + 36, CardBuilder.Menu().MaxWidth);

        private const double BesideTheWords = 69;   // the card's edges, its shadow and the space around its name

        private static double WidthOf(string words, double size, FontWeight weight)
        {
            var line = new TextBlock { Text = words, FontSize = size, FontWeight = weight };
            line.SetResourceReference(TextBlock.FontFamilyProperty, "MenuFontFamily");
            System.Windows.Media.TextOptions.SetTextFormattingMode(line, System.Windows.Media.TextFormattingMode.Display);   // as a menu has it
            line.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return Math.Ceiling(line.DesiredSize.Width);
        }

        internal static string Symbol(int glyph) => glyph == 0 ? "" : char.ConvertFromUtf32(glyph);

        private static string Text(string key) => Shell.MainWindow.LocStatic(key);

        private static void Start(string what, string arguments)
        {
            try
            {
                // Windows' own programs by their full place, so nothing else by that name can be started.
                if (what.EndsWith(".exe", StringComparison.Ordinal)) what = System.IO.Path.Combine(Environment.SystemDirectory, what);
                using var started = Process.Start(new ProcessStartInfo(what, arguments) { UseShellExecute = true, ErrorDialog = false });
            }
            catch (Exception error) when (error is Win32Exception or System.IO.FileNotFoundException or InvalidOperationException) { /* not on this Windows */ }
        }
    }
}
