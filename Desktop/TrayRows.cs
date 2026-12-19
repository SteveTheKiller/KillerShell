using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The rows of devices on the tray's cards: the paired ones on the Bluetooth card, and the ones sound can
    /// come out of on the sound card. They follow what changes while the card is open.</summary>
    internal static class TrayRows
    {
        /// <param name="at">Where on the card the first row goes.</param>
        internal static void Paired(ContextMenu card, TrayStatus status, int at)
        {
            status.ForgetFailures();
            Follow(card, status, at, status.LookAtPaired, () => status.Paired switch
            {
                null => [],   // not read yet
                { Count: 0 } => [new Line("", 0xE702, Text("Str_Tray_NoPaired"), "", "", null)],
                var paired => [.. paired.Select(device => Of(device, status))],
            });
        }

        internal static void Outputs(ContextMenu card, TrayStatus status, int at)
            => Follow(card, status, at, status.LookAtOutputs, () => status.Outputs is not { Outputs.Count: > 1 } sound ? [] :
            [
                .. sound.Outputs.Select(device => new Line(device.Id, device.Id == sound.Output ? 0xE73E : 0, device.Name, "", "",
                    device.Id == sound.Output ? null : () => status.Play(device.Id)) { Picked = device.Id == sound.Output }),
            ]);

        private static Line Of(TrayDevice device, TrayStatus status)
        {
            int glyph = device.Sounds ? 0xE7F6 : 0xE702;
            if (status.Links.TryGetValue(device.Id, out bool? link) && link == null) return new Line(device.Id, glyph, device.Name, Text("Str_Tray_Connecting"), "", null);
            string state = link == false && !device.Connected ?Text("Str_Tray_CantConnect")
                : device.Playing ? Text("Str_Tray_Playing")
                : Text(device.Connected ? "Str_Pc_Connected" : "Str_Tray_Offline");
            // Windows can only connect what makes sound. A mouse or a keyboard connects by itself when it is used.
            return !device.Sounds ? new Line(device.Id, glyph, device.Name, state, "", null)
                : device.Playing ? new Line(device.Id, glyph, device.Name, state, Text("Str_Tray_Disconnect"), () => status.Disconnect(device)) { Picked = true }
                : device.Output.Length > 0 ? new Line(device.Id, glyph, device.Name, state, Text("Str_Tray_PlayHere"), () => status.Play(device))
                : new Line(device.Id, glyph, device.Name, state, Text("Str_Tray_Connect"), () => status.Connect(device));
        }

        /// <param name="State">A second line under the name, or nothing.</param>
        /// <param name="Action">What a click does, in a word at the end of the row.</param>
        private sealed record Line(string Id, int Glyph, string Name, string State, string Action, Action? Run)
        {
            internal bool Picked { get; init; }
        }

        private static void Follow(ContextMenu card, TrayStatus status, int at, Action look, Func<IReadOnlyList<Line>> read)
        {
            var rows = new List<MenuItem>();
            void Show()
            {
                var lines = read();
                // A row that stays keeps its place under the pointer and the keyboard.
                if (!rows.Select(row => ((Line)row.Tag).Id).SequenceEqual(lines.Select(line => line.Id)))
                {
                    foreach (var row in rows) card.Items.Remove(row);
                    rows = [.. lines.Select(_ => New())];
                    for (int i = 0; i < rows.Count; i++) card.Items.Insert(at + i, rows[i]);
                    TrayMenus.RoomFor(card, lines.Select(line => line.Name));
                }
                for (int i = 0; i < rows.Count; i++) Fill(rows[i], lines[i]);
            }
            var timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2) };
            timer.Tick += (_, _) => look();
            status.Changed += Show;
            card.Closed += (_, _) => { status.Changed -= Show; timer.Stop(); };
            Show();
            look();
            timer.Start();
        }

        private static MenuItem New()
        {
            var words = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            words.Children.Add(new TextBlock { TextTrimming = TextTrimming.CharacterEllipsis });
            words.Children.Add(new TextBlock { FontSize = 11, Opacity = 0.75, TextTrimming = TextTrimming.CharacterEllipsis });
            // Not in the menu's own last column, which goes away with the shortcut hints.
            var action = new TextBlock { FontSize = 11, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(action, Dock.Right);
            var line = new DockPanel();
            line.Children.Add(action);
            line.Children.Add(words);
            var row = new MenuItem { Header = line, StaysOpenOnClick = true };
            // A menu gives its words all the room they ask for, and a card is only so wide.
            row.SizeChanged += (_, _) => line.Width = Math.Max(0, row.ActualWidth - row.Padding.Left - row.Padding.Right - IconColumn);
            row.Click += (_, _) => ((Line)row.Tag).Run?.Invoke();
            return row;
        }

        private const double IconColumn = 16;

        /// <summary>Whether a key was pressed on one of the rows.</summary>
        internal static bool Has(object source) => source is MenuItem { Tag: Line };

        private static void Fill(MenuItem row, Line line)
        {
            row.Tag = line;
            var parts = ((DockPanel)row.Header).Children;
            var words = ((StackPanel)parts[1]).Children.Cast<TextBlock>().ToArray();
            ((TextBlock)parts[0]).Text = line.Action;
            words[0].Text = BidiText.Isolate(line.Name)!;
            words[0].FontWeight = line.Picked ? FontWeights.SemiBold : FontWeights.Normal;
            words[1].Text = line.State;
            words[1].Visibility = line.State.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            row.Icon = line.Glyph == 0 ? null : TrayMenus.Symbol(line.Glyph);
            AutomationProperties.SetAutomationId(row, "Device:" + line.Name);
            AutomationProperties.SetName(row, line.State.Length > 0 ? line.Name + ", " + line.State : line.Name);
            AutomationProperties.SetHelpText(row, line.Action);
            AutomationProperties.SetItemStatus(row, line.Picked ? line.State : "");
        }

        private static string Text(string key) => Shell.MainWindow.LocStatic(key);
    }
}
