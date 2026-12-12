using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>The bar's date and time, changed as the minute turns.</summary>
    internal sealed class BarClock : TextBlock
    {
        private readonly DispatcherTimer _timer = new();

        internal BarClock()
        {
            FontSize = 12;
            Margin = new Thickness(8, 0, 12, 0);
            VerticalAlignment = VerticalAlignment.Center;
            FlowDirection = FlowDirection.LeftToRight;   // ISO reads left to right in every language
            SetResourceReference(ForegroundProperty, "TextBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");
            AutomationProperties.SetAutomationId(this, "BarClock");
            _timer.Tick += (_, _) => Tick();
            Loaded += (_, _) => Tick();
            Unloaded += (_, _) => _timer.Stop();
        }

        private void Tick()
        {
            var now = DateTime.Now;
            Text = DisplayTime.Minutes(now);
            _timer.Interval = UntilNextMinute(now);
            _timer.Start();
        }

        /// <summary>Asked for again every minute, so a clock Windows corrects, or a PC that slept, is
        /// right again within one.</summary>
        internal static TimeSpan UntilNextMinute(DateTime now)
            => TimeSpan.FromMilliseconds(60000 - (now.Second * 1000 + now.Millisecond) + 20);
    }
}
