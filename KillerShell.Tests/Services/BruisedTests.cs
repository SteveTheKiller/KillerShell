using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Blood, Greed and Cyanotic are colors of one theme, Bruised. Whoever saved one of them keeps that color, in
/// windows, in administrator windows and on the taskbar, each with its own.</summary>
public sealed class BruisedTests
{
    [Fact]
    public Task ASavedOldThemeKeepsItsColor() => RuntimeComponentProcess.Run(nameof(BruisedSavedScenario));

    [Fact]
    public Task APickIsKeptAndTheOldColorComesBack() => RuntimeComponentProcess.Run(nameof(BruisedPickedScenario));

    [Fact]
    public Task TerminalsReportsAndSwatchesShowTheColorPicked() => RuntimeComponentProcess.Run(nameof(BruisedColorsScenario));
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BruisedWindowTests
{
    [Fact]
    public Task ASwatchRecolorsTheWholeWindowAndItsOuterEdge() => RuntimeComponentProcess.Run(nameof(BruisedWindowScenario));

    [Fact]
    public Task SettingsShowAnOldTaskbarThemeAndAPickGoesBeforeIt() => RuntimeComponentProcess.Run(nameof(BruisedTaskbarSettingsScenario));
}

/// <summary>What is saved, and what each of the three opens in.</summary>
internal sealed class SavedLooks
{
    internal readonly Dictionary<string, string> Saved = [];

    internal SavedLooks(params (string Name, string Value)[] saved)
    {
        foreach (var (name, value) in saved) Saved[name] = value;
    }

    private string? Get(string name) => Saved.TryGetValue(name, out string value) ? value : null;

    private static string Opened()
    {
        ThemeManager.Initialize();
        return $"{ThemeManager.Current} {ThemeManager.AccentChoiceFor(ThemeManager.Current)}";
    }

    internal string Window(bool admin = false)
    {
        ThemeManager.Elevated = admin;
        ThemeManager.GetSetting = Get;
        ThemeManager.SetSetting = (name, value) => Saved[name] = value;
        return Opened();
    }

    /// <summary>The taskbar's process reads through BarAccent and saves nothing (Desktop/Bars.cs).</summary>
    internal string Bar()
    {
        ThemeManager.Elevated = false;
        ThemeManager.GetSetting = name => BarAccent.Read(name, Get);
        ThemeManager.SetSetting = (_, _) => { };
        return Opened();
    }
}

public static class BruisedSavedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            foreach (var (old, color) in new[] { ("Blood", "Red"), ("Greed", "Green"), ("Cyanotic", "Blue") })
            {
                string now = "Bruised " + color;
                var looks = new SavedLooks(("Theme", old));
                Assert.Equal((now, now), (looks.Window(), looks.Bar()));
                Assert.Equal(old, looks.Saved["Theme"]);   // an older KillerShell beside this one still knows it
                Assert.Single(looks.Saved);

                Assert.Equal(now, new SavedLooks(("ThemeAdmin", old), ("Theme", "Dark")).Window(admin: true));
                Assert.Equal(now, new SavedLooks(("TaskbarTheme", old), ("Theme", "Dark")).Bar());
                // An accent from another theme never showed in these three.
                Assert.Equal(now, new SavedLooks(("TaskbarTheme", old), ("TaskbarAccent", "Teal")).Bar());
                Assert.Equal(now, new SavedLooks(("Theme", old), ("TaskbarAccent", "Teal")).Bar());
            }

            // All three at once, each in its own.
            var all = new SavedLooks(("Theme", "Greed"), ("ThemeAdmin", "Blood"), ("TaskbarTheme", "Cyanotic"));
            Assert.Equal(("Bruised Green", "Bruised Red", "Bruised Blue"), (all.Window(), all.Window(admin: true), all.Bar()));

            // An administrator window is red until somebody picks something else there.
            Assert.Equal("Bruised Red", new SavedLooks(("Theme", "Bruised"), ("BruisedAccent", "Blue")).Window(admin: true));
            Assert.Equal("Bruised Red", new SavedLooks(("Theme", "Greed")).Window(admin: true));
        }
        finally { app.Shutdown(); }
    }
}

