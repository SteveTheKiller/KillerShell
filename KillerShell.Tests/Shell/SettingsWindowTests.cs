using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SettingsWindowTests
{
    [Fact]
    public Task EveryWayInOpensTheSameWindowOnItsOwnTab() => RuntimeComponentProcess.Run(nameof(SettingsWindowScenario), 120000);
}

/// <summary>KillerShell's own settings and Windows' share one window. With KILLERSHELL_UI_EVIDENCE set, it is saved in a few themes and sizes.</summary>
public static class SettingsWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        var window = fixture.Window;

        window.ShowAppSettings();
        var dialog = MainWindow.PcSettingsWindow!;
        ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
        dialog.UpdateLayout();
        Assert.Equal("General", Open(dialog));
        Assert.Equal((true, false, true, false), Halves(dialog));
        Assert.Equal(["KillerShell", "Windows"], dialog.SettingsTabs.Children.OfType<TextBlock>().Select(heading => heading.Text));
        Save(dialog, "settings-general");

        // PC Settings is the same window, on its Windows half.
        window.OpenPcSettings("sound");
        dialog.UpdateLayout();
        Assert.Same(dialog, MainWindow.PcSettingsWindow);
        Assert.Equal(("System", "sound"), (Open(dialog), dialog.Settings.Page.Id));
        Assert.Equal((false, true, false, true), Halves(dialog));
        ShellWindowFixture.PumpUntil(() => dialog.Settings.Page.IsVisible);
        Save(dialog, "settings-sound");

        // The taskbar's own way in, then each half back to where it was left.
        window.ShowAppSettings(MainWindow.TaskbarSettingsTab);
        Assert.Equal("Taskbar", Open(dialog));
        window.OpenPcSettings();
        Assert.Equal(("System", "sound"), (Open(dialog), dialog.Settings.Page.Id));
        window.ShowAppSettings();
        Assert.Equal("Taskbar", Open(dialog));

        // The page that is already current opens too, when KillerShell's tabs were showing.
        window.OpenPcSettings("sound");
        Assert.Equal(("System", (false, true, false, true)), (Open(dialog), Halves(dialog)));

        // The main window is usable beside it, so a new language and theme reach it while it is open, and choose nothing.
        dialog.BarLookTab.IsChecked = true;
        int edge = dialog.TaskbarEdge.SelectedIndex;
        string? saved = App.GetSetting(BarShape.EdgeSetting);
        LocaleManager.Apply(Locale.De);
        window.RelocalizeDynamicUi();
        ThemeManager.Apply(Theme.Light);
        Views.Pump(200);
        dialog.UpdateLayout();
        Assert.Equal((edge, 4, MainWindow.LocStatic("Str_Taskbar_Bottom")),
            (dialog.TaskbarEdge.SelectedIndex, dialog.TaskbarEdge.Items.Count, (string)((ComboBoxItem)dialog.TaskbarEdge.Items[0]).Content));
        Assert.Equal((3, 4), (dialog.MotionLevel.Items.Count, dialog.TaskbarParts.Items.Count));
        Assert.Equal(saved, App.GetSetting(BarShape.EdgeSetting));
        Save(dialog, "settings-german");

        // As narrow as it goes, nothing runs past its side.
        dialog.Width = dialog.MinWidth;
        dialog.Height = dialog.MinHeight;
        foreach (var tab in dialog.SettingsTabs.Children.OfType<RadioButton>().Take(7))
        {
            tab.IsChecked = true;
            Views.Pump(100);
            dialog.UpdateLayout();
            Save(dialog, "settings-narrow-" + dialog.SettingsTabs.Children.IndexOf(tab));
            Assert.True(dialog.SettingsPane.TransformToAncestor(dialog.SettingsBody).TransformBounds(new Rect(dialog.SettingsPane.RenderSize)).Right <= dialog.SettingsBody.ActualWidth + 0.5);
        }

        dialog.Close();
        Assert.Null(MainWindow.PcSettingsWindow);
        // From nothing, straight to a Windows page.
        window.OpenPcSettings("mouse");
        dialog = MainWindow.PcSettingsWindow!;
        ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
        Assert.Equal((MainWindow.LocStatic("Str_Pc_Devices"), "mouse"), (Open(dialog), dialog.Settings.Page.Id));
        dialog.Close();
    }

    private static string Open(AppSettingsDialog dialog)
        => (string)dialog.SettingsTabs.Children.OfType<RadioButton>().Single(tab => tab.IsChecked == true).Content;

    private static (bool KillerShell, bool Windows, bool ClearData, bool OpenWindows) Halves(AppSettingsDialog dialog)
        => (dialog.KillerShellPages.Visibility == Visibility.Visible, dialog.WindowsPages.Visibility == Visibility.Visible,
            dialog.ClearDataButton.Visibility == Visibility.Visible, dialog.WindowsButton.Visibility == Visibility.Visible);

    private static void Save(AppSettingsDialog dialog, string name) => TaskbarSettingsScenario.Save(dialog, name);
}
