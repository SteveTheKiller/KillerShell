using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // APP-OWNED: the Taskbar section of App Settings. It only saves what is chosen. The KillerShell taskbar
    // watches the settings and changes by itself (Desktop/Bars.cs).
    public partial class MainWindow
    {
        private bool _showingTaskbarRows;   // filling the rows in, which is not a choice

        private void WireTaskbarRows(Controls.AppSettingsDialog dlg)
        {
            // Checked and Unchecked, not Click: Narrator ticks a box without one.
            dlg.TaskbarBox.Checked += TaskbarBox_Changed;
            dlg.TaskbarBox.Unchecked += TaskbarBox_Changed;

            dlg.TaskbarSize.Minimum = BarShape.Smallest;
            dlg.TaskbarSize.Maximum = BarShape.Largest;
            dlg.TaskbarSize.TickFrequency = dlg.TaskbarSize.SmallChange = dlg.TaskbarSize.LargeChange = BarShape.Step;
            dlg.TaskbarSize.ValueChanged += (_, _) =>
            {
                string size = ((int)dlg.TaskbarSize.Value).ToString(CultureInfo.InvariantCulture);
                dlg.TaskbarSizeValue.Text = size;
                if (!_showingTaskbarRows) App.SetSetting(BarShape.SizeSetting, size);
            };

            foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Top, BarEdge.Left, BarEdge.Right })
                dlg.TaskbarEdge.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_" + edge), Tag = edge });
            dlg.TaskbarEdge.SelectionChanged += (_, _) =>
            {
                if (!_showingTaskbarRows && dlg.TaskbarEdge.SelectedItem is ComboBoxItem { Tag: BarEdge edge })
                    App.SetSetting(BarShape.EdgeSetting, edge.ToString());
            };

            // Unticked, the bar starts from the accent it already has.
            void SameAccent(object? _, RoutedEventArgs __)
            {
                if (_showingTaskbarRows) return;
                App.SetSetting(BarAccent.Setting, dlg.TaskbarSameAccent.IsChecked == true ? "" : ThemeManager.AccentChoiceFor(ThemeManager.Current).ToString());
                SyncTaskbarRows();
            }
            dlg.TaskbarSameAccent.Checked += SameAccent;
            dlg.TaskbarSameAccent.Unchecked += SameAccent;

            void Saves(CheckBox box, string setting)
            {
                void Save(object? _, RoutedEventArgs __) { if (!_showingTaskbarRows) App.SetSetting(setting, box.IsChecked == true ? "1" : "0"); }
                box.Checked += Save;
                box.Unchecked += Save;
            }
            Saves(dlg.TaskbarGroup, TaskGroups.Setting);
            Saves(dlg.TaskbarAutoHide, BarShape.HidesSetting);
        }

        private async void TaskbarBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_showingTaskbarRows || _appSettings is not { } dlg) return;
            bool on = dlg.TaskbarBox.IsChecked == true;
            dlg.TaskbarBox.IsEnabled = false;   // until the taskbar has really come or gone
            await System.Threading.Tasks.Task.Run(() => TaskbarSwitch.Set(on));
            SyncTaskbarRows();
        }

        private void SyncTaskbarRows()
        {
            if (_appSettings is not { } dlg) return;
            _showingTaskbarRows = true;
            try { ShowTaskbarRows(dlg); }
            finally { _showingTaskbarRows = false; }
        }

        private void ShowTaskbarRows(Controls.AppSettingsDialog dlg)
        {
            bool on = TaskbarSwitch.IsOn, allowed = on || TaskbarSwitch.CanTurnOn;
            dlg.TaskbarBox.IsChecked = on;
            dlg.TaskbarBox.IsEnabled = allowed;
            dlg.TaskbarNote.Text = !allowed ? Loc("Str_Taskbar_NotAdmin") : BarShortcut.Works(on) ? Loc("Str_Taskbar_Keyboard") : "";
            dlg.TaskbarNote.Visibility = Shown(dlg.TaskbarNote.Text.Length > 0);
            AutomationProperties.SetHelpText(dlg.TaskbarBox, dlg.TaskbarNote.Text);
            dlg.TaskbarOptions.IsEnabled = on;
            dlg.TaskbarOptions.Opacity = on ? 1 : 0.4;   // as the family's buttons gray
            ShowTaskbarScreens(dlg);

            var shape = BarShape.Read(App.GetSetting);
            dlg.TaskbarSize.Value = shape.Size;
            dlg.TaskbarSizeValue.Text = shape.Size.ToString(CultureInfo.InvariantCulture);
            dlg.TaskbarEdge.SelectedItem = dlg.TaskbarEdge.Items.Cast<ComboBoxItem>().First(item => item.Tag is BarEdge edge && edge == shape.Edge);

            dlg.TaskbarAutoHide.IsChecked = shape.Hides;
            dlg.TaskbarGroup.IsChecked = App.GetSetting(TaskGroups.Setting) == "1";

            // Five themes take an accent. The others are one color already.
            var own = BarAccent.Own(App.GetSetting);
            bool takesAccents = ThemeManager.SupportsAccents(ThemeManager.Current);
            dlg.TaskbarSameAccent.Visibility = Shown(takesAccents);
            dlg.TaskbarSameAccent.IsChecked = own == null;
            dlg.TaskbarAccents.Visibility = Shown(takesAccents && own != null);
            dlg.TaskbarAccents.Children.Clear();
            if (!takesAccents || own == null) return;
            foreach (var (accent, hex) in StripColorsFor(ThemeManager.Current))
            {
                var dot = new AccentDot
                {
                    Style = (Style)dlg.FindResource("CardSwatch"),
                    Background = AccentStripBrush(ThemeManager.Current, accent, hex),
                    Tag = accent == own ? "on" : null,
                    ToolTip = Loc("Str_Color_" + accent),
                };
                AutomationProperties.SetName(dot, Loc("Str_Color_" + accent));
                dot.Click += (_, _) =>
                {
                    App.SetSetting(BarAccent.Setting, accent.ToString());
                    foreach (AccentDot other in dlg.TaskbarAccents.Children) other.Tag = other == dot ? "on" : null;
                };
                dlg.TaskbarAccents.Children.Add(dot);
            }
        }

        /// <summary>A color to pick, which tells a screen reader whether it is the one in use.</summary>
        private sealed class AccentDot : Button
        {
            protected override AutomationPeer OnCreateAutomationPeer() => new Peer(this);

            private sealed class Peer : ButtonAutomationPeer, IToggleProvider
            {
                internal Peer(AccentDot dot) : base(dot) { }
                public override object? GetPattern(PatternInterface pattern) => pattern == PatternInterface.Toggle ? this : base.GetPattern(pattern);
                public ToggleState ToggleState => Owner is AccentDot { Tag: "on" } ? ToggleState.On : ToggleState.Off;
                public void Toggle() => ((IInvokeProvider)base.GetPattern(PatternInterface.Invoke)).Invoke();
            }
        }

        private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>One box per monitor, when there is more than one.</summary>
        private static void ShowTaskbarScreens(Controls.AppSettingsDialog dlg)
        {
            dlg.TaskbarScreens.Children.Clear();
            var screens = BarScreens.Connected();
            if (screens.Count < 2) return;
            var chosen = BarScreens.Pick(screens, App.GetSetting(BarScreens.Setting));
            foreach (var screen in screens.OrderBy(s => s.Device, StringComparer.OrdinalIgnoreCase))
            {
                var (width, height) = DesktopNative.ResolutionOf(screen);
                var box = new CheckBox
                {
                    IsChecked = chosen.Contains(screen),
                    Style = (Style)dlg.FindResource("SettingsCheck"),
                    Content = new TextBlock
                    {
                        Text = string.Format(LocStatic(screen.IsMain ? "Str_Taskbar_MainMonitor" : "Str_Taskbar_Monitor"),
                            screen.Device.TrimStart('\\', '.').Replace("DISPLAY", ""), BidiText.Isolate(width + " x " + height)),
                        TextWrapping = TextWrapping.Wrap,
                    },
                };
                box.SetResourceReference(ForegroundProperty, "TextBrush");
                void Choose(object? _, RoutedEventArgs __) => App.SetSetting(BarScreens.Setting, BarScreens.Choose(
                    BarScreens.Connected(), App.GetSetting(BarScreens.Setting), screen.Id, box.IsChecked == true));
                box.Checked += Choose;
                box.Unchecked += Choose;
                dlg.TaskbarScreens.Children.Add(box);
            }
        }
    }
}
