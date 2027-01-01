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
    // APP-OWNED: the Taskbar, Taskbar look and Clock tabs of Settings. It only saves what is chosen. The KillerShell taskbar
    // watches the settings and changes by itself (Desktop/Bars.cs).
    public partial class MainWindow
    {
        private bool _showingTaskbarRows;   // filling the rows in, which is not a choice

        /// <summary>"48 px", which says what the number is: the bar's thickness.</summary>
        internal static string PixelText(int size) => string.Concat(BidiText.LeftToRight(size.ToString(CultureInfo.InvariantCulture) + " px"));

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
                dlg.TaskbarSizeValue.Text = PixelText((int)dlg.TaskbarSize.Value);
                if (!_showingTaskbarRows) SaveShape(dlg, BarShape.SizeSetting, size);
            };

            FillTaskbarChoices(dlg);
            dlg.TaskbarEdge.SelectionChanged += (_, _) =>
            {
                if (!_showingTaskbarRows && dlg.TaskbarEdge.SelectedItem is ComboBoxItem { Tag: BarEdge edge })
                {
                    SaveShape(dlg, BarShape.EdgeSetting, edge.ToString());
                    ShowWindowsTaskbarRow(dlg);
                }
            };
            dlg.TaskbarDock.SelectionChanged += (_, _) =>
            {
                if (!_showingTaskbarRows && dlg.TaskbarDock.SelectedItem is ComboBoxItem { Tag: string dock }) SaveShape(dlg, BarShape.DockSetting, dock);
            };

            dlg.TaskbarParts.Moved += () =>
            {
                SaveShape(dlg, BarShape.OrderSetting, dlg.TaskbarParts.Order);
                ShowPartButtons(dlg);
            };
            dlg.TaskbarParts.SelectionChanged += (_, _) => ShowPartButtons(dlg);
            dlg.TaskbarPartBack.Click += (_, _) => dlg.TaskbarParts.Move(-1);
            dlg.TaskbarPartOn.Click += (_, _) => dlg.TaskbarParts.Move(1);
            dlg.TaskbarWhich.SelectionChanged += (_, _) => { if (!_showingTaskbarRows) SyncTaskbarRows(); };

            Picks(dlg.TaskbarMenuPlace, KillerSearch.PlaceSetting, () => { });
            Picks(dlg.TaskbarAltTab, SwitchKeys.AltTabSetting, () => { });
            Picks(dlg.TaskbarWinTab, SwitchKeys.WinTabSetting, () => { });
            Picks(dlg.TaskbarPreviews, PreviewSize.Setting, SyncTaskbarRows);
            Picks(dlg.TaskbarTheme, BarAccent.ThemeSetting, SyncTaskbarRows);
            Picks(dlg.TaskbarDate, BarShape.DateSetting, () => { });
            Picks(dlg.TaskbarTime, BarShape.TimeSetting, () => { });
            Picks(dlg.TaskbarClockStyle, BarShape.ClockStyleSetting, () => ShowClockPreview(dlg));
            Picks(dlg.TaskbarClockSize, BarShape.ClockSizeSetting, () => ShowClockPreview(dlg));
            Picks(dlg.TaskbarClockFont, BarShape.ClockFontSetting, () => ShowClockPreview(dlg));
            Picks(dlg.TaskbarClockColor, BarShape.ClockColorSetting, () => ShowClockPreview(dlg));
            // The preview keeps time while the page is open.
            var ticks = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
            ticks.Tick += (_, _) => ShowClockPreview(dlg);
            dlg.TaskbarClockPreview.Loaded += (_, _) => { ShowClockPreview(dlg); ticks.Start(); };
            dlg.TaskbarClockPreview.Unloaded += (_, _) => ticks.Stop();
            dlg.Closed += (_, _) => ticks.Stop();

            void Picks(ComboBox box, string setting, Action then) => box.SelectionChanged += (_, _) =>
            {
                if (_showingTaskbarRows || box.SelectedItem is not ComboBoxItem { Tag: string value }) return;
                App.SetSetting(setting, value);
                then();
            };

            // Unticked, the bar starts from the accent it already has.
            void SameAccent(object? _, RoutedEventArgs __)
            {
                if (_showingTaskbarRows) return;
                App.SetSetting(BarAccent.Setting, dlg.TaskbarSameAccent.IsChecked == true ? "" : ThemeManager.AccentChoiceFor(BarTheme()).ToString());
                SyncTaskbarRows();
            }
            dlg.TaskbarSameAccent.Checked += SameAccent;
            dlg.TaskbarSameAccent.Unchecked += SameAccent;

            void Saves(CheckBox box, Action<bool> save)
            {
                void Save(object? _, RoutedEventArgs __) { if (!_showingTaskbarRows) save(box.IsChecked == true); }
                box.Checked += Save;
                box.Unchecked += Save;
            }
            Saves(dlg.TaskbarHideWindows, on =>
            {
                App.SetSetting(WindowsTaskbar.Setting, on ? "1" : "0");
                ShowWindowsTaskbarRow(dlg);
            });
            Saves(dlg.DesktopBox, on => App.SetSetting(Desks.Setting, on ? "1" : "0"));
            Saves(dlg.TaskbarTray, on => App.SetSetting(TrayLook.Setting, on ? "1" : "0"));
            Saves(dlg.TaskbarNames, on => SaveShape(dlg, BarShape.NamesSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarGroup, on => App.SetSetting(TaskGroups.Setting, on ? "1" : "0"));
            Saves(dlg.TaskbarPreviewFrame, on => App.SetSetting(PreviewLook.FrameSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarPreviewTitle, on => App.SetSetting(PreviewLook.TitleSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarWinKey, on => App.SetSetting(WinKeys.MenuSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarWinR, on => App.SetSetting(WinKeys.RunSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarWinApps, on => App.SetSetting(WinKeys.AppsSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarAllWindows, on => App.SetSetting(BarScreens.AllWindowsSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarAutoHide, on => SaveShape(dlg, BarShape.HidesSetting, on ? "1" : "0"));
            Saves(dlg.TaskbarClockSeconds, on =>
            {
                App.SetSetting(BarShape.ClockSecondsSetting, on ? "1" : "0");
                ShowClockPreview(dlg);
            });
            Saves(dlg.TaskbarSameEverywhere, on =>
            {
                App.SetSetting(BarShape.EachSetting, on ? "0" : "1");
                SyncTaskbarRows();
            });
        }

        /// <summary>The choices by name, and in the theme's colors where they show one. SyncTaskbarRows picks the saved ones.</summary>
        private void FillTaskbarChoices(Controls.AppSettingsDialog dlg)
        {
            foreach (var box in new[] { dlg.TaskbarEdge, dlg.TaskbarDock, dlg.TaskbarTheme, dlg.TaskbarDate, dlg.TaskbarTime,
                dlg.TaskbarClockStyle, dlg.TaskbarClockSize, dlg.TaskbarClockFont, dlg.TaskbarClockColor, dlg.TaskbarMenuPlace, dlg.TaskbarAltTab, dlg.TaskbarWinTab, dlg.TaskbarPreviews })
                box.Items.Clear();

            foreach (var (value, _) in PreviewSize.Choices)
                dlg.TaskbarPreviews.Items.Add(new ComboBoxItem { Content = Loc(value == PreviewSize.Off ? "Str_Motion_Off" : "Str_Taskbar_Clock" + (value.Length == 0 ? "Medium" : value)), Tag = value });

            dlg.TaskbarMenuPlace.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_MenuAtBar"), Tag = "" });
            dlg.TaskbarMenuPlace.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_MenuCenter"), Tag = KillerSearch.Center });
            foreach (var box in new[] { dlg.TaskbarAltTab, dlg.TaskbarWinTab })
            {
                box.Items.Add(new ComboBoxItem { Content = Loc("Str_Switch_Windows"), Tag = "" });
                box.Items.Add(new ComboBoxItem { Content = Loc("Str_Switch_Flow"), Tag = Switcher.Flow });
                box.Items.Add(new ComboBoxItem { Content = Loc("Str_Switch_Grid"), Tag = Switcher.InGrid });
            }

            foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Top, BarEdge.Left, BarEdge.Right })
                dlg.TaskbarEdge.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_" + edge), Tag = edge });
            dlg.TaskbarDock.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_FullWidth"), Tag = "0" });
            dlg.TaskbarDock.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_Dock"), Tag = "1" });

            // Each with the icon its own row on this page has.
            dlg.TaskbarParts.Fill(part => part switch
            {
                BarPart.Start => ("\uE71D", Loc("Str_Taskbar_PartStart")),
                BarPart.Apps => ("\uE8FD", Loc("Str_Taskbar_PartApps")),
                BarPart.Tray => ("\uE70E", Loc("Str_Taskbar_PartTray")),
                _ => ("\uE823", Loc("Str_Taskbar_PartClock")),
            });
            // The list runs the other way in a right-to-left language, and the arrows point along it.
            bool mirrored = LayoutDirection.Current == FlowDirection.RightToLeft;
            dlg.TaskbarPartBack.Content = mirrored ? "\uE76C" : "\uE76B";
            dlg.TaskbarPartOn.Content = mirrored ? "\uE76B" : "\uE76C";

            dlg.TaskbarTheme.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_SameAsWindows"), Tag = "" });
            foreach (var theme in BarThemes)
                dlg.TaskbarTheme.Items.Add(new ComboBoxItem { Content = Loc("Str_Theme_" + theme), Tag = theme == Theme.SE98 ? "98SE" : theme.ToString() });

            var region = System.Globalization.CultureInfo.CurrentCulture;
            foreach (var (box, choices) in new[]
            {
                (dlg.TaskbarDate, ClockFormats.DateChoices(region.DateTimeFormat.ShortDatePattern, region)),
                (dlg.TaskbarTime, ClockFormats.TimeChoices(region.DateTimeFormat.ShortTimePattern, region)),
            })
            {
                box.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_WindowsFormat"), Tag = "" });
                foreach (var (name, pattern) in choices) box.Items.Add(new ComboBoxItem { Content = BidiText.Isolate(name), Tag = pattern });
            }

            // The clock's face, font and color. Each name is shown in what it picks, so the list is its own preview.
            foreach (string style in ClockFace.Styles)
                dlg.TaskbarClockStyle.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_Clock" + (style.Length == 0 ? "Text" : style == ClockFace.Led ? "Led" : style)), Tag = style });
            foreach (var (value, _) in ClockFace.Sizes)
                dlg.TaskbarClockSize.Items.Add(new ComboBoxItem { Content = Loc("Str_Taskbar_Clock" + (value.Length == 0 ? "Medium" : value)), Tag = value });
            foreach (var (value, name, _) in ClockFace.Fonts)
            {
                var item = new ComboBoxItem { Content = value.Length == 0 ? Loc("Str_Taskbar_ClockTheme") : name, Tag = value };
                if (ClockFace.FamilyOf(value) is { } family) item.FontFamily = family;
                dlg.TaskbarClockFont.Items.Add(item);
            }
            // A dot of each color before its name. A template, not a panel, so the closed box draws its own copy in
            // its own text color instead of borrowing the list's highlighted one.
            var dotted = new DataTemplate();
            var line = new FrameworkElementFactory(typeof(StackPanel));
            line.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);
            var dot = new FrameworkElementFactory(typeof(Border));
            dot.SetValue(WidthProperty, 12d);
            dot.SetValue(HeightProperty, 12d);
            dot.SetValue(Border.CornerRadiusProperty, new CornerRadius(6));
            dot.SetValue(MarginProperty, new Thickness(0, 0, 8, 0));
            dot.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            dot.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Item2"));
            var words = new FrameworkElementFactory(typeof(TextBlock));
            words.SetBinding(TextBlock.TextProperty, new System.Windows.Data.Binding("Item1"));
            line.AppendChild(dot);
            line.AppendChild(words);
            dotted.VisualTree = line;
            foreach (var (value, hex) in ClockFace.Colors)
            {
                string name = value switch { "" => Loc("Str_Taskbar_ClockTheme"), "Accent" => Loc("Str_Taskbar_ClockAccent"), _ => Loc("Str_Color_" + value) };
                var swatch = new Border();
                ClockFace.Paint(swatch, Border.BackgroundProperty, value);
                var brush = hex.Length > 0 ? swatch.Background : dlg.TryFindResource(value == "Accent" ? "PrimaryBrush" : "TextBrush") as System.Windows.Media.Brush;
                var item = new ComboBoxItem { Content = Tuple.Create(name, brush), ContentTemplate = dotted, Tag = value };
                AutomationProperties.SetName(item, name);
                dlg.TaskbarClockColor.Items.Add(item);
            }
        }

        private static readonly Theme[] BarThemes =
        [
            Theme.Dark, Theme.Light, Theme.Black, Theme.SE98, Theme.TrashPolka, Theme.Exposure, Theme.Blood, Theme.Greed, Theme.Cyanotic,
            Theme.Ectoplasm, Theme.Decay, Theme.Malaise, Theme.Sepulchre, Theme.Delirium, Theme.Mourning,
        ];

        /// <summary>The theme the taskbar is in: its own, or the windows'.</summary>
        private static Theme BarTheme()
        {
            string? own = App.GetSetting(BarAccent.ThemeSetting);
            return own == "98SE" ? Theme.SE98 : Enum.TryParse<Theme>(own, out var theme) && Enum.IsDefined(typeof(Theme), theme) ? theme : ThemeManager.Current;
        }

        /// <summary>The first part can't go further back, nor the last one further on.</summary>
        private static void ShowPartButtons(Controls.AppSettingsDialog dlg)
        {
            dlg.TaskbarPartBack.IsEnabled = dlg.TaskbarParts.SelectedIndex > 0;
            dlg.TaskbarPartOn.IsEnabled = dlg.TaskbarParts.SelectedIndex >= 0 && dlg.TaskbarParts.SelectedIndex < dlg.TaskbarParts.Items.Count - 1;
        }

        /// <summary>The monitor the size, edge, style, order and hiding rows are about, or null while they are about all of them.</summary>
        private static string? TaskbarMonitor(Controls.AppSettingsDialog dlg)
            => App.GetSetting(BarShape.EachSetting) == "1" ? (dlg.TaskbarWhich.SelectedItem as ComboBoxItem)?.Tag as string : null;

        private static void SaveShape(Controls.AppSettingsDialog dlg, string setting, string value)
            => App.SetSetting(TaskbarMonitor(dlg) is { } monitor ? BarShape.NameOn(setting, monitor) : setting, value);

        private async void TaskbarBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_showingTaskbarRows || _appSettings is not { } dlg) return;
            bool on = dlg.TaskbarBox.IsChecked == true;
            dlg.TaskbarBox.IsEnabled = false;   // until the taskbar has really come or gone
            _switchingTaskbar = true;
            try { await System.Threading.Tasks.Task.Run(() => TaskbarSwitch.Set(on)); }
            finally { _switchingTaskbar = false; }
            SyncTaskbarRows();
            dlg.Settings.Refresh();   // the clipboard history further down says whether the taskbar it needs is on
        }

        private bool _switchingTaskbar;   // the taskbar is on its way in or out, so its box holds still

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
            if (!_switchingTaskbar) dlg.TaskbarBox.IsChecked = on;
            dlg.TaskbarBox.IsEnabled = allowed && !_switchingTaskbar;
            dlg.TaskbarNote.Text = !allowed ? Loc("Str_Taskbar_NotAdmin") : BarShortcut.Taskbar.Works(on) ? Loc("Str_Taskbar_Keyboard") : "";
            dlg.TaskbarNote.Visibility = Shown(dlg.TaskbarNote.Text.Length > 0);
            AutomationProperties.SetHelpText(dlg.TaskbarBox, dlg.TaskbarNote.Text);
            foreach (FrameworkElement part in new FrameworkElement[] { dlg.TaskbarOptions, dlg.BarLookPage, dlg.ClockPage })   // the clock is the KillerShell taskbar's
            {
                part.IsEnabled = on;
                part.Opacity = on ? 1 : 0.4;   // as the family's buttons gray
            }
            ShowTaskbarScreens(dlg);
            dlg.TaskbarHideWindows.IsChecked = App.GetSetting(WindowsTaskbar.Setting) == "1";
            ShowWindowsTaskbarRow(dlg);

            var shape = TaskbarMonitor(dlg) is { } monitor ? BarShape.Read(App.GetSetting, monitor) : BarShape.Read(App.GetSetting);
            dlg.TaskbarSize.Value = shape.Size;
            dlg.TaskbarSizeValue.Text = PixelText(shape.Size);
            dlg.TaskbarEdge.SelectedItem = dlg.TaskbarEdge.Items.Cast<ComboBoxItem>().First(item => item.Tag is BarEdge edge && edge == shape.Edge);

            dlg.TaskbarDock.SelectedIndex = shape.Dock ? 1 : 0;
            dlg.TaskbarParts.Order = shape.Order;
            ShowPartButtons(dlg);

            dlg.TaskbarAutoHide.IsChecked = shape.Hides;
            dlg.DesktopBox.IsChecked = App.GetSetting(Desks.Setting) == "1";
            dlg.TaskbarTray.IsChecked = TrayLook.Shown(App.GetSetting(TrayLook.Setting));
            dlg.TaskbarGroup.IsChecked = App.GetSetting(TaskGroups.Setting) == "1";
            dlg.TaskbarWinKey.IsChecked = App.GetSetting(WinKeys.MenuSetting) == "1";
            dlg.TaskbarWinR.IsChecked = App.GetSetting(WinKeys.RunSetting) == "1";

            dlg.TaskbarNames.IsChecked = shape.Names;
            Choose(dlg.TaskbarMenuPlace, App.GetSetting(KillerSearch.PlaceSetting));
            Choose(dlg.TaskbarAltTab, App.GetSetting(SwitchKeys.AltTabSetting));
            Choose(dlg.TaskbarWinTab, App.GetSetting(SwitchKeys.WinTabSetting));
            dlg.TaskbarWinApps.IsChecked = App.GetSetting(WinKeys.AppsSetting) == "1";
            Choose(dlg.TaskbarTheme, App.GetSetting(BarAccent.ThemeSetting));
            Choose(dlg.TaskbarDate, shape.ClockDate);
            Choose(dlg.TaskbarTime, shape.ClockTime);
            Choose(dlg.TaskbarClockStyle, shape.ClockStyle);
            Choose(dlg.TaskbarClockSize, shape.ClockSize);
            Choose(dlg.TaskbarClockFont, shape.ClockFont);
            Choose(dlg.TaskbarClockColor, shape.ClockColor);
            dlg.TaskbarClockSeconds.IsChecked = shape.ClockSeconds;
            ShowClockPreview(dlg);
            Choose(dlg.TaskbarPreviews, App.GetSetting(PreviewSize.Setting));
            var previews = PreviewLook.Of(App.GetSetting);
            dlg.TaskbarPreviewFrame.IsChecked = previews.Frame;
            dlg.TaskbarPreviewTitle.IsChecked = previews.Title;
            // Without pictures there is only the list of names, which has both.
            dlg.TaskbarPreviewFrame.IsEnabled = dlg.TaskbarPreviewTitle.IsEnabled = PreviewSize.OpensOnRest(App.GetSetting(PreviewSize.Setting));
            static void Choose(ComboBox box, string? saved) => box.SelectedItem =
                box.Items.Cast<ComboBoxItem>().FirstOrDefault(item => (string)item.Tag == (saved ?? "")) ?? box.Items.Cast<ComboBoxItem>().First(item => (string)item.Tag == "");

            // Five themes take an accent. The others are one color already.
            var own = BarAccent.Own(App.GetSetting);
            var look = BarTheme();
            bool takesAccents = ThemeManager.SupportsAccents(look);
            dlg.TaskbarSameAccent.Visibility = Shown(takesAccents);
            dlg.TaskbarSameAccent.IsChecked = own == null;
            dlg.TaskbarAccents.Visibility = Shown(takesAccents && own != null);
            // The same dots stay, since one of them may be under the click that brought the window forward.
            object dots = (look, LocaleManager.Current, takesAccents && own != null);
            if (dots.Equals(dlg.TaskbarAccents.Tag))
            {
                foreach (AccentDot dot in dlg.TaskbarAccents.Children) dot.Tag = Equals(dot.DataContext, own) ? "on" : null;
                return;
            }
            dlg.TaskbarAccents.Tag = dots;
            dlg.TaskbarAccents.Children.Clear();
            if (!takesAccents || own == null) return;
            foreach (var (accent, hex) in StripColorsFor(look))
            {
                var dot = new AccentDot
                {
                    Style = (Style)dlg.FindResource("CardSwatch"),
                    Background = AccentStripBrush(look, accent, hex),
                    Tag = accent == own ? "on" : null,
                    DataContext = accent,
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

        /// <summary>A button that is on or off by its Tag, such as a color to pick, and tells a screen reader which.</summary>
        internal sealed class AccentDot : Button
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

        /// <summary>Gray without a bar of ours on the main monitor, where it does nothing, and the note says so.</summary>
        private static void ShowWindowsTaskbarRow(Controls.AppSettingsDialog dlg)
        {
            var main = BarScreens.Pick(BarScreens.Connected(), App.GetSetting(BarScreens.Setting)).FirstOrDefault(s => s.IsMain);
            dlg.TaskbarHideWindows.IsEnabled = main != null;
            dlg.TaskbarHideWindows.Opacity = main != null ? 1 : 0.4;
            dlg.TaskbarHideNote.Text = main == null ? LocStatic("Str_Taskbar_NeedsMain") : "";
            dlg.TaskbarHideNote.Visibility = Shown(dlg.TaskbarHideNote.Text.Length > 0);
            AutomationProperties.SetHelpText(dlg.TaskbarHideWindows, dlg.TaskbarHideNote.Text);
        }

        private static Visibility Shown(bool shown) => shown ? Visibility.Visible : Visibility.Collapsed;

        /// <summary>The clock as the bar has it now, on a strip of the bar's own color. The font only matters to
        /// the faces that draw text with it, so it grays for the others.</summary>
        private static void ShowClockPreview(Controls.AppSettingsDialog dlg) => ShowClockPreview(dlg, BarShape.Read(App.GetSetting), DateTime.Now);

        internal static void ShowClockPreview(Controls.AppSettingsDialog dlg, BarShape shape, DateTime now)
        {
            var strip = dlg.TaskbarClockPreview;
            (strip.Width, strip.Height) = shape.Upright ? ((double)shape.Size, double.NaN) : (double.NaN, shape.Size);
            (strip.MinWidth, strip.Padding) = shape.Upright ? (0, new Thickness(0, 12, 0, 12)) : (160, new Thickness(12, 0, 12, 0));
            strip.Child = new Viewbox { Child = ClockFace.Build(shape, now), StretchDirection = StretchDirection.DownOnly };
            bool fonts = shape.ClockStyle is ClockFace.Text or ClockFace.Flip;
            dlg.TaskbarClockFont.IsEnabled = fonts;
        }

        internal static string NameOf(DesktopNative.Screen screen)
        {
            var (width, height) = DesktopNative.ResolutionOf(screen);
            return string.Format(LocStatic(screen.IsMain ? "Str_Taskbar_MainMonitor" : "Str_Taskbar_Monitor"),
                screen.Device.TrimStart('\\', '.').Replace("DISPLAY", ""), BidiText.Isolate(width + " x " + height));
        }

        /// <summary>One box per monitor and what sets them apart, when there is more than one.</summary>
        private void ShowTaskbarScreens(Controls.AppSettingsDialog dlg)
        {
            var screens = BarScreens.Connected().OrderBy(s => s.Device, StringComparer.OrdinalIgnoreCase).ToList();
            var chosen = BarScreens.Pick(screens, App.GetSetting(BarScreens.Setting));
            bool several = screens.Count > 1, each = App.GetSetting(BarShape.EachSetting) == "1";

            // The monitor that was picked stays picked. The first time it is one that has a bar.
            string? which = (dlg.TaskbarWhich.SelectedItem as ComboBoxItem)?.Tag as string ?? chosen.FirstOrDefault()?.Id;
            dlg.TaskbarWhich.Items.Clear();
            foreach (var screen in screens) dlg.TaskbarWhich.Items.Add(new ComboBoxItem { Content = NameOf(screen), Tag = screen.Id });
            dlg.TaskbarWhich.SelectedIndex = Math.Max(0, screens.FindIndex(s => s.Id == which));
            dlg.TaskbarWhich.Visibility = Shown(several && each);
            dlg.TaskbarSameEverywhere.Visibility = dlg.TaskbarAllWindows.Visibility = Shown(several);
            dlg.TaskbarSameEverywhere.IsChecked = !each;
            dlg.TaskbarAllWindows.IsChecked = App.GetSetting(BarScreens.AllWindowsSetting) == "1";

            // The same boxes stay while the monitors do, for the same reason as the accents' dots.
            string monitors = string.Join("|", screens.Select(screen => screen.Id + "=" + NameOf(screen)));
            if (Equals(dlg.TaskbarScreens.Tag, monitors))
            {
                foreach (CheckBox box in dlg.TaskbarScreens.Children) box.IsChecked = chosen.Any(screen => screen.Id == (string)box.Tag);
                return;
            }
            dlg.TaskbarScreens.Tag = monitors;
            dlg.TaskbarScreens.Children.Clear();
            if (!several) return;
            foreach (var screen in screens)
            {
                var box = new CheckBox
                {
                    IsChecked = chosen.Contains(screen),
                    Tag = screen.Id,
                    Style = (Style)dlg.FindResource("SettingsCheck"),
                    Content = new TextBlock { Text = NameOf(screen), TextWrapping = TextWrapping.Wrap },
                };
                box.SetResourceReference(ForegroundProperty, "TextBrush");
                Controls.AppSettingsDialog.SetTabGlyph(box, "\uE7F4");
                void Choose(object? _, RoutedEventArgs __)
                {
                    if (_showingTaskbarRows) return;
                    App.SetSetting(BarScreens.Setting, BarScreens.Choose(
                        BarScreens.Connected(), App.GetSetting(BarScreens.Setting), screen.Id, box.IsChecked == true));
                    ShowWindowsTaskbarRow(dlg);
                }
                box.Checked += Choose;
                box.Unchecked += Choose;
                dlg.TaskbarScreens.Children.Add(box);
            }
        }
    }
}
