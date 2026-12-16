using System;
using System.Globalization;
using System.Threading;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

/// <summary>What the date and time boxes on the Time page accept before the clock is set.</summary>
public sealed class TimeTypingTests
{
    [Fact]
    public void EachBoxTakesItsOwnKindAndNoOther()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        try
        {
            // The PC's own patterns, and a looser way of writing the same thing.
            Assert.Equal(new DateTime(2026, 12, 16), TimePage.Parse("12/16/2026", "M/d/yyyy", time: false));
            Assert.Equal(new DateTime(2026, 12, 16), TimePage.Parse("December 16, 2026", "M/d/yyyy", time: false));
            Assert.Equal(new TimeSpan(14, 30, 0), TimePage.Parse("2:30 PM", "h:mm tt", time: true)?.TimeOfDay);
            Assert.Equal(new TimeSpan(14, 30, 0), TimePage.Parse("14:30", "h:mm tt", time: true)?.TimeOfDay);

            // A date typed in the time box is not midnight, and a time typed in the date box is not today.
            Assert.Null(TimePage.Parse("12/16/2026", "h:mm tt", time: true));
            Assert.Null(TimePage.Parse("2:30 PM", "M/d/yyyy", time: false));
            Assert.Null(TimePage.Parse("soon", "h:mm tt", time: true));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }
}
