using System;
using System.Globalization;
using System.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>The taskbar's own choices: names on its buttons, a theme, and how its clock reads.</summary>
public sealed class BarLookTests
{
    private static Func<string, string?> Saved(string name, string? value) => asked => asked == name ? value : null;

    [Theory]
    [InlineData(null, true)]
    [InlineData("1", true)]
    [InlineData("0", false)]
    public void NamesShowUntilTheyAreTurnedOff(string? saved, bool names)
        => Assert.Equal(names, BarShape.Read(Saved("TaskbarNames", saved)).Names);

    [Theory]
    [InlineData(null, "Dark")]
    [InlineData("", "Dark")]
    [InlineData("Blood", "Blood")]
    public void TheBarWearsItsOwnThemeOnceOneIsChosen(string? own, string seen)
        => Assert.Equal(seen, BarAccent.Read("Theme", name => name == "Theme" ? "Dark" : name == "TaskbarTheme" ? own : null));

    [Fact]
    public void TheClockCanReadUnlikeWindows()
    {
        var before = Thread.CurrentThread.CurrentCulture;
        Thread.CurrentThread.CurrentCulture = new CultureInfo("en-US", false);
        try
        {
            var afternoon = new DateTime(2026, 12, 14, 13, 5, 9);
            Assert.Equal("14.12.2026 13:05", ClockFormats.Minutes(afternoon, "dd.MM.yyyy", "HH:mm"));
            Assert.Equal("12/14/2026 13:05", ClockFormats.Minutes(afternoon, "", "HH:mm"));
            Assert.Equal("13:05\n14.12", ClockFormats.Narrow(afternoon, "dd.MM.yyyy", "HH:mm"));
        }
        finally { Thread.CurrentThread.CurrentCulture = before; }
    }
}
