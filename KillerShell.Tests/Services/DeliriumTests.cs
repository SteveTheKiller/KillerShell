using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Malaise and Ectoplasm are Delirium's teal and purple. Whoever saved one of them keeps that color, in windows, in
/// administrator windows and on the taskbar, each with its own, and Bruised's old names still lead to Bruised.</summary>
public sealed class DeliriumTests
{
    [Fact]
    public Task ASavedMalaiseOrEctoplasmKeepsItsColor() => RuntimeComponentProcess.Run(nameof(DeliriumSavedScenario));

    [Fact]
    public Task APickIsKeptAndTheOldColorComesBack() => RuntimeComponentProcess.Run(nameof(DeliriumPickedScenario));

    [Fact]
    public Task SwatchesReportsAndTerminalsShowTheColorPicked() => RuntimeComponentProcess.Run(nameof(DeliriumColorsScenario));
}

public static class DeliriumSavedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            foreach (var (old, color) in new[] { ("Malaise", "Teal"), ("Ectoplasm", "Purple") })
            {
                string now = "Delirium " + color;
                var looks = new SavedLooks(("Theme", old));
                Assert.Equal((now, now), (looks.Window(), looks.Bar()));
                Assert.Equal(old, looks.Saved["Theme"]);   // an older KillerShell beside this one still knows it
                Assert.Single(looks.Saved);

                Assert.Equal(now, new SavedLooks(("ThemeAdmin", old), ("Theme", "Dark")).Window(admin: true));
                Assert.Equal(now, new SavedLooks(("TaskbarTheme", old), ("Theme", "Dark")).Bar());
                // An accent from another theme never showed in these two.
                Assert.Equal(now, new SavedLooks(("TaskbarTheme", old), ("TaskbarAccent", "Green")).Bar());
                Assert.Equal(now, new SavedLooks(("Theme", old), ("TaskbarAccent", "Green")).Bar());
            }

            // Delirium itself was red alone, and stays red until a color is picked.
            var red = new SavedLooks(("Theme", "Delirium"), ("ThemeAdmin", "Delirium"), ("DarkAccent", "Blue"), ("TaskbarAccent", "Green"));
            Assert.Equal(("Delirium Red", "Delirium Red", "Delirium Red"), (red.Window(), red.Window(admin: true), red.Bar()));

            // Old names of both themes at once, each in its own.
            var all = new SavedLooks(("Theme", "Malaise"), ("ThemeAdmin", "Ectoplasm"), ("TaskbarTheme", "Cyanotic"));
            Assert.Equal(("Delirium Teal", "Delirium Purple", "Bruised Blue"), (all.Window(), all.Window(admin: true), all.Bar()));
            Assert.Equal("Bruised Red", new SavedLooks(("Theme", "Malaise"), ("TaskbarTheme", "Bruised")).Bar());
            Assert.Equal("Delirium Red", new SavedLooks(("Theme", "Greed"), ("TaskbarTheme", "Delirium")).Bar());
        }
        finally { app.Shutdown(); }
    }
}

public static class DeliriumPickedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            // Away and back.
            var looks = new SavedLooks(("Theme", "Malaise"));
            looks.Window();
            ThemeManager.Apply(Theme.Dark);
            Assert.StartsWith("Dark", looks.Window());
            Assert.False(looks.Saved.ContainsKey("BruisedAccent"));
            ThemeManager.Apply(Theme.Delirium);
            Assert.Equal("Delirium Teal", looks.Window());

            // Another color of it, where the old name was saved. The administrator window and the bar keep theirs.
            looks = new SavedLooks(("Theme", "Malaise"), ("ThemeAdmin", "Ectoplasm"), ("TaskbarTheme", "Ectoplasm"));
            looks.Window();
            ThemeManager.ApplyAccent(Theme.Delirium, Accent.Blue);
            Assert.Equal(("Delirium Blue", "Delirium Purple", "Delirium Purple"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
            looks.Window(admin: true);
            ThemeManager.ApplyAccent(Theme.Delirium, Accent.Yellow);
            Assert.Equal(("Delirium Blue", "Delirium Yellow", "Delirium Purple"), (looks.Window(), looks.Window(admin: true), looks.Bar()));

            // A color of Bruised leaves the old name alone.
            looks = new SavedLooks(("Theme", "Malaise"));
            looks.Window();
            ThemeManager.ApplyAccent(Theme.Bruised, Accent.Green);
            Assert.Equal(("Delirium Teal", "Malaise"), (looks.Window(), looks.Saved["Theme"]));

            // The bar's own color, over the windows' old name and over its own.
            string? Get(string name) => looks.Saved.TryGetValue(name, out string value) ? value : null;
            void Save(string name, string value) => looks.Saved[name] = value;
            BarAccent.Pick(Accent.Magenta, Get, Save);
            Assert.Equal(("Delirium Teal", "Delirium Magenta"), (looks.Window(), looks.Bar()));
            BarAccent.Pick(null, Get, Save);
            Assert.Equal(("Delirium Teal", "Delirium Teal"), (looks.Window(), looks.Bar()));
            looks = new SavedLooks(("Theme", "Dark"), ("TaskbarTheme", "Ectoplasm"));
            BarAccent.Pick(Accent.Orange, Get, Save);
            Assert.Equal(("Delirium Orange", "Delirium"), (looks.Bar(), looks.Saved["TaskbarTheme"]));
        }
        finally { app.Shutdown(); }
    }
}

public static class DeliriumColorsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.Apply(Theme.Delirium);
            var windows = new Dictionary<Accent, string>();
            foreach (var (accent, hex) in MainWindow.StripColorsFor(Theme.Delirium))
            {
                ThemeManager.ApplyAccent(Theme.Delirium, accent);
                static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
                string Now(string key) => Hex(((SolidColorBrush)app.FindResource(key)).Color);
                string[] ground = [.. ((GradientBrush)app.FindResource("BackgroundBrush")).GradientStops.OrderBy(stop => stop.Offset).Select(stop => Hex(stop.Color))];
                windows[accent] = string.Join(" ", ground);

                // A swatch shows the window's two colors from top to bottom, because the accent is another color.
                var swatch = Assert.IsType<LinearGradientBrush>(MainWindow.AccentStripBrush(Theme.Delirium, accent, hex));
                Assert.Equal(ground, swatch.GradientStops.OrderBy(stop => stop.Offset).Select(stop => Hex(stop.Color)));
                Assert.Equal((0, 1), (swatch.EndPoint.X - swatch.StartPoint.X, swatch.EndPoint.Y - swatch.StartPoint.Y));

                // A saved report opens in it.
                var report = StorageHtmlExporter.LoadPalettes().Single(palette => palette.Key == "delirium");
                Assert.Equal((ground[0], Now("PaneBrush"), Now("TextBrush"), Now("PrimaryBrush")), (report.Bg, report.Pane, report.Text, report.Accent));

                // Text in a terminal can be read on its screen, as the terminal paints it.
                var terminal = TerminalPalette.For(TerminalSkin.Default);
                for (int slot = 1; slot < 8; slot++)
                {
                    double contrast = Contrast(terminal.Readable(terminal.Ansi[slot], terminal.Background), terminal.Background);
                    Assert.True(contrast >= 4, $"{accent}, terminal color {slot}: {contrast:0.0}");
                }
            }
            Assert.Equal(8, windows.Values.Distinct().Count());
            Assert.Equal(("#641D25 #2F2853", "#563343 #365B58", "#5E1764 #004A4C"), (windows[Accent.Red], windows[Accent.Teal], windows[Accent.Purple]));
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