public static class BruisedColorsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.Apply(Theme.Bruised);
            var blacks = new HashSet<Color>();
            foreach (var (accent, hex) in MainWindow.StripColorsFor(Theme.Bruised))
            {
                ThemeManager.ApplyAccent(Theme.Bruised, accent);

                // Each color has terminal colors of its own, and text in the seven after black can be read on its screen.
                var terminal = TerminalPalette.For(TerminalSkin.Default);
                Assert.True(blacks.Add(terminal.Ansi[0]), accent + " has another one's terminal colors.");
                for (int slot = 1; slot < 8; slot++)
                    Assert.True(Contrast(terminal.Ansi[slot], terminal.Background) >= 5, $"{accent}, terminal color {slot}: {Contrast(terminal.Ansi[slot], terminal.Background):0.0}");

                // A saved report opens in it.
                var report = StorageHtmlExporter.LoadPalettes().Single(palette => palette.Key == "bruised");
                string Now(string key) { var c = ((SolidColorBrush)app.FindResource(key)).Color; return $"#{c.R:X2}{c.G:X2}{c.B:X2}"; }
                Assert.Equal((Now("BackgroundBrush"), Now("PaneBrush"), Now("TextBrush"), Now("PrimaryBrush")), (report.Bg, report.Pane, report.Text, report.Accent));

                // Its swatch is the color itself. Most of the eight select in the same cream.
                var swatch = Assert.IsType<LinearGradientBrush>(MainWindow.AccentStripBrush(Theme.Bruised, accent, hex));
                Assert.Equal((Color)ColorConverter.ConvertFromString(hex), swatch.GradientStops[0].Color);
            }
            Assert.Equal(8, blacks.Count);

            // Blood's, Greed's and Cyanotic's own, unchanged.
            foreach (var (accent, black, green) in new[] { (Accent.Red, "#1A0A0B", "#5FC271"), (Accent.Green, "#04160E", "#62D98A"), (Accent.Blue, "#04121C", "#4FC98A") })
            {
                ThemeManager.ApplyAccent(Theme.Bruised, accent);
                var ansi = TerminalPalette.For(TerminalSkin.Default).Ansi;
                Assert.Equal(((Color)ColorConverter.ConvertFromString(black), (Color)ColorConverter.ConvertFromString(green)), (ansi[0], ansi[2]));
            }
        }
        finally { app.Shutdown(); }
    }

    private static double Contrast(Color a, Color b)
    {
        static double Lin(byte v) => v / 255.0 is var s && s <= 0.03928 ? s / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        static double Light(Color c) => 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
        double one = Light(a), two = Light(b);
        return (Math.Max(one, two) + 0.05) / (Math.Min(one, two) + 0.05);
    }
}

/// <summary>Windows itself draws the line around a window, in the color it was last given. With KILLERSHELL_UI_EVIDENCE set, each
/// color is saved as a picture.</summary>
public static class BruisedWindowScenario
{
    public static void Run()
    {
        KillerShell.Controls.AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;   // as at the app's start, for the pictures
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.SplitPane();
        var handle = new WindowInteropHelper(window).Handle;
        int edgeNow = -1;
        var write = MainWindow.WriteBorder;
        MainWindow.WriteBorder = (on, color) => { if (on == handle) edgeNow = color; write(on, color); };
        void Picture(string name)
        {
            if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is not { Length: > 0 } directory) return;
            var content = (FrameworkElement)window.Content;
            var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(content);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, name + ".png"));
            encoder.Save(file);
        }

        foreach (var theme in new[] { Theme.Bruised, Theme.Mourning, Theme.Delirium, Theme.Sepulchre })
        {
            ThemeManager.Apply(theme);
            ((Button)window.FindName("ThemeButton")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var menu = (ContextMenu)window.FindName("ThemeFlyout");
            ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
            var swatches = Enumerable.Range(0, 8).Select(i => (CutFace)window.FindName("AccentStripDot" + i)).ToArray();
            var windows = new HashSet<string>();
            foreach (var swatch in swatches.Skip(1).Concat(swatches.Take(1)))
            {
                string picked = (string)swatch.Tag;
                swatch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
                swatch.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Left) { RoutedEvent = UIElement.MouseLeftButtonUpEvent });
                Assert.Equal(picked, ThemeManager.AccentChoiceFor(theme).ToString());
                var edge = ((SolidColorBrush)window.FindResource("AppBorderBrush")).Color;
                ShellWindowFixture.PumpUntil(() => edgeNow == (edge.R | edge.G << 8 | edge.B << 16), diagnostic: () => $"{theme} {picked}: the edge is {edgeNow:X6} in Windows' order, and {edge} was due");
                // Bruised's window is flat, and Delirium's and Sepulchre's end in the color.
                var back = (Brush)window.FindResource("BackgroundBrush");
                Assert.True(windows.Add(back is GradientBrush fade ? fade.GradientStops.Last().Color.ToString() : back.ToString()), $"{theme} {picked} has another one's window.");
                Assert.Throws<Xunit.Sdk.TrueException>(() => ShellWindowFixture.PumpUntil(() => false, limitMilliseconds: 900));   // the fade
                Picture($"{theme}-{picked}".ToLowerInvariant());
            }
            menu.IsOpen = false;
            ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
        }
    }
}

/// <summary>Settings write straight to the registry, so this one has a key of its own.</summary>
public static class BruisedTaskbarSettingsScenario
{
    private const string Scratch = @"Software\KillerShellTests\Bruised";

