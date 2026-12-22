using System;
using System.Threading;
using System.Windows;
using System.Windows.Media;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A window dragged to a monitor with another scale keeps its size in units, so nothing but the scale
/// tells the terminal to fit its character grid to the new screen's pixels.</summary>
public sealed class TerminalScaleChangeTests
{
    [Theory]
    [InlineData(1.25)]
    [InlineData(1.5)]
    [InlineData(1.75)]
    public void EveryColumnStaysOnAWholePixelAfterTheScaleChanges(double scale)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var terminal = new TerminalControl(TerminalSkin.Default);
                foreach (double size in new[] { 11.0, 12, 13, 14, 15 })
                {
                    VisualTreeHelper.SetRootDpi(terminal, new DpiScale(1, 1));
                    terminal.SetFontSize(size);
                    terminal.Measure(new Size(900, 500));
                    terminal.Arrange(new Rect(0, 0, 900, 500));

                    VisualTreeHelper.SetRootDpi(terminal, new DpiScale(scale, scale));

                    double column = (terminal.WidthForColumns(1) - terminal.WidthForColumns(0)) * scale;
                    Assert.True(column > 1 && Math.Abs(column - Math.Round(column)) < 0.001, $"{size} at {scale}: a column is {column} pixels");
                }
            }
            catch (Exception error) { failure = error; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure != null) throw new Xunit.Sdk.XunitException(failure.ToString());
    }
}
