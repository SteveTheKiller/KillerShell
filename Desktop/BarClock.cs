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

        /// <summary>What time it is, which a test decides for itself.</summary>
        internal Func<DateTime> Now { private get; set; } = () => DateTime.Now;

        /// <summary>The date and time the clock shows, whatever face it has.</summary>
        internal string Text { get; private set; } = "";

        internal BarClock()
        {
            HorizontalContentAlignment = HorizontalAlignment.Center;
            SetResourceReference(StyleProperty, "BarButton");
            AutomationProperties.SetAutomationId(this, "BarClock");
            void Open() => BarCard.Open(this, _shape, opened => TrayMenus.Clock(opened, BidiText.Date(ClockFormats.Minutes(DateTime.Now, _shape.ClockDate, _shape.ClockTime))!), _shape.AtEnd(BarPart.Clock));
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
                // At either end of a bar that fills its edge, the text stays off the corner of the screen. A dock has
                // room of its own at its ends.
                int at = value.Dock ? -1 : Array.IndexOf(value.Parts, BarPart.Clock);
                double first = at == 0 ? 6 : 2, last = at == value.Parts.Length - 1 ? 6 : 2;
                Margin = value.Upright ? new Thickness(2, first, 2, last) : new Thickness(first, 2, last, 2);
                Padding = value.Upright ? new Thickness(0, 6, 0, 6) : new Thickness(6, 0, 6, 0);
                if (changed && IsLoaded) Tick();
                else Show(Now());
            }
        }

        private void Show(DateTime now)
        {
            string whole = ClockFormats.Minutes(now, _shape.ClockDate, _shape.ClockTime), marked = BidiText.Date(whole)!;
            // On a short bar the clock gets less than it wants (BarRow), and shrinks.
            Content = new Viewbox { Child = ClockFace.Build(_shape, now), StretchDirection = StretchDirection.DownOnly };
            // A face that leaves out the date, or a narrow bar, has it all under the pointer.
            ToolTip = _shape.Upright || _shape.ClockStyle is ClockFace.Led or ClockFace.Flip ? marked : null;
            Text = _shape.Upright ? ClockFormats.Narrow(now, _shape.ClockDate, _shape.ClockTime) : marked;
            AutomationProperties.SetName(this, whole);
        }

        /// <summary>A face with seconds, or a dial's hands, moves every second; the rest when the minute turns.</summary>
        private bool EverySecond => _shape.ClockSeconds;

        private void Tick()
        {
            var now = Now();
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