    public static void Run()
    {
        App.PreferencePath = Scratch;
        Registry.CurrentUser.DeleteSubKeyTree(Scratch, throwOnMissingSubKey: false);
        try
        {
            using var fixture = new ShellWindowFixture();
            void Saved(string theme, string taskbar, string accent)
            {
                App.SetSetting("Theme", theme);
                App.SetSetting("BruisedAccent", "");
                App.SetSetting(BarAccent.ThemeSetting, taskbar);
                App.SetSetting(BarAccent.Setting, accent);
                ThemeManager.SetSetting("Theme", theme);
                ThemeManager.Initialize();
                ThemeManager.Apply(ThemeManager.Current);
            }
            string Bar()
            {
                string? Read(string name) => App.GetSetting(name) is { Length: > 0 } value ? value : null;
                string? theme = BarAccent.Read("Theme", Read);
                return $"{ThemeManager.Named(theme)?.Theme} {ThemeManager.Named(theme)?.Color?.ToString() ?? BarAccent.Read("BruisedAccent", Read)}";
            }
            static string On(AppSettingsDialog dialog) => string.Join(",", dialog.TaskbarAccents.Children.OfType<Button>().Where(dot => dot.Tag is "on").Select(AutomationProperties.GetName));
            static void Pick(AppSettingsDialog dialog, string color) => dialog.TaskbarAccents.Children.OfType<Button>()
                .Single(dot => AutomationProperties.GetName(dot) == color).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            static object Theme(AppSettingsDialog dialog) => ((ComboBoxItem)dialog.TaskbarTheme.SelectedItem).Tag;

            // Its own old theme shows as Bruised in its color, whatever accent was left from another theme. A pick goes before it.
            Saved("Dark", "Cyanotic", "Teal");
            TaskbarSettingsScenario.Open(fixture.Window, dialog =>
            {
                Assert.Equal(("Bruised", "Blue", false), (Theme(dialog), On(dialog), dialog.TaskbarSameAccent.IsChecked));
                Assert.Equal(("Cyanotic", "Teal"), (App.GetSetting(BarAccent.ThemeSetting), App.GetSetting(BarAccent.Setting)));   // opening it saves nothing
                Pick(dialog, "Purple");
                Assert.Equal(("Bruised Purple", "Purple"), (Bar(), On(dialog)));
            });

            // The windows' old theme: the bar follows its color until it gets its own, and the windows keep theirs.
            Saved("Greed", "", "Teal");
            TaskbarSettingsScenario.Open(fixture.Window, dialog =>
            {
                Assert.Equal(("", true, Visibility.Visible), (Theme(dialog), dialog.TaskbarSameAccent.IsChecked, dialog.TaskbarSameAccent.Visibility));
                Assert.Equal("Bruised Green", Bar());
                dialog.TaskbarSameAccent.IsChecked = false;
                Assert.Equal(("Bruised Green", "Green"), (Bar(), On(dialog)));
                Pick(dialog, "Orange");
                Assert.Equal(("Bruised Orange", "Bruised", "Green"), (Bar(), App.GetSetting("Theme"), App.GetSetting("BruisedAccent")));
                dialog.TaskbarSameAccent.IsChecked = true;
                Assert.Equal("Bruised Green", Bar());
            });

            // Back to the windows' color from its own old theme.
            Saved("Greed", "Cyanotic", "");
            TaskbarSettingsScenario.Open(fixture.Window, dialog =>
            {
                Assert.Equal("Bruised Blue", Bar());
                dialog.TaskbarSameAccent.IsChecked = true;
                Assert.Equal(("Bruised Green", "Greed"), (Bar(), App.GetSetting("Theme")));
            });
        }
        finally
        {
            App.PreferencePath = App.RegKey;
            Registry.CurrentUser.DeleteSubKeyTree(Scratch, throwOnMissingSubKey: false);
        }
    }
}

public static class BruisedPickedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var bruised = (Theme)Enum.Parse(typeof(Theme), "Bruised");

            // Away and back.
            var looks = new SavedLooks(("Theme", "Greed"));
            looks.Window();
            ThemeManager.Apply(Theme.Dark);
            Assert.StartsWith("Dark", looks.Window());
            ThemeManager.Apply(bruised);
            Assert.Equal("Bruised Green", looks.Window());

            // Another color of it, where the old name was saved.
            looks = new SavedLooks(("Theme", "Greed"), ("ThemeAdmin", "Blood"), ("TaskbarTheme", "Cyanotic"));
            looks.Window();
            ThemeManager.ApplyAccent(bruised, Accent.Purple);
            Assert.Equal(("Bruised Purple", "Bruised Red", "Bruised Blue"), (looks.Window(), looks.Window(admin: true), looks.Bar()));

            // And in an administrator window, which leaves the others alone.
            looks.Window(admin: true);
            ThemeManager.ApplyAccent(bruised, Accent.Yellow);
            Assert.Equal(("Bruised Purple", "Bruised Yellow", "Bruised Blue"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
        }
        finally { app.Shutdown(); }
    }
}
