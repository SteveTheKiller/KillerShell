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
    /// over the month and day, and its tooltip has the whole date. Either click opens its card (TrayMenus.cs).</summary>
    internal sealed class BarClock : Button
    {
        private readonly DispatcherTimer _timer = new();
        private readonly TextBlock _text = new()
        {
            TextAlignment = TextAlignment.Center,
            FlowDirection = FlowDirection.LeftToRight,   // ISO reads left to right in every language
        };
        private BarShape _shape = null!;

        internal string Text => _text.Text;

        internal BarClock()
        {
            Content = _text;
            HorizontalContentAlignment = HorizontalAlignment.Center;
            SetResourceReference(StyleProperty, "BarButton");
            AutomationProperties.SetAutomationId(this, "BarClock");
            void Open() => BarCard.Open(this, _shape, opened => TrayMenus.Clock(opened, DisplayTime.Minutes(DateTime.Now)), atEnd: true);
            Click += (_, _) => Open();
            BarCard.OnRightClick(this, Open);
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
                _text.FontSize = value.Upright && value.Size < BarShape.FirstSize ? 11 : value.TextSize;
                // The text stays where it was before the clock had a face to show under the pointer.
                Margin = value.Upright ? new Thickness(2, 2, 2, 6) : new Thickness(2, 2, 6, 2);
                Padding = value.Upright ? new Thickness(0, 6, 0, 6) : new Thickness(6, 0, 6, 0);
                Show(DateTime.Now);
            }
        }

        private void Show(DateTime now)
        {
            string whole = DisplayTime.Minutes(now);
            _text.Text = _shape.Upright ? now.ToString("HH:mm\nMM-dd", CultureInfo.InvariantCulture) : whole;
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
