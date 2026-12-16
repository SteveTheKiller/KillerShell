using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The bar's date and time, changed as the minute turns. An upright bar has room for the time
    /// over the month and day, and its tooltip has the whole date. Either click opens its card (TrayMenus.cs).</summary>
    internal sealed class BarClock : Button
    {
        private readonly DispatcherTimer _timer = new();
        private BarShape _shape = null!;

        /// <summary>The date and time the clock shows, whatever face it has.</summary>
        internal string Text { get; private set; } = "";

        internal BarClock()
        {
            HorizontalContentAlignment = HorizontalAlignment.Center;
            SetResourceReference(StyleProperty, "BarButton");
            AutomationProperties.SetAutomationId(this, "BarClock");
            void Open() => BarCard.Open(this, _shape, opened => TrayMenus.Clock(opened, BidiText.Date(ClockFormats.Minutes(DateTime.Now, _shape.ClockDate, _shape.ClockTime))!), atEnd: true);
            Click += (_, _) => Open();
            BarCard.OnRightClick(this, Open);
            _timer.Tick += (_, _) => Tick();
            Loaded += (_, _) =>
            {
                ClockFormats.Changed -= Changed;   // a bar can be loaded twice without being unloaded
                ClockFormats.Changed += Changed;
                Tick();
            };
            Unloaded += (_, _) =>
            {
                ClockFormats.Changed -= Changed;
                _timer.Stop();
            };
        }

        private void Changed() => Dispatcher.BeginInvoke(new Action(() =>
        {
            if (!IsLoaded) return;
            ClockFormats.LookAgain();
            Tick();
        }));

        internal BarShape Shape
        {
            set
            {
                bool changed = _shape is null || _shape.ClockSeconds != value.ClockSeconds || _shape.ClockStyle != value.ClockStyle;
                _shape = value;
                // The text stays where it was before the clock had a face to show under the pointer.
                Margin = value.Upright ? new Thickness(2, 2, 2, 6) : new Thickness(2, 2, 6, 2);
                Padding = value.Upright ? new Thickness(0, 6, 0, 6) : new Thickness(6, 0, 6, 0);
                if (changed && IsLoaded) Tick();
                else Show(DateTime.Now);
            }
        }

        private void Show(DateTime now)
        {
            string whole = ClockFormats.Minutes(now, _shape.ClockDate, _shape.ClockTime), marked = BidiText.Date(whole)!;
            double room = (_shape.Upright ? _shape.Size - 4 : _shape.Size) - 10;
            Content = ClockFace.Build(_shape, now, room);
            // A face that leaves out the date, or a narrow bar, has it all under the pointer.
            ToolTip = _shape.Upright || _shape.ClockStyle is ClockFace.Led or ClockFace.Flip ? marked : null;
            Text = _shape.Upright ? ClockFormats.Narrow(now, _shape.ClockDate, _shape.ClockTime) : marked;
            AutomationProperties.SetName(this, whole);
        }

        /// <summary>A face with seconds, or a dial's hands, moves every second; the rest when the minute turns.</summary>
        private bool EverySecond => _shape.ClockSeconds;

        private void Tick()
        {
            var now = DateTime.Now;
            Show(now);
            _timer.Interval = EverySecond ? TimeSpan.FromMilliseconds(1000 - now.Millisecond + 20) : UntilNextMinute(now);
            _timer.Start();
        }

        /// <summary>Asked for again every minute, so a clock Windows corrects, or a PC that slept, is
        /// right again within one.</summary>
        internal static TimeSpan UntilNextMinute(DateTime now)
            => TimeSpan.FromMilliseconds(60000 - (now.Second * 1000 + now.Millisecond) + 20);
    }
}
