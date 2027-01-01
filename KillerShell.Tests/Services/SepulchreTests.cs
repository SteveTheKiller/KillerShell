using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Sepulchre has eight colors and was teal alone before. Whoever has it stays on teal until they pick one, and windows,
/// administrator windows and the taskbar each keep their own.</summary>
public sealed class SepulchreTests
{
    [Fact]
    public Task ItStaysTealUntilAColorIsPicked() => RuntimeComponentProcess.Run(nameof(SepulchreSavedScenario));

    [Fact]
    public Task SwatchesAndReportsShowTheColorPicked() => RuntimeComponentProcess.Run(nameof(SepulchreColorsScenario));
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class ThemeMenuOrderTests
{
    [Fact]
    public Task ThemesWithColorsStandAboveThoseWithout() => RuntimeComponentProcess.Run(nameof(ThemeMenuOrderScenario));
}

public static class SepulchreSavedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            // Accents left from other themes never showed in Sepulchre, and still don't.
            var looks = new SavedLooks(("Theme", "Sepulchre"), ("ThemeAdmin", "Sepulchre"), ("DarkAccent", "Red"), ("TaskbarAccent", "Magenta"));
            Assert.Equal(("Sepulchre Teal", "Sepulchre Teal", "Sepulchre Teal"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
            Assert.Equal(4, looks.Saved.Count);
            Assert.Equal("Sepulchre Teal", new SavedLooks(("Theme", "Dark"), ("TaskbarTheme", "Sepulchre"), ("TaskbarAccent", "Magenta")).Bar());

            // The bar follows the windows. An administrator window doesn't.
            looks.Window();
            ThemeManager.ApplyAccent(Theme.Sepulchre, Accent.Purple);
            Assert.Equal(("Sepulchre Purple", "Sepulchre Teal", "Sepulchre Purple"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
            looks.Window(admin: true);
            ThemeManager.ApplyAccent(Theme.Sepulchre, Accent.Yellow);
            Assert.Equal(("Sepulchre Purple", "Sepulchre Yellow", "Sepulchre Purple"), (looks.Window(), looks.Window(admin: true), looks.Bar()));

            // The bar's own color, and back to the windows'. What it had in Dark is there again in Dark.
            string? Get(string name) => looks.Saved.TryGetValue(name, out string value) ? value : null;
            void Save(string name, string value) => looks.Saved[name] = value;
            BarAccent.Pick(Accent.Blue, Get, Save);
            Assert.Equal(("Sepulchre Purple", "Sepulchre Blue"), (looks.Window(), looks.Bar()));
            BarAccent.Pick(null, Get, Save);
            Assert.Equal("Sepulchre Purple", looks.Bar());
            looks.Saved["Theme"] = "Dark";
            Assert.Equal(("Dark Red", "Dark Magenta"), (looks.Window(), looks.Bar()));

            // The same for Bruised, once its old name is gone.
            looks = new SavedLooks(("Theme", "Greed"), ("TaskbarAccent", "Teal"));
            looks.Window();
            ThemeManager.ApplyAccent(Theme.Bruised, Accent.Purple);
            Assert.Equal(("Bruised Purple", "Bruised Purple"), (looks.Window(), looks.Bar()));
        }
        finally { app.Shutdown(); }
    }
}

public static class SepulchreColorsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.Apply(Theme.Sepulchre);
            Assert.True(ThemeManager.SupportsAccents(Theme.Sepulchre));
            var tops = new HashSet<Color>();
            foreach (var (accent, hex) in MainWindow.StripColorsFor(Theme.Sepulchre))
            {
                ThemeManager.ApplyAccent(Theme.Sepulchre, accent);
                var selection = Assert.IsType<LinearGradientBrush>(app.FindResource("SelectionBg"));
                var swatch = Assert.IsType<LinearGradientBrush>(MainWindow.AccentStripBrush(Theme.Sepulchre, accent, hex));
                Assert.Equal(selection.GradientStops.Select(stop => stop.Color), swatch.GradientStops.Select(stop => stop.Color));
                Assert.True(tops.Add(swatch.GradientStops[0].Color), accent + " looks like another one.");

                // Yellow is the one with a bright selection, and has dark words on it.
                var words = ((SolidColorBrush)app.FindResource("SelectionFg")).Color;
                Assert.Equal(accent == Accent.Yellow ? Color.FromRgb(0x24, 0x27, 0x29) : Colors.White, words);

                // A saved report has the color too, on the window's own dark.
                var report = StorageHtmlExporter.LoadPalettes().Single(palette => palette.Key == "sepulchre");
                var primary = ((SolidColorBrush)app.FindResource("PrimaryBrush")).Color;
                Assert.Equal(("#25282B", $"#{primary.R:X2}{primary.G:X2}{primary.B:X2}"), (report.Bg, report.Accent));
            }
            Assert.Equal(8, tops.Count);
        }
        finally { app.Shutdown(); }
    }
}

public static class ThemeMenuOrderScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        string[] order = ["Dark", "Light", "Black", "98SE", "Trash Polka", "Exposure", "Bruised", "Mourning", "Sepulchre", "Ectoplasm", "Decay", "Malaise", "Delirium"];
        Assert.Equal(order, ((Panel)fixture.Window.FindName("ThemeSubmenu")).Children.OfType<RadioButton>().Select(radio => radio.Content));
        Assert.Equal(order, StorageHtmlExporter.LoadPalettes().Select(palette => palette.Label));
        // The launcher and the taskbar's Settings list them from here.
        Assert.Equal(order, MainWindow.ThemesInMenuOrder.Select(theme => Application.Current.FindResource("Str_Theme_" + theme)));
    }
}
