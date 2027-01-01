using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerFamily.Theming;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Mourning has eight colors and was lavender alone before. Seven have a light window with dark words and dark panes with
/// white words.</summary>
public sealed class MourningTests
{
    [Fact]
    public Task ItStaysLavenderUntilAColorIsPicked() => RuntimeComponentProcess.Run(nameof(MourningSavedScenario));

    [Fact]
    public Task AWindowAndItsPanesHaveColorsOfTheirOwn() => RuntimeComponentProcess.Run(nameof(MourningColorsScenario));
}

public static class MourningSavedScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            // Accents left from other themes never showed in Mourning, and still don't.
            var looks = new SavedLooks(("Theme", "Mourning"), ("ThemeAdmin", "Mourning"), ("DarkAccent", "Red"), ("TaskbarAccent", "Magenta"));
            Assert.Equal(("Mourning Purple", "Mourning Purple", "Mourning Purple"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
            Assert.Equal(4, looks.Saved.Count);

            // The bar follows the windows. An administrator window doesn't.
            looks.Window();
            ThemeManager.ApplyAccent(Theme.Mourning, Accent.Teal);
            Assert.Equal(("Mourning Teal", "Mourning Purple", "Mourning Teal"), (looks.Window(), looks.Window(admin: true), looks.Bar()));
            looks.Window(admin: true);
            ThemeManager.ApplyAccent(Theme.Mourning, Accent.Yellow);
            Assert.Equal(("Mourning Teal", "Mourning Yellow", "Mourning Teal"), (looks.Window(), looks.Window(admin: true), looks.Bar()));

            // The bar's own color, and back to the windows'.
            string? Get(string name) => looks.Saved.TryGetValue(name, out string value) ? value : null;
            void Save(string name, string value) => looks.Saved[name] = value;
            BarAccent.Pick(Accent.Blue, Get, Save);
            Assert.Equal(("Mourning Teal", "Mourning Blue"), (looks.Window(), looks.Bar()));
            BarAccent.Pick(null, Get, Save);
            Assert.Equal("Mourning Teal", looks.Bar());
            looks.Saved["Theme"] = "Dark";
            Assert.Equal(("Dark Red", "Dark Magenta"), (looks.Window(), looks.Bar()));
        }
        finally { app.Shutdown(); }
    }
}

public static class MourningColorsScenario
{
    // KillerUI's table of the colors Steve picked: window, pane, and the words and the accent on each.
    private static readonly (Accent Accent, string Window, string Pane, string WindowWords, string WindowAccent, string PaneAccent)[] Table =
    [
        (Accent.Purple, "#69607C", "#5F5C66", "#FFFFFF", "#FFDDD2", "#FFDDD2"), (Accent.Red, "#D197A1", "#5E5455", "#2A181B", "#003E3E", "#B0F2F2"),
        (Accent.Orange, "#DBA682", "#5D544F", "#291A10", "#004365", "#B2DFFE"), (Accent.Yellow, "#DBCD88", "#58564E", "#221E0D", "#663F8B", "#DEC2FD"),
        (Accent.Green, "#9CB999", "#525851", "#162214", "#642560", "#F7BBF0"), (Accent.Teal, "#99CEC2", "#4E5856", "#0C231F", "#842F28", "#FFBDB6"),
        (Accent.Blue, "#9EC5E1", "#50575D", "#10202B", "#802848", "#FFBAD0"), (Accent.Magenta, "#C89EC3", "#5C545B", "#261925", "#004424", "#AEF5C6"),
    ];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            static string Of(FrameworkElement element, string key) => Hex(((SolidColorBrush)element.FindResource(key)).Color);
            // New ones for every color: WPF tells only what is in an open window that the theme has changed.
            static (Grid Window, Border Pane, Border Bar) Parts()
            {
                var window = new Grid();
                var pane = new Border();
                var bar = new Border();
                PaneColors.SetOn(pane, "Pane");
                PaneColors.SetOn(bar, "Window");
                pane.Child = bar;
                window.Children.Add(pane);
                return (window, pane, bar);
            }
            ThemeManager.Apply(Theme.Mourning);
            foreach (var row in Table)
            {
                ThemeManager.ApplyAccent(Theme.Mourning, row.Accent);
                var (window, pane, bar) = Parts();
                string name = row.Accent.ToString();
                Assert.Equal((name, row.Window, row.WindowWords, row.WindowAccent), (name, Of(window, "BackgroundBrush"), Of(window, "TextBrush"), Of(window, "PrimaryBrush")));
                Assert.Equal((name, row.Pane, "#FFFFFF", row.PaneAccent), (name, Of(pane, "PaneBrush"), Of(pane, "TextBrush"), Of(pane, "PrimaryBrush")));
                // A bar that lies in a pane is the window's again.
                Assert.Equal((name, row.WindowWords, row.WindowAccent), (name, Of(bar, "TextBrush"), Of(bar, "PrimaryBrush")));

                // A terminal is a pane.
                var terminal = TerminalPalette.For(TerminalSkin.Default);
                Assert.True(Light(terminal.Background) < .2 && Light(terminal.Foreground) > .7, $"{name}: a terminal writes {terminal.Foreground} on {terminal.Background}");

                // The swatch is the window's color, and for lavender its table heading's.
                string hex = MainWindow.StripColorsFor(Theme.Mourning).Single(pill => pill.Item1 == row.Accent).Item2;
                var swatch = Assert.IsType<LinearGradientBrush>(MainWindow.AccentStripBrush(Theme.Mourning, row.Accent, hex));
                Assert.Equal((name, row.Accent == Accent.Purple ? "#AEA3C3" : row.Window), (name, Hex(swatch.GradientStops[0].Color)));

                // A saved report has both sets.
                var report = StorageHtmlExporter.LoadPalettes().Single(palette => palette.Key == "mourning");
                Assert.Equal((name, row.Window, row.WindowWords, row.WindowAccent), (name, report.Bg, report.Text, report.Accent));
                Assert.Equal(row.Accent == Accent.Purple, report.Inside == null);
                var inside = report.Inside ?? report;
                Assert.Equal((name, row.Pane, "#FFFFFF", row.PaneAccent), (name, inside.Pane, inside.Text, inside.Accent));
            }

            // No other theme has panes of its own.
            ThemeManager.Apply(Theme.Light);
            var light = Parts();
            Assert.Equal(Of(light.Window, "TextBrush"), Of(light.Pane, "TextBrush"));
            Assert.All(StorageHtmlExporter.LoadPalettes().Where(palette => palette.Key != "mourning"), palette => Assert.Null(palette.Inside));
        }
        finally { app.Shutdown(); }
    }

    private static double Light(Color c)
    {
        static double Lin(byte v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
