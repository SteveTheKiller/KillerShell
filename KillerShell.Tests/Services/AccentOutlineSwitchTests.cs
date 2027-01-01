using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using KillerFamily.Theming;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// Accent text already on screen turns dark, without an outline, when the theme changes to Light, and a heading gets its
/// marker stroke (Controls/Marker.cs) and loses it when the theme changes to 98SE, the one without strokes. The text sits in a real window, because
/// a theme change only reaches the elements of the application's windows.
/// </summary>
[Trait("Category", "Window")]
public sealed class AccentOutlineSwitchTests
{
    [Fact]
    public Task AHeadingAlreadyOnScreenGetsItsStrokeAfterTheSwitch() => RuntimeComponentProcess.Run(nameof(AccentOutlineSwitchScenario));
}

public static class AccentOutlineSwitchScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        AccentShadow.Initialize();
        foreach (var accent in new[] { Accent.Yellow, Accent.Orange })
        {
            Switch(app, Theme.SE98, Accent.Green);
            var panel = new StackPanel();
            var window = new Window { Width = 200, Height = 100, Left = -24000, Top = -24000, ShowActivated = false, ShowInTaskbar = false, Content = panel };
            var before = Add(panel);
            window.Show();
            Settle(app);
            Assert.Null(before.Background);

            Switch(app, Theme.Light, accent);
            Assert.Equal(Color.FromRgb(0x1A, 0x1A, 0x1A), ((SolidColorBrush)before.Foreground).Color);   // a stroke's letters have Light's text color
            var after = Add(panel);
            Settle(app);
            Assert.Null(before.Effect);
            Assert.True(after.Background != null, $"Light {accent}: a heading created after the switch has no stroke");
            Assert.True(before.Background != null, $"Light {accent}: a heading already on screen has no stroke");

            Switch(app, Theme.SE98, Accent.Green);
            Assert.True(before.Background == null, $"Light {accent}: the stroke stayed after switching back to 98SE");
            window.Close();
        }
    }

    private static void Switch(Application app, Theme theme, Accent accent)
    {
        ThemeManager.LoadDict(theme, accent);
        Settle(app);
    }

    private static void Settle(Application app) => app.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

    private static TextBlock Add(Panel panel)
    {
        var text = new TextBlock { Text = "Accent", FontSize = 18 };
        Marker.SetEnabled(text, true);
        text.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
        panel.Children.Add(text);
        return text;
    }
}
