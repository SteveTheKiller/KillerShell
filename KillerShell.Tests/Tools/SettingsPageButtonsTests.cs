using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A Settings page fills its main button with the accent and shows its others gray, one filled button at a time.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class SettingsPageButtonsTests
{
    [Fact]
    public Task APageFillsOneButtonAtATime() => RuntimeComponentProcess.Run(nameof(SettingsPageButtonsScenario), 240000);
}

public static class SettingsPageButtonsScenario
{
    public static void Run() => SettingsSidebarScenario.With(() =>
    {
        bool draw = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"));
        foreach (var theme in draw ? new[] { Theme.Dark, Theme.Light, Theme.TrashPolka, Theme.SE98 } : [Theme.Dark])
        {
            ThemeManager.LoadDict(theme, Accent.Blue);
            // Installing beats checking, and so does restarting.
            foreach (var (state, filled) in new[] { ("uptodate", "CheckUpdates"), ("waiting", "InstallAll"), ("restart", "RestartForUpdates") })
            {
                using var windows = new UpdatesStandIn();
                UpdatePage.Store = () => windows;
                var look = new SettingsLook("update");
                windows.Bring(look, state);
                Assert.Equal((state, filled), (state, Filled(look)));
                if (draw) look.Save($"buttons-update-{state}-{theme}");
                look.Close();
            }
            using var bluetooth = new BluetoothDevicesStandIn();
            BluetoothPage.Store = () => bluetooth;
            var devices = new SettingsLook("bluetooth");
            bluetooth.Bring(devices, "devices");
            Assert.Equal("BluetoothLook", Filled(devices));   // and not the button that each device has
            if (draw) devices.Save($"buttons-bluetooth-{theme}");
            devices.Close();
        }
    });

    /// <summary>The page's filled buttons, which are to be one at the most. Every other button with words is gray.</summary>
    private static string Filled(SettingsLook look)
    {
        Style main = (Style)Application.Current.FindResource("PrimaryButton"), gray = (Style)Application.Current.FindResource("SurfaceButton");

        var buttons = MenuBarTabBlendScenario.Descendants<Button>(look.Page).Where(Shown).Where(button => AutomationProperties.GetAutomationId(button).Length > 0).ToList();
        Assert.NotEmpty(buttons);
        Assert.All(buttons, button => Assert.True(button.Style == main || button.Style == gray, AutomationProperties.GetAutomationId(button) + " is neither filled nor gray."));
        return string.Join(" ", buttons.Where(button => button.Style == main).Select(AutomationProperties.GetAutomationId));

        bool Shown(FrameworkElement part)
        {
            for (DependencyObject at = part; at != null && at != look.Page; at = System.Windows.Media.VisualTreeHelper.GetParent(at))
                if (at is UIElement { Visibility: not Visibility.Visible }) return false;
            return true;
        }
    }
}
