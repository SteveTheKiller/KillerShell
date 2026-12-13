using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using Microsoft.Win32;

namespace KillerShell.Desktop
{
    /// <summary>The bar's date and time, changed as the minute turns. An upright bar has room for the time
    /// over the month and day, and its tooltip has the whole date.</summary>
    internal sealed class BarClock : TextBlock
    {
        private readonly DispatcherTimer _timer = new();
        private BarShape _shape = null!;

        internal BarClock()
        {
            VerticalAlignment = VerticalAlignment.Center;
            HorizontalAlignment = HorizontalAlignment.Center;
            TextAlignment = TextAlignment.Center;
            FlowDirection = FlowDirection.LeftToRight;   // ISO reads left to right in every language
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            AutomationProperties.SetAutomationId(this, "BarClock");
            _timer.Tick += (_, _) => Tick();
            Loaded += (_, _) =>
            {
                SystemEvents.TimeChanged -= Changed;   // a bar can be loaded twice without being unloaded
                SystemEvents.TimeChanged += Changed;
                Tick();
            };
            Unloaded += (_, _) =>
            {
                SystemEvents.TimeChanged -= Changed;
                _timer.Stop();
            };
        }

        /// <summary>The clock was set or the time zone changed. .NET keeps the zone it started with until it is told to look again.</summary>
        private void Changed(object? sender, EventArgs e)
        {
            TimeZoneInfo.ClearCachedData();
            Dispatcher.BeginInvoke(new Action(() => { if (IsLoaded) Tick(); }));
        }

        internal BarShape Shape
        {
            set
            {
                _shape = value;
                FontSize = value.Upright && value.Size < BarShape.FirstSize ? 11 : value.TextSize;
                Margin = value.Upright ? new Thickness(0, 8, 0, 12) : new Thickness(8, 0, 12, 0);
                Show(DateTime.Now);
            }
        }

        private void Show(DateTime now)
        {
            string whole = DisplayTime.Minutes(now);
            Text = _shape.Upright ? now.ToString("HH:mm\nMM-dd", CultureInfo.InvariantCulture) : whole;
            ToolTip = _shape.Upright ? whole : null;
            AutomationProperties.SetName(this, whole);
        }

        private void Tick()
        {
            var now = DateTime.Now;
            Show(now);
            _timer.Interval = UntilNextMinute(now);
            _timer.Start();
        }

        /// <summary>Asked for again every minute, so a clock Windows corrects, or a PC that slept, is
        /// right again within one.</summary>
        internal static TimeSpan UntilNextMinute(DateTime now)
            => TimeSpan.FromMilliseconds(60000 - (now.Second * 1000 + now.Millisecond) + 20);
    }
}
