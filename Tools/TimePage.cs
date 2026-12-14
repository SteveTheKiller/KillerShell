using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The PC's date and time, and the time zone and formats they are shown in.</summary>
    internal sealed class TimePage : PcPage
    {
        /// <summary>Where the time zones come from. Tests put their own here.</summary>
        internal static Func<ITimeZones> Zones { get; set; } = () => new WindowsTimeZones();

        /// <summary>Where the date and time formats come from. Tests put their own here.</summary>
        internal static Func<IClockFormats> Formats { get; set; } = () => new WindowsClockFormats();

        private sealed record State(IReadOnlyList<TimeZoneChoice> All, string Current, string Date, string Time);

        private readonly TextBlock _clock = new() { FontSize = 20, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        private readonly ComboBox _zones, _dates, _times;
        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
        private ITimeZones? _windows;
        private IClockFormats? _formats;

        internal TimePage()
        {
            _clock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _zones = Box<string>("TimeZone", id => Change((zones, _) => zones.Set(id)));
            _dates = Box<string>("DateFormat", pattern => Change((_, formats) => formats.SetDate(pattern)));
            _times = Box<string>("TimeFormat", pattern => Change((_, formats) => formats.SetTime(pattern)));
            Children.Add(_clock);
            Children.Add(Stacked("Str_Pc_TimeZone", _zones));
            Children.Add(Stacked("Str_Pc_DateFormat", _dates));
            Children.Add(Stacked("Str_Pc_TimeFormat", _times));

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
            Change((_, _) => true);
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

        private void Tick() => _clock.Text = BidiText.Date(ClockFormats.Seconds(DateTime.Now));

        private void Change(Func<ITimeZones, IClockFormats, bool> change)
            => Run(() => change(_windows ??= Zones(), _formats ??= Formats()),
                () => new State(_windows!.All(), _windows.Current(), _formats!.Date(), _formats.Time()), Show);

        private void Show(State state)
        {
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
