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
/// Accent text already on screen gets its gray outline when the theme changes to Light with Yellow or Orange
/// (Controls/AccentShadow.cs), and loses it when the theme changes away. The text sits in a real window, because
/// a theme change only reaches the elements of the application's windows.
/// </summary>
[Trait("Category", "Window")]
public sealed class AccentOutlineSwitchTests
{
    [Fact]
    public Task TextAlreadyOnScreenIsOutlinedAfterTheSwitch() => RuntimeComponentProcess.Run(nameof(AccentOutlineSwitchScenario));
}

public static class AccentOutlineSwitchScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        AccentShadow.Initialize();
        foreach (var accent in new[] { Accent.Yellow, Accent.Orange })
        {
            Switch(app, Theme.Dark, Accent.Green);
            var panel = new StackPanel();
            var window = new Window { Width = 200, Height = 100, Left = -24000, Top = -24000, ShowActivated = false, ShowInTaskbar = false, Content = panel };
            var before = Add(panel);
            window.Show();
            Settle(app);
            Assert.Null(before.Effect);

            Switch(app, Theme.Light, accent);
            Assert.Equal(((SolidColorBrush)app.FindResource("PrimaryBrush")).Color, ((SolidColorBrush)before.Foreground).Color);
            var after = Add(panel);
            Settle(app);
            Assert.True(after.Effect != null, $"Light {accent}: text created after the switch has no outline");
            Assert.True(before.Effect != null, $"Light {accent}: text already on screen has no outline");

            Switch(app, Theme.Dark, Accent.Green);
            Assert.True(before.Effect == null, $"Light {accent}: the outline stayed after switching back to Dark");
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
        var text = new TextBlock { Text = "Accent" };
        text.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
        panel.Children.Add(text);
        return text;
    }
}
