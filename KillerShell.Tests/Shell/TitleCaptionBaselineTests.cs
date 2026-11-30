using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The caption beside the wordmark ("Text Editor") sits on the baseline of "Killer". KillerShell lifts its
// wordmark 2px above KillerPDF's (MainWindow.xaml), so the caption has to rise with it, or it reads 2px low.
// On 98SE the wordmark is collapsed and the caption stays where the theme puts it.
[Trait("Category", "Window")]
public sealed class TitleCaptionBaselineTests
{
    [Fact]
    public Task CaptionRisesWithTheWordmark()
        => RuntimeComponentProcess.Run(nameof(TitleCaptionBaselineScenario));
}

public static class TitleCaptionBaselineScenario
{
    // KillerPDF's wordmark offset, which the shared FileNameTransform is tuned against.
    private const double KillerPdfWordmarkY = -5;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var logo = (FrameworkElement)window.FindName("LogoBar");
        var host = (ContentControl)window.FindName("TitleContextHost");

        foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            window.UpdateLayout();
            double lift = logo.IsVisible ? logo.RenderTransform.Value.OffsetY - KillerPdfWordmarkY : 0;
            if (theme != Theme.SE98) Assert.Equal(-2.0, lift);
            Assert.Equal(lift, host.RenderTransform.Value.OffsetY);
        }
    }
}
