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
    /// <summary>
    /// Where the screens are and how they are used together, each one's size, refresh rate and orientation, and which is the
    /// main one. A change that could leave nothing to see is shown for fifteen seconds and goes back unless it is kept.
    /// </summary>
    internal sealed class DisplayPage : PcPage
    {
        /// <summary>Where the screens come from. Tests put their own here.</summary>
        internal static Func<IDisplayStore> Store { get; set; } = () => new WindowsDisplay();

        /// <summary>How long a change is shown before it goes back.</summary>
        internal static int Seconds { get; set; } = 15;

        private sealed record State(IReadOnlyList<DisplayScreen> Screens, DisplayScreen? Screen, IReadOnlyList<DisplayMode> Modes, DisplayLayout? Layout, bool Waiting);

        private static readonly (DisplayLayout Layout, string Key)[] Layouts =
        [
            (DisplayLayout.Extend, "Str_Pc_LayoutExtend"), (DisplayLayout.Duplicate, "Str_Pc_LayoutDuplicate"),
            (DisplayLayout.FirstOnly, "Str_Pc_LayoutFirst"), (DisplayLayout.SecondOnly, "Str_Pc_LayoutSecond"),
        ];

        private readonly ComboBox _layouts, _screens, _sizes, _rates, _turns;
        private readonly Grid _layoutRow, _screenRow, _rateRow;
        private readonly DisplayMap _map;
        private readonly TextBlock _mapHint = Note("Str_Pc_ArrangeHint");
        private readonly StackPanel _mainRow, _together, _one, _keep, _settingRows = new();
        private readonly TextBlock _question = new() { FontSize = 13, TextWrapping = TextWrapping.Wrap };
        private readonly Button _goBack;
        private readonly DispatcherTimer _countdown = new() { Interval = TimeSpan.FromSeconds(1) };
        private readonly object _gate = new();
        private DisplaySettings? _settings;
        private State? _state;
        private string? _chosen;
        private ComboBox? _changed;   // gets the keyboard back once the question is answered
        private int _left;

        internal DisplayPage()
        {
            _layouts = Box<DisplayLayout>("DisplayLayout", layout =>
            {
                _changed = _layouts;
                Change(settings => settings.Try(layout));
            });
            _screens = Box<string>("Screen", Choose);
            _sizes = Box<(int, int)>("Resolution", size => Try(_sizes!, now => DisplaySettings.Resized(_state!.Modes, now, size)));
            _rates = Box<int>("RefreshRate", hertz => Try(_rates!, now => now with { Hertz = hertz }));
            _turns = Box<int>("Orientation", turn => Try(_turns!, now => DisplaySettings.Turned(now, turn)));
            _map = new DisplayMap(Choose, (screen, x, y) =>
            {
                _chosen = screen;
                Change(settings => settings.Move(screen, x, y));
            });
            _layoutRow = Row("Str_Pc_Layout", _layouts);
            _screenRow = Row("Str_Taskbar_WhichMonitor", _screens);
            _rateRow = Row("Str_Pc_RefreshRate", _rates);
            _mainRow = Buttons(Action("MakeMain", "Str_Pc_MakeMain", () =>
            {
                if (_state?.Screen is not { } screen) return;
                _chosen = screen.Id;
                Change(settings => settings.MakeMain(screen.Id));
            }));

            _mapHint.Margin = new Thickness(1, 0, 0, 6);
            _together = Section(null, _map, _mapHint, _layoutRow);
            _one = Section(null, _screenRow, Row("Str_Pc_Resolution", _sizes), _rateRow, Row("Str_Pc_Orientation", _turns), _mainRow);
            _settingRows.Children.Add(_together);
            _settingRows.Children.Add(_one);

            _question.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            AutomationProperties.SetLiveSetting(_question, AutomationLiveSetting.Polite);
            _goBack = Action("UndoDisplay", "Str_Pc_GoBack", () => Finish(keep: false));
            _keep = Section(null, _question, Buttons(Action("KeepDisplay", "Str_Pc_Keep", () => Finish(keep: true)), _goBack));
            _keep.Visibility = Visibility.Collapsed;
            var all = new StackPanel();
            all.Children.Add(_keep);   // on top, where the question is in view however short the window is
            all.Children.Add(_settingRows);
            all.Children.Add(NightCard());
            Children.Add(all);

            _countdown.Tick += (_, _) => { if (--_left > 0) Ask(); else Finish(keep: false); };
        }

        internal override string Id => "display";
        internal override string NameKey => "Str_Pc_DisplayPage";
        internal override int Glyph => 0xE7F4;
        internal override string WindowsPage => "display";

        internal override void Refresh() => Change(_ => true);

        /// <summary>A change nobody kept goes back with the tab, or it would stay until the next sign-in.</summary>
        internal override void Shutdown()
        {
            base.Shutdown();
            _countdown.Stop();
            lock (_gate) _settings?.GoBack();
        }

        private void Choose(string screen)
        {
            _chosen = screen;
            Refresh();
        }

        private void Try(ComboBox box, Func<DisplayMode, DisplayMode> change)
        {
            _changed = box;
            if (_state?.Screen is { } screen) Change(settings => settings.Try(screen.Id, change(screen.Mode)));
        }

        private void Finish(bool keep)
        {
            _countdown.Stop();
            Change(settings =>
            {
                if (keep) return settings.Keep();
                settings.GoBack();
                return true;
            });
        }

        private void Change(Func<DisplaySettings, bool> change)
        {
            string? chosen = _chosen;
            Run(() =>
            {
                lock (_gate)
                {
                    if (Closed) return true;
                    return change(_settings ??= new DisplaySettings(Store()));
                }
            },
            () =>
            {
                lock (_gate)
                {
                    var screens = _settings?.Screens() ?? [];
                    var screen = screens.FirstOrDefault(found => found.Id == chosen) ?? screens.FirstOrDefault(found => found.IsMain) ?? screens.FirstOrDefault();
                    return new State(screens, screen, screen == null ? [] : _settings!.Modes(screen.Id), _settings?.Layout(), _settings?.Waiting == true);
                }
            }, Show);
        }

        private void Show(State state)
        {
            _state = state;
            _settingRows.Visibility = Shown(state.Screen != null);
            if (state.Screen is not { } screen) return;

            var now = screen.Mode;
            bool several = state.Screens.Count > 1;
            _together.Visibility = Shown(several || state.Layout != null);
            _map.Visibility = _mapHint.Visibility = Shown(several);
            _map.Show(state.Screens, screen.Id, NameOf);
            _layoutRow.Visibility = Shown(state.Layout != null);
            Fill(_layouts, Layouts.Select(one => (Loc(one.Key), (object)one.Layout)), state.Layout);
            Fill(_screens, state.Screens.Select(found => (NameOf(found), (object)found.Id)), screen.Id);
            Fill(_sizes, DisplaySettings.Sizes(state.Modes, now).Select(size => (SizeText(size.Width, size.Height), (object)size)), (now.Width, now.Height));
            Fill(_rates, DisplaySettings.Rates(state.Modes, now).Select(hertz => (BidiText.Isolate(hertz + " Hz")!, (object)hertz)), now.Hertz);
            Fill(_turns, Enumerable.Range(0, 4).Select(turn => (Loc(DisplaySettings.TurnName(now, turn)), (object)turn)), now.Turn);
            _screenRow.Visibility = Shown(several);
            _rateRow.Visibility = Shown(now.Hertz > 1);   // 0 and 1 stand for whatever the hardware does
            _mainRow.Visibility = Shown(several && !screen.IsMain);

            bool answered = _keep.IsKeyboardFocusWithin && !state.Waiting;
            _settingRows.IsEnabled = !state.Waiting;
            _keep.Visibility = Shown(state.Waiting);
            if (answered) _changed?.Focus();
            if (!state.Waiting)
            {
                _countdown.Stop();
                return;
            }
            if (_countdown.IsEnabled) return;   // already asked, and the page is only being shown again
            _left = Seconds;
            _countdown.Start();
            Ask();
            _keep.UpdateLayout();
            _keep.BringIntoView();
            _goBack.Focus();   // a stray Enter undoes the change and can't keep it
        }

        /// <summary>Where night light's settings are kept, and what puts a change on the screens. Tests put their own here.</summary>
        internal static Func<string, string?> NightSaved { get; set; } = App.GetSetting;
        internal static Action<string, string> NightSave { get; set; } = App.SetSetting;
        internal static Action NightShow { get; set; } = () => NightLight.Apply(force: false);

        private CheckBox? _nightOn;
        private ComboBox? _nightFrom, _nightTo;
        private Slider? _warmth;
        private StackPanel? _nightRows;

        /// <summary>Night light: one switch, the hours it covers and how warm it gets, like Ubuntu's.</summary>
        private StackPanel NightCard()
        {
            void Save(string name, string value) { NightSave(name, value); NightShow(); ShowNight(); }
            _nightOn = Check("NightLight", "Str_Pc_NightLightOn", on => Save(NightLightPlan.OnSetting, on ? "1" : "0"));
            _nightFrom = Box<int>("NightFrom", hour => Save(NightLightPlan.FromSetting, hour.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            _nightTo = Box<int>("NightTo", hour => Save(NightLightPlan.ToSetting, hour.ToString(System.Globalization.CultureInfo.InvariantCulture)));
            // Left is cool and right is warm, so the slider runs on the warmth taken away from daylight.
            _warmth = Scale("NightWarmth", 0, (NightLightPlan.Daylight - NightLightPlan.Warmest) / 100,
                step => Save(NightLightPlan.WarmthSetting, (NightLightPlan.Daylight - step * 100).ToString(System.Globalization.CultureInfo.InvariantCulture)));
            _nightRows = new StackPanel();
            _nightRows.Children.Add(Row("Str_Pc_NightFrom", _nightFrom));
            _nightRows.Children.Add(Row("Str_Pc_NightTo", _nightTo));
            _nightRows.Children.Add(Row("Str_Pc_Warmth", _warmth));
            var card = Section("Str_Pc_NightLight", _nightOn, _nightRows);
            ShowNight();
            return card;
        }

        private void ShowNight()
        {
            var plan = NightLightPlan.Read(NightSaved);
            Put(_nightOn!, plan.On);
            _nightRows!.Visibility = Shown(plan.On);
            var hours = Enumerable.Range(0, 24).Select(hour => (BidiText.Isolate(DateTime.Today.AddHours(hour).ToString("t"))!, (object)hour)).ToList();
            Quietly(() =>
            {
                Fill(_nightFrom!, hours, plan.From);
                Fill(_nightTo!, hours, plan.To);
            });
            Put(_warmth!, (NightLightPlan.Daylight - plan.Warmth) / 100);
        }

        private void Ask() => _question.Text = string.Format(Loc("Str_Pc_KeepAsk"), _left);

        private static string NameOf(DisplayScreen screen)
            => string.Format(Loc(screen.IsMain ? "Str_Taskbar_MainMonitor" : "Str_Taskbar_Monitor"),
                screen.Id.TrimStart('\\', '.').Replace("DISPLAY", ""), SizeText(screen.Mode.Width, screen.Mode.Height));

        private static string SizeText(int width, int height) => BidiText.Isolate(width + " x " + height)!;
    }
}
