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
        Assert.Equal((true, false), Foot(dialog));
        Assert.Equal(["Connections", "Desktop", "Hardware", "Apps", "This PC"], dialog.SettingsTabs.Children.OfType<TextBlock>().Select(heading => heading.Text));
        Save(dialog, "settings-general");

        // PC Settings is the same window, on the page asked for.
        window.OpenPcSettings("sound");
        dialog.UpdateLayout();
        Assert.Same(dialog, MainWindow.PcSettingsWindow);
        Assert.Equal(("Sound", "sound"), (Open(dialog), dialog.Settings.Page.Id));
        Assert.Equal((false, true), Foot(dialog));
        ShellWindowFixture.PumpUntil(() => dialog.Settings.Page.IsVisible);
        Save(dialog, "settings-sound");

        // The taskbar's own way in. Asked for without a page, it stays where it is.
        window.ShowAppSettings(MainWindow.TaskbarSettingsTab);
        Assert.Equal(("Taskbar", (false, false)), (Open(dialog), Foot(dialog)));
        window.OpenPcSettings();
        window.ShowAppSettings();
        Assert.Equal("Taskbar", Open(dialog));
        window.OpenPcSettings("sound");
        Assert.Equal(("Sound", (false, true)), (Open(dialog), Foot(dialog)));

        // The main window is usable beside it, so a new language and theme reach it while it is open, and choose nothing.
        dialog.Open("taskbarlook");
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
        ShellWindowFixture.PumpUntil(() => MainWindow.PcSettingsWindow == null);   // it fades out first
        // From nothing, straight to a Windows page.
        window.OpenPcSettings("mouse");
        dialog = MainWindow.PcSettingsWindow!;
        ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
        Assert.Equal((MainWindow.LocStatic("Str_Pc_MouseTouchpad"), "mouse"), (Open(dialog), dialog.Settings.Page.Id));
        dialog.Close();
    }

    private static string Open(AppSettingsDialog dialog)
        => (string)dialog.SettingsTabs.Children.OfType<RadioButton>().Single(tab => tab.IsChecked == true).Content;

    private static (bool ClearData, bool OpenWindows) Foot(AppSettingsDialog dialog)
        => (dialog.ClearDataButton.Visibility == Visibility.Visible, dialog.WindowsButton.Visibility == Visibility.Visible);

    private static void Save(AppSettingsDialog dialog, string name) => TaskbarSettingsScenario.Save(dialog, name);
}
