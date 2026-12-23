using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class SelectedTickBoxTests
{
    [Fact]
    public Task TheTickBoxShowsOnASelectedStartupAppInEveryTheme() => RuntimeComponentProcess.Run(nameof(SelectedTickBoxScenario), 120000);
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SelectedTickBoxWindowTests
{
    [Fact]
    public Task TheTickBoxStillShowsWhenTheThemeChangesWhileItsRowIsSelected() => RuntimeComponentProcess.Run(nameof(SelectedTickBoxWindowScenario), 120000);
}

/// <summary>The Startup page, laid out without a window, in every theme and accent.</summary>
public static class SelectedTickBoxScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            StartupPage.Source = SelectedTickBox.Programs;
            var faults = new List<string>();
            var looks = from Theme theme in Enum.GetValues(typeof(Theme))
                        from Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null]
                        select (theme, accent);
            foreach (var (theme, accent) in looks)
            {
                // Without a window, a theme's change doesn't get into the box. So each look has a page of its own.
                ThemeManager.LoadDict(theme, accent);
                var page = new StartupPage();
                var around = new Border { Child = page, Width = 560, Height = 400 };
                around.SetResourceReference(Border.BackgroundProperty, "PaneBrush");
                Lay();
                page.Refresh();
                ShellWindowFixture.PumpUntil(() => { Lay(); return SelectedTickBox.Boxes(around).Length == 3; });
                var table = MenuBarTabBlendScenario.Descendants<DataGrid>(around).Single();
                var before = Colors();
                foreach (int row in new[] { 0, 1 })
                {
                    table.SelectedIndex = row;
                    Views.Pump(30);
                    Lay();
                    faults.AddRange(SelectedTickBox.Faults(around, row).Select(fault => $"{theme} {accent}: {fault}"));
                }
                table.SelectedIndex = 2;
                Views.Pump(30);
                Lay();
                if (!Colors().Take(2).SequenceEqual(before.Take(2))) faults.Add($"{theme} {accent}: a box keeps the selected row's color after it is left");

                (Color, Color)[] Colors() => [.. SelectedTickBox.Boxes(around).Select(SelectedTickBox.Colors)];

                void Lay()
                {
                    around.Measure(new Size(around.Width, around.Height));
                    around.Arrange(new Rect(0, 0, around.Width, around.Height));
                    around.UpdateLayout();
                }
            }
            Assert.True(faults.Count == 0, string.Join("\n", faults));
        }
        finally { app.Shutdown(); }
    }
}

/// <summary>The Settings window's Startup page. A row stays selected while the theme goes from each one to the next, and back. With
/// KILLERSHELL_UI_EVIDENCE set, pictures are saved.</summary>
public static class SelectedTickBoxWindowScenario
{
    public static void Run()
    {
        StartupPage.Source = SelectedTickBox.Programs;
        using var fixture = new ShellWindowFixture();
        ThemeManager.Apply(Theme.Dark);
        fixture.Window.OpenPcSettings("startup");
        var dialog = MainWindow.PcSettingsWindow!;
        var content = (FrameworkElement)dialog.Content;
        ShellWindowFixture.PumpUntil(() => SelectedTickBox.Boxes(content).Length == 3);
        var table = MenuBarTabBlendScenario.Descendants<DataGrid>(dialog.Settings.Page).Single();
        var themes = Enum.GetValues(typeof(Theme)).Cast<Theme>().ToList();
        var faults = new List<string>();
        foreach (int row in new[] { 0, 1 })
        {
            table.SelectedIndex = row;
            foreach (var theme in row == 0 ? themes : Enumerable.Reverse(themes))
            {
                ThemeManager.Apply(theme);
                Views.Pump(120);
                faults.AddRange(SelectedTickBox.Faults(content, row).Select(fault => $"{theme}: {fault}"));
                Views.Save(content, $"{theme}-{(row == 0 ? "on" : "off")}");
            }
        }
        dialog.Close();
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }
}

/// <summary>What both scenarios look at: the box and its tick against what is really drawn behind them.</summary>
internal static class SelectedTickBox
{
    /// <summary>The least contrast for a control's parts, from the Web Content Accessibility Guidelines.</summary>
    private const double Least = 3;

    internal static IReadOnlyList<StartupApp> Programs() =>
    [
        new("Turned on", "on.exe", StartupPlace.UserRun, "On"), new("Turned off", "off.exe", StartupPlace.UserRun, "Off", false),
        new("Another one", "another.exe", StartupPlace.UserRun, "Another"),
    ];

    internal static SwitchBox[] Boxes(FrameworkElement around) => [.. MenuBarTabBlendScenario.Descendants<SwitchBox>(around).Where(box => box.DataContext is StartupPage.Row)];

    internal static (Color Ring, Color Tick) Colors(SwitchBox box) =>
        (((SolidColorBrush)((Border)Part(box, "ring")).BorderBrush).Color, ((SolidColorBrush)((TextBlock)Part(box, "dot")).Foreground).Color);

    internal static IEnumerable<string> Faults(FrameworkElement around, int row)
    {
        var box = Boxes(around)[row];
        bool on = box.IsChecked == true;
        var (ring, tick) = Colors(box);
        var (inside, outside) = Behind(around, Part(box, "ring"), Part(box, "dot"));
        double frame = Math.Max(Contrast(ring, inside), Contrast(ring, outside)), mark = on ? Contrast(tick, inside) : Least;
        if (frame < Least || mark < Least) yield return $"{(on ? "on" : "off")}, box {frame:0.0}, tick {mark:0.0}, {ring} and {tick} on {inside}, beside {outside}";
    }

    private static FrameworkElement Part(SwitchBox box, string name) => (FrameworkElement)box.Template.FindName(name, box);

    // The colors in the box and beside it on the row, without the box's own lines.
    private static (Color Inside, Color Outside) Behind(FrameworkElement around, FrameworkElement ring, FrameworkElement tick)
    {
        (ring.Opacity, tick.Opacity) = (0, 0);
        var picture = new RenderTargetBitmap((int)around.ActualWidth, (int)around.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(around);
        (ring.Opacity, tick.Opacity) = (1, 1);
        Point middle = ring.TranslatePoint(new Point(ring.ActualWidth / 2, ring.ActualHeight / 2), around);
        return (At(picture, middle.X, middle.Y), At(picture, middle.X - ring.ActualWidth, middle.Y));
    }

    private static Color At(BitmapSource picture, double x, double y)
    {
        var pixel = new byte[4];
        picture.CopyPixels(new Int32Rect((int)x, (int)y, 1, 1), pixel, 4, 0);
        return Color.FromRgb(pixel[2], pixel[1], pixel[0]);
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte c)
        {
            double v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }
}
