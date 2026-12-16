using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The PC's date and time, whether Windows keeps it right, and the time zone and formats it is shown in.</summary>
    internal sealed class TimePage : PcPage
    {
        /// <summary>Where the time zones come from. Tests put their own here.</summary>
        internal static Func<ITimeZones> Zones { get; set; } = () => new WindowsTimeZones();

        /// <summary>Where the date and time formats come from. Tests put their own here.</summary>
        internal static Func<IClockFormats> Formats { get; set; } = () => new WindowsClockFormats();

        /// <summary>What sets the clock. Tests put their own here.</summary>
        internal static Func<ITimeSync> Sync { get; set; } = () => new WindowsTimeSync();

        private sealed record State(IReadOnlyList<TimeZoneChoice> All, string Current, string Date, string Time, TimeSyncState Sync);

        private readonly TextBlock _clock = new() { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 2, 0, 4) };
        private readonly TextBlock _policy = Note("Str_Pc_Policy");
        private readonly CheckBox _automatic;
        private readonly Button _set;
        private readonly StackPanel _syncRow;
        private readonly TextBox _date = Field("ClockDate"), _time = Field("ClockTime");
        private readonly Grid _setRow;
        private readonly ComboBox _zones, _dates, _times;
        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
        private ITimeZones? _windows;
        private IClockFormats? _formats;
        private ITimeSync? _sync;
        private State? _state;

        internal TimePage()
        {
            _clock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _automatic = Check("TimeAutomatic", "Str_Pc_TimeAuto", on => Change((_, _, sync) => sync.SetAutomatic(on)));
            _syncRow = Buttons(Action("TimeSyncNow", "Str_Pc_SyncNow", () => Change((_, _, sync) => sync.SyncNow())));
            _set = Action("ClockSet", "Str_Card_Save", () =>
            {
                if (Typed() is not { } time) return;
                if (_time.Text == _followed) time = time.Date + DateTime.Now.TimeOfDay;   // only the date was changed
                Change((_, _, sync) => sync.SetClock(time));
            });

            var typed = new Grid();
            foreach (var (part, width) in new (FrameworkElement, GridLength)[] { (_date, new GridLength(1.2, GridUnitType.Star)), (_time, new GridLength(1, GridUnitType.Star)), (_set, GridLength.Auto) })
            {
                if (part != _date) part.Margin = new Thickness(8, 0, 0, 0);
                SetColumn(part, typed.ColumnDefinitions.Count);
                typed.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
                typed.Children.Add(part);
            }
            _setRow = Row("Str_Pc_SetClock", typed);
            foreach (var field in new[] { _date, _time })
            {
                field.FlowDirection = FlowDirection.LeftToRight;
                field.TextChanged += (_, _) => _set.IsEnabled = Typed() != null;
                field.SetBinding(AutomationProperties.NameProperty, new Binding { Path = new PropertyPath(AutomationProperties.NameProperty), Source = typed });
            }

            _zones = Box<string>("TimeZone", id => Change((zones, _, _) => zones.Set(id)));
            _dates = Box<string>("DateFormat", pattern => Change((_, formats, _) => formats.SetDate(pattern)));
            _times = Box<string>("TimeFormat", pattern => Change((_, formats, _) => formats.SetTime(pattern)));
            var all = new StackPanel();
            all.Children.Add(Section(null, _clock, _automatic, _syncRow, _setRow, _policy));
            all.Children.Add(Section(null, Stacked("Str_Pc_TimeZone", _zones), Row("Str_Pc_DateFormat", _dates), Row("Str_Pc_TimeFormat", _times)));
            Children.Add(all);

            _tick.Tick += (_, _) => Tick();
            IsVisibleChanged += (_, _) => Watch(IsVisible && !Closed);
        }

        internal override string Id => "time";
        internal override string NameKey => "Str_Pc_Time";
        internal override int Glyph => 0xE823;
        internal override string WindowsPage => "dateandtime";

        internal override void Refresh()
        {
            Tick();
            Change((_, _, _) => true);
        }

        internal override void Shutdown()
        {
            base.Shutdown();
            Watch(false);
        }

        private void Watch(bool on)
        {
            if (_tick.IsEnabled == on) return;
            _tick.IsEnabled = on;
            if (on) ClockFormats.Changed += Changed;
            else ClockFormats.Changed -= Changed;
        }

        private void Changed() => Dispatcher.BeginInvoke(new Action(() => { if (!Closed) Refresh(); }));

        private void Tick()
        {
            var now = DateTime.Now;
            _clock.Text = BidiText.Date(ClockFormats.Seconds(now));
            // The boxes follow the clock until someone types in them.
            if (_state == null || _setRow.IsKeyboardFocusWithin || !_untouched) return;
            _followed = now.ToString(_state.Time, CultureInfo.CurrentCulture);
            (_date.Text, _time.Text) = (now.ToString(_state.Date, CultureInfo.CurrentCulture), _followed);
            _untouched = true;
        }

        private bool _untouched = true;
        private string _followed = "";   // the time last copied into its box from the clock

        /// <summary>The date and time in the boxes, written the way the PC shows them, or nothing when they aren't one.</summary>
        private DateTime? Typed()
        {
            if (_setRow.IsKeyboardFocusWithin) _untouched = false;
            return _state != null && Parse(_date.Text, _state.Date, time: false) is { } date && Parse(_time.Text, _state.Time, time: true) is { } time ? date.Date + time.TimeOfDay : null;
        }

        /// <summary>A date or a time as typed: in the PC's own pattern, or failing that any way the language writes one.
        /// A date in the time box, or a time in the date box, is no answer, so the clock is never set to midnight by mistake.</summary>
        internal static DateTime? Parse(string text, string pattern, bool time)
        {
            if (DateTime.TryParseExact(text.Trim(), pattern, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces, out var exact)) return exact;
            if (!DateTime.TryParse(text, CultureInfo.CurrentCulture, DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.NoCurrentDateDefault, out var close)) return null;
            bool hasDate = close.Date != DateTime.MinValue.Date;
            return time ? (hasDate ? null : close) : (hasDate && close.TimeOfDay == TimeSpan.Zero ? close : null);
        }

        private void Change(Func<ITimeZones, IClockFormats, ITimeSync, bool> change)
            => Run(() => change(_windows ??= Zones(), _formats ??= Formats(), _sync ??= Sync()),
                () => new State(_windows!.All(), _windows.Current(), _formats!.Date(), _formats.Time(), _sync!.Read()), Show);

        private void Show(State state)
        {
            _state = state;
            _automatic.IsChecked = state.Sync != TimeSyncState.Off;
            _automatic.IsEnabled = state.Sync != TimeSyncState.Managed;
            _policy.Visibility = Shown(state.Sync == TimeSyncState.Managed);
            _syncRow.Visibility = Shown(state.Sync == TimeSyncState.On);
            _setRow.Visibility = Shown(state.Sync == TimeSyncState.Off);
            if (!_setRow.IsKeyboardFocusWithin) _untouched = true;

            Fill(_zones, state.All.Select(zone => (BidiText.Isolate(zone.Name)!, (object)zone.Id)), state.Current);
            for (int i = 0; i < state.All.Count; i++) TextSearch.SetText((ComboBoxItem)_zones.Items[i], state.All[i].Place);
            ClockFormats.LookAgain();
            var region = CultureInfo.CurrentCulture;
            Fill(_dates, ClockFormats.DateChoices(state.Date, region).Select(one => (BidiText.Date(one.Name)!, (object)one.Pattern)), state.Date);
            Fill(_times, ClockFormats.TimeChoices(state.Time, region).Select(one => (BidiText.Date(one.Name)!, (object)one.Pattern)), state.Time);
            Tick();
        }
    }
}
