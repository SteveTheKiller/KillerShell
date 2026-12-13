using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using Microsoft.Win32;

namespace KillerShell.Tools
{
    /// <summary>The PC's date and time, and the time zone they are shown in.</summary>
    internal sealed class TimePage : PcPage
    {
        /// <summary>Where the time zones come from. Tests put their own here.</summary>
        internal static Func<ITimeZones> Zones { get; set; } = () => new WindowsTimeZones();

        private sealed record State(IReadOnlyList<TimeZoneChoice> All, string Current);

        private readonly TextBlock _clock = new() { FontSize = 20, FlowDirection = FlowDirection.LeftToRight, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 8) };
        private readonly ComboBox _zones;
        private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(1) };
        private ITimeZones? _windows;

        internal TimePage()
        {
            _clock.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _zones = Box<string>("TimeZone", id => Change(zones => zones.Set(id)));
            Children.Add(_clock);
            Children.Add(Stacked("Str_Pc_TimeZone", _zones));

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
            Change(_ => true);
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
            if (on) SystemEvents.TimeChanged += Changed;
            else SystemEvents.TimeChanged -= Changed;
        }

        private void Changed(object? sender, EventArgs e)
        {
            TimeZoneInfo.ClearCachedData();   // .NET keeps the zone it started with until it is told to look again
            Dispatcher.BeginInvoke(new Action(() => { if (!Closed) Refresh(); }));
        }

        private void Tick() => _clock.Text = DisplayTime.Seconds(DateTime.Now);

        private void Change(Func<ITimeZones, bool> change)
            => Run(() => change(_windows ??= Zones()), () => new State(_windows!.All(), _windows.Current()), Show);

        private void Show(State state)
        {
            Fill(_zones, state.All.Select(zone => (BidiText.Isolate(zone.Name)!, (object)zone.Id)), state.Current);
            for (int i = 0; i < state.All.Count; i++) TextSearch.SetText((ComboBoxItem)_zones.Items[i], state.All[i].Place);
            Tick();
        }
    }
}
