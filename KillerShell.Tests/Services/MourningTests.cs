using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerFamily.Theming;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using KillerShell.Tools;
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

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class MourningWindowTests
{
    [Fact]
    public Task EveryPageCanBeReadInALightWindow() => RuntimeComponentProcess.Run(nameof(MourningPagesScenario));
}

/// <summary>Opens every kind of page in two of the light colors and measures each word against what is painted behind it. With
/// KILLERSHELL_UI_EVIDENCE set, each page is saved as a picture.</summary>
public static class MourningPagesScenario
{
    public static void Run()
    {
        AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;   // as at the app's start, for the pictures
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        string text = Path.Combine(fixture.Root, "notes.cs");
        File.WriteAllText(text, "// A comment\r\nclass Notes\r\n{\r\n    string name = \"text\";\r\n}\r\n");
        Directory.CreateDirectory(Path.Combine(fixture.Root, "A folder"));
        ThemeManager.Apply(Theme.Mourning);
        ThemeManager.ApplyAccent(Theme.Mourning, Accent.Teal);

        var pages = new List<(string Name, SearchTab Tab)> { ("files", pane.Active!) };
        void Open(string name, Action open, Func<SearchTab, bool> kind)
        {
            open();
            ShellWindowFixture.PumpUntil(() => pane.Active != null && kind(pane.Active));
            pages.Add((name, pane.Active!));
        }
        Open("terminal", () => window.OpenShell(TerminalProfile.Cmd(), fixture.Root), t => t.Term != null);
        Open("editor", () => window.OpenForEditing(text), t => t.Editor != null);
        Open("performance", window.OpenPerformanceMonitor, t => t.Perf != null);
        Open("processes", window.OpenTaskManager, t => t.Procs != null);
        Open("events", window.OpenEventViewer, t => t.Events != null);
        Open("registry", window.OpenRegistryEditor, t => t.Registry != null);
        Open("storage", window.OpenStorageAnalyzer, t => t.Storage != null);
        File.WriteAllBytes(Path.Combine(fixture.Root, "A folder", "video.mp4"), new byte[3_000_000]);
        File.WriteAllBytes(Path.Combine(fixture.Root, "archive.zip"), new byte[2_000_000]);
        var storage = pane.Active!.Storage!;
        storage.ScanFolder(fixture.Root);

        var show = window.GetType().GetMethod("SwitchToTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var faults = new SortedSet<string>();
        foreach (var accent in new[] { Accent.Teal, Accent.Red })
        {
            ThemeManager.ApplyAccent(Theme.Mourning, accent);
            foreach (var (name, tab) in pages)
            {
                show.Invoke(window, [tab]);
                Assert.Throws<Xunit.Sdk.TrueException>(() => ShellWindowFixture.PumpUntil(() => false, limitMilliseconds: 1200));   // the fade, and the first rows
                Measure(window, $"{accent} {name}".ToLowerInvariant(), faults);
            }
            // The Storage Analyzer is a light bar around its map, and the map is a pane.
            static Color Words(FrameworkElement part) => ((SolidColorBrush)part.FindResource("TextBrush")).Color;
            var map = (FrameworkElement)Visuals(storage).Single(part => part.GetType().Name == "TreemapSurface");
            Assert.Equal((Words(window), Colors.White), (Words(storage), Words(map)));

            window.GetType().GetMethod("ShowAboutOverlay", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null);
            Assert.Throws<Xunit.Sdk.TrueException>(() => ShellWindowFixture.PumpUntil(() => false, limitMilliseconds: 900));
            Measure(window, $"{accent} about".ToLowerInvariant(), faults);
            window.GetType().GetMethod("AboutClose_Click", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, [window, new RoutedEventArgs()]);
            Assert.Throws<Xunit.Sdk.TrueException>(() => ShellWindowFixture.PumpUntil(() => false, limitMilliseconds: 600));
        }
        Assert.True(faults.Count == 0, string.Join("\n", faults));
    }

    private static void Measure(Window window, string page, ISet<string> faults)
    {
        var content = (FrameworkElement)window.Content;
        var bitmap = new RenderTargetBitmap((int)content.ActualWidth, (int)content.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(content);
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } directory)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(Path.Combine(directory, "page-" + page.Replace(' ', '-') + ".png"));
            encoder.Save(file);
        }
        foreach (var words in Visuals(content).OfType<TextBlock>())
        {
            if (!words.IsVisible || !words.IsEnabled || words.Text.Trim().Length < 2 || words.Foreground is not SolidColorBrush ink || Seen(words) < .9) continue;
            var area = words.TransformToAncestor(content).TransformBounds(new Rect(words.RenderSize));
            area.Intersect(new Rect(0, 0, bitmap.PixelWidth, bitmap.PixelHeight));
            // What scrolls or is cut off has something else there.
            if (area.IsEmpty || area.Width < 6 || area.Height < 6) continue;
            if (content.InputHitTest(new Point(area.X + area.Width / 2, area.Y + area.Height / 2)) is not DependencyObject top || !Holds(top, words) && !Holds(words, top)) continue;
            int width = (int)area.Width, height = (int)area.Height;
            var pixels = new byte[width * height * 4];
            bitmap.CopyPixels(new Int32Rect((int)area.X, (int)area.Y, width, height), pixels, width * 4, 0);
            // The ground is what most of the area has. The grain on it differs by a few steps, so colors are taken together in eights.
            var ground = Enumerable.Range(0, width * height).Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]))
                .GroupBy(c => (c.R / 8, c.G / 8, c.B / 8)).OrderByDescending(g => g.Count()).First().First();
            double one = MourningColorsScenario.Light(ink.Color), two = MourningColorsScenario.Light(ground), contrast = (Math.Max(one, two) + .05) / (Math.Min(one, two) + .05);
            if (contrast < 3) faults.Add($"{page}: \"{words.Text.Trim()}\" is {ink.Color} on {ground}, {contrast:0.0} to 1");
        }
    }

    private static double Seen(DependencyObject? part)
    {
        double all = 1;
        for (; part != null; part = VisualTreeHelper.GetParent(part)) if (part is UIElement element) all *= element.Opacity;
        return all;
    }

    private static bool Holds(DependencyObject outer, DependencyObject? part)
    {
        for (; part != null; part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part)) if (ReferenceEquals(part, outer)) return true;
        return false;
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var inner in Visuals(child)) yield return inner;
        }
    }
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
                if (row.Accent == Accent.Teal && Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } directory)
                {
                    var root = new StorageReportNode("data", "C:\\data", 300, true);
                    root.Children.Add(new StorageReportNode("a.mp4", "C:\\data\\a.mp4", 200, false));
                    root.Children.Add(new StorageReportNode("b.zip", "C:\\data\\b.zip", 100, false));
                    StorageHtmlExporter.Export(Path.Combine(directory, "storage-report.html"), new StorageReport("C:\\data", "C:\\data", 300, 0, 0, false, root));
                    HtmlExporter.Export(Path.Combine(directory, "search-report.html"), [new SearchResult { FileName = "notes.txt", Directory = "C:\\data", SizeBytes = 1200, Modified = new DateTime(2027, 1, 1) }], [], "C:\\data", browsing: true);
                }
            }

            // No other theme has panes of its own.
            ThemeManager.Apply(Theme.Light);
            var light = Parts();
            Assert.Equal(Of(light.Window, "TextBrush"), Of(light.Pane, "TextBrush"));
            Assert.All(StorageHtmlExporter.LoadPalettes().Where(palette => palette.Key != "mourning"), palette => Assert.Null(palette.Inside));
        }
        finally { app.Shutdown(); }
    }

    internal static double Light(Color c)
    {
        static double Lin(byte v) => v / 255.0 is var s && s <= 0.04045 ? s / 12.92 : Math.Pow((v / 255.0 + 0.055) / 1.055, 2.4);
        return 0.2126 * Lin(c.R) + 0.7152 * Lin(c.G) + 0.0722 * Lin(c.B);
    }
}
