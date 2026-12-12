using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Deployment;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TaskbarSettingsWindowTests
{
    [Fact]
    public Task ThreeMonitorsFitInAppSettingsInEveryDirectionAndSize()
        => RuntimeComponentProcess.Run(nameof(TaskbarSettingsScenario));
}

/// <summary>
/// App Settings with the taskbar on and three monitors connected, which is as tall as its Taskbar section gets. With
/// KILLERSHELL_UI_EVIDENCE set, each state is saved as a picture.
/// </summary>
public static class TaskbarSettingsScenario
{
    private const string Scratch = @"Software\KillerShellTests\TaskbarSettings";

    public static void Run()
    {
        // The taskbar counts as on, in a scratch Run key, and no taskbar starts.
        StartupRegistration.RunKeyPath = Scratch;
        string? screens = App.GetSetting(BarScreens.Setting), shortcut = App.GetSetting(BarShortcut.Setting);
        try
        {
            Assert.True(StartupRegistration.Set(DesktopSession.RunEntry, true, DesktopSession.KeeperArgument));
            BarScreens.Connected = () =>
            [
                Screen(1, 0, 3840, 2160, main: true), Screen(2, -2560, 2560, 1440), Screen(3, 3840, 2560, 1440),
            ];
            App.SetSetting(BarScreens.Setting, "two|three");
            App.SetSetting(BarShortcut.Setting, "1");

            using var fixture = new ShellWindowFixture();
            LayoutDirection.Install();
            foreach (var locale in new[] { Locale.EnUS, Locale.De, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                foreach (double size in new[] { 1.0, 1.1, 1.25 })
                {
                    fixture.Window.ApplyAppScale(size);
                    Open(fixture.Window, dialog => Check(dialog, $"settings-{locale}-{size * 100:0}".ToLowerInvariant()));
                }
            }

            fixture.Window.ApplyAppScale(1);
            LocaleManager.Apply(Locale.EnUS);
            Open(fixture.Window, dialog =>
            {
                // Ticked without a click, as Narrator does it.
                var boxes = dialog.TaskbarScreens.Children.OfType<CheckBox>().ToArray();
                Assert.Equal([false, true, true], boxes.Select(b => b.IsChecked));
                boxes[0].SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                Assert.Equal("two|three|one", App.GetSetting(BarScreens.Setting));
                boxes[1].SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                Assert.Equal("three|one", App.GetSetting(BarScreens.Setting));
            });

            // Another program has the shortcut, so nothing names it.
            App.SetSetting(BarShortcut.Setting, "0");
            Open(fixture.Window, dialog =>
            {
                Assert.Equal(Visibility.Collapsed, dialog.TaskbarNote.Visibility);
                Assert.Equal("", AutomationProperties.GetHelpText(dialog.TaskbarBox));
            });
        }
        finally
        {
            Put(BarScreens.Setting, screens);
            Put(BarShortcut.Setting, shortcut);
            Registry.CurrentUser.DeleteSubKeyTree(Scratch, throwOnMissingSubKey: false);
        }
    }

    private static void Check(AppSettingsDialog dialog, string name)
    {
        Save(dialog, name);
        var body = dialog.SettingsBody;
        double foot = Bottom(dialog.SettingsLeft, body);
        Assert.Equal((name, 3), (name, dialog.TaskbarScreens.Children.Count));
        Assert.True(Bottom(dialog.TaskbarScreens, body) <= foot + 0.5, name + ": the monitors run past their column.");
        Assert.True(Top(dialog.ClearDataButton, body) >= foot, name + ": Clear all Data sits on the monitors.");
        Assert.True(Bottom(dialog.ClearDataButton, body) <= body.ActualHeight + 0.5, name + ": the window cuts off its foot.");
        foreach (CheckBox box in dialog.TaskbarScreens.Children)
            Assert.True(box.ActualHeight >= box.DesiredSize.Height - 0.5 && box.ActualWidth > 0, name + ": a monitor's row is cut off.");
    }

    private static double Top(FrameworkElement part, Visual within) => part.TransformToAncestor(within).Transform(new Point()).Y;
    private static double Bottom(FrameworkElement part, Visual within) => Top(part, within) + part.ActualHeight;

    private static DesktopNative.Screen Screen(int number, int left, int width, int height, bool main = false)
    {
        var bounds = new DesktopNative.Rect { Left = left, Top = 0, Right = left + width, Bottom = height };
        return new DesktopNative.Screen(new IntPtr(number), @"\\.\DISPLAY9" + number, new[] { "one", "two", "three" }[number - 1], bounds, bounds, main);
    }

    /// <summary>App Settings is modal, so what looks at it runs from inside and then closes it.</summary>
    private static void Open(MainWindow window, Action<AppSettingsDialog> look)
    {
        Exception? failed = null;
        window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(() =>
        {
            var dialog = (AppSettingsDialog)typeof(MainWindow).GetField("_appSettings", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window);
            try
            {
                ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
                dialog.UpdateLayout();
                look(dialog);
            }
            catch (Exception error) { failed = error; }
            finally { dialog.Close(); }
        }));
        window.ShowAppSettings();
        if (failed != null) throw new Xunit.Sdk.XunitException(failed.ToString());
    }

    private static void Save(Window dialog, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var root = (FrameworkElement)dialog.Content;
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth), (int)Math.Ceiling(dialog.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        BitmapSource picture = dialog.FlowDirection == FlowDirection.RightToLeft ? new TransformedBitmap(bitmap, new ScaleTransform(-1, 1)) : bitmap;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }

    private static void Put(string name, string? value)
    {
        if (value != null) { App.SetSetting(name, value); return; }
        using var key = Registry.CurrentUser.OpenSubKey(App.RegKey, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
