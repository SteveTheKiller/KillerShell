using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BackgroundPageTests
{
    [Fact]
    public Task TheBackgroundPageSetsEveryMonitorOrOne() => RuntimeComponentProcess.Run(nameof(BackgroundPageScenario), 120000);

    [ChangesWindowsFact]
    public Task ABackgroundChosenOnThePageReachesWindows() => RuntimeComponentProcess.Run(nameof(RealBackgroundScenario), 60000);
}

public static class BackgroundPageScenario
{
    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "KsBackground-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string wide = Picture(folder, "wide picture.png", 640, 240, Colors.SteelBlue), square = Picture(folder, "square.png", 200, 200, Colors.Tomato);
            var windows = new TwoWallpapers(wide);
            BackgroundPage.Store = windows;
            var modes = new ModesStandIn();
            BackgroundPage.Modes = modes;
            using var fixture = new ShellWindowFixture();
            LayoutDirection.Install();
            var window = fixture.Window;
            window.Width = 1000;
            window.Height = 620;

            window.OpenPcSettings("background");
            var dialog = MainWindow.PcSettingsWindow!;
            var page = (BackgroundPage)dialog.Settings.Page;
            ShellWindowFixture.PumpUntil(() => Box("BackgroundFit").SelectedItem != null);
            Assert.Equal(("All monitors", "Fill"), (PowerPageScenario.Chosen(Box("BackgroundScreen")), PowerPageScenario.Chosen(Box("BackgroundFit"))));

            // Windows' own mix is shown while it is in use. Light or dark sets apps and Windows together, and the mix goes away.
            Assert.Equal(["Light", "Dark", "Dark Windows, light apps"], Box("ColorMode").Items.Cast<ComboBoxItem>().Select(item => (string)item.Content));
            Assert.Equal("Dark Windows, light apps", PowerPageScenario.Chosen(Box("ColorMode")));
            Assert.Empty(modes.Set);
            Box("ColorMode").SelectedIndex = 1;
            ShellWindowFixture.PumpUntil(() => Box("ColorMode").Items.Count == 2 && PowerPageScenario.Chosen(Box("ColorMode")) == "Dark");
            Assert.Equal([new ColorModes(true, true)], modes.Set);
            Assert.True(Says("wide picture.png"));
            Assert.Equal(0, windows.Changes);   // showing it changes nothing

            // One picture for every monitor, then one of its own for the second.
            page.Use(square);
            ShellWindowFixture.PumpUntil(() => Says("square.png"));
            Assert.Equal([square, square], windows.Pictures.Values);
            Pick("BackgroundScreen", 2);
            ShellWindowFixture.PumpUntil(() => Preview().Height > Preview().Width);   // the second monitor is on its side
            page.Use(wide);
            ShellWindowFixture.PumpUntil(() => Says("wide picture.png"));
            Assert.Equal((square, wide), (windows.Pictures["one"], windows.Pictures["two"]));
            Pick("BackgroundScreen", 0);
            ShellWindowFixture.PumpUntil(() => Says("Different on each monitor"));

            Pick("BackgroundFit", 1);
            ShellWindowFixture.PumpUntil(() => windows.Fit == WallpaperFit.Fit);
            Swatch("Teal").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => Swatch("Teal").Tag as string == "on");
            Assert.Equal(Color.FromRgb(0x03, 0x83, 0x87), windows.Color);
            Assert.Single(Swatches(), swatch => swatch.Tag as string == "on");

            foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
                (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(theme);
                window.RelocalizeDynamicUi();
                ShellWindowFixture.PumpUntil(() => PowerPageScenario.Chosen(Box("BackgroundFit")) == MainWindow.LocStatic("Str_Pc_FitWhole"));
                Views.Pump(400);
                Views.Save((FrameworkElement)dialog.Content, $"background-{locale}-{theme}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Dark);
            window.RelocalizeDynamicUi();
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Chosen(Box("BackgroundFit")) == "Fit");

            // A color from Windows' own settings is one of the choices while it is in use.
            windows.Color = Color.FromRgb(0x12, 0x34, 0x56);
            page.Refresh();
            ShellWindowFixture.PumpUntil(() => Swatches().Count() == 12 && Swatch("#123456").Tag as string == "on");

            // Any color can be typed in by its code.
            var code = MenuBarTabBlendScenario.Descendants<TextBox>(page).Single(box => AutomationProperties.GetAutomationId(box) == "BackgroundCode");
            Assert.Equal(("#123456", false), (code.Text, Button("BackgroundUseColor").IsEnabled));
            code.Text = "#65432";
            Assert.False(Button("BackgroundUseColor").IsEnabled);
            code.Text = "654321";
            Click("BackgroundUseColor");
            ShellWindowFixture.PumpUntil(() => Swatches().Count() == 12 && Swatch("#654321").Tag as string == "on" && code.Text == "#654321");

            // Without a picture there is the color alone. A refusal says so.
            Click("BackgroundClear");
            ShellWindowFixture.PumpUntil(() => Says("No picture"));
            Assert.False(Button("BackgroundClear").IsEnabled);
            windows.Refuses = true;
            page.Use(square);
            ShellWindowFixture.PumpUntil(() => dialog.Message == MainWindow.LocStatic("Str_Assoc_Failed"));
            Assert.True(Says("No picture"));

            // A folder's pictures take turns until one picture is put back.
            windows.Refuses = false;
            Assert.False(Box("BackgroundTurns").IsEnabled);
            page.Slide(folder);
            ShellWindowFixture.PumpUntil(() => Box("BackgroundTurns").IsEnabled);
            Assert.Equal(new Slideshow(folder, 30, false), windows.Running);
            Pick("BackgroundTurns", 1);
            ShellWindowFixture.PumpUntil(() => windows.Running?.Minutes == 10);
            page.Use(square);
            ShellWindowFixture.PumpUntil(() => !Box("BackgroundTurns").IsEnabled);
            Assert.Null(windows.Running);

            // Stopping it keeps the chosen monitor's picture, even while the monitors show different ones.
            page.Slide(folder);
            ShellWindowFixture.PumpUntil(() => Box("BackgroundTurns").IsEnabled);
            windows.Pictures["two"] = wide;
            page.Refresh();
            ShellWindowFixture.PumpUntil(() => Says("Different on each monitor"));
            Assert.True(Button("BackgroundSlidesOff").IsEnabled);
            Click("BackgroundSlidesOff");
            ShellWindowFixture.PumpUntil(() => windows.Running == null);
            Assert.Equal([square, square], windows.Pictures.Values);

            // One monitor has nothing to choose between.
            windows.Refuses = false;
            windows.One = true;
            page.Refresh();
            ShellWindowFixture.PumpUntil(() => !Box("BackgroundScreen").IsVisible);
            dialog.Width = dialog.MinWidth;
            Views.Pump(400);
            Views.Save((FrameworkElement)dialog.Content, "background-narrow");

            ComboBox Box(string id) => PowerPageScenario.Box(page, id)!;
            void Pick(string id, int index) => Box(id).SelectedIndex = index;
            bool Says(string text) => MenuBarTabBlendScenario.Descendants<TextBlock>(page).Any(block => block.IsVisible && !IsInButton(block)
                && new string([.. block.Text.Where(c => c < 0x2000 || c > 0x206F)]) == text);
            bool IsInButton(DependencyObject part)
            {
                for (var up = part; up != null; up = VisualTreeHelper.GetParent(up)) if (up is Button) return true;
                return false;
            }
            Button Button(string id) => MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == id);
            void Click(string id) => Button(id).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            WallpaperView Preview() => MenuBarTabBlendScenario.Descendants<WallpaperView>(page).Single();
            IEnumerable<MainWindow.AccentDot> Swatches() => MenuBarTabBlendScenario.Descendants<MainWindow.AccentDot>(page);
            MainWindow.AccentDot Swatch(string name) => Swatches().Single(swatch => AutomationProperties.GetName(swatch) == name);
        }
        finally { Directory.Delete(folder, recursive: true); }
    }

    internal static string Picture(string folder, string name, int width, int height, Color color)
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawRectangle(new SolidColorBrush(color), null, new Rect(0, 0, width, height));
            context.DrawEllipse(Brushes.Gold, null, new Point(width / 2.0, height / 2.0), height / 3.0, height / 3.0);
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        string path = Path.Combine(folder, name);
        using var file = File.Create(path);
        encoder.Save(file);
        return path;
    }

    private sealed class TwoWallpapers(string picture) : IWallpaperStore
    {
        internal readonly ConcurrentDictionary<string, string> Pictures = new() { ["one"] = picture, ["two"] = picture };
        internal WallpaperFit Fit = WallpaperFit.Fill;
        internal Color Color = Colors.Black;
        internal volatile int Changes;
        internal volatile bool Refuses, One;

        public IReadOnlyList<DesktopNative.Screen> Screens()
        {
            var first = new DesktopNative.Screen(IntPtr.Zero, @"\\.\DISPLAY1", "one", Box(0, 0, 2560, 1440), Box(0, 0, 2560, 1440), true);
            var second = new DesktopNative.Screen(IntPtr.Zero, @"\\.\DISPLAY2", "two", Box(2560, 0, 1080, 1920), Box(2560, 0, 1080, 1920), false);
            return One ? [first] : [first, second];
        }

        private static DesktopNative.Rect Box(int left, int top, int width, int height) => new() { Left = left, Top = top, Right = left + width, Bottom = top + height };

        public Wallpaper Of(string? screen) => new(Pictures[screen ?? "one"], Fit, Color);

        internal Slideshow? Running;

        public Slideshow? Slides() => Running;
        public bool SetSlides(Slideshow slides) => Change(() => Running = slides);

        public bool SetPicture(string? screen, string picture) => Change(() =>
        {
            Running = null;
            foreach (string id in screen == null ? Pictures.Keys.ToArray() : [screen]) Pictures[id] = picture;
        });

        public bool ClearPicture() => Change(() => { foreach (string id in Pictures.Keys.ToArray()) Pictures[id] = ""; });
        public bool SetFit(WallpaperFit fit) => Change(() => Fit = fit);
        public bool SetBackground(Color color) => Change(() => Color = color);

        private bool Change(Action change)
        {
            if (Refuses) return false;
            change();
            Changes++;
            return true;
        }
    }
}

public static class RealBackgroundScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsWallpaper();
        string screen = windows.Screens().Single(found => found.IsMain).Id;
        var before = windows.Of(screen);
        string folder = Path.Combine(Path.GetTempPath(), "KsBackground-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            string picture = BackgroundPageScenario.Picture(folder, "real.png", 800, 600, Colors.SteelBlue);
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("background");
            var page = (BackgroundPage)MainWindow.PcSettingsWindow!.Settings.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "BackgroundFit")?.SelectedItem != null);

            page.Use(picture);
            ShellWindowFixture.PumpUntil(() => string.Equals(windows.Of(screen).Picture, picture, StringComparison.OrdinalIgnoreCase));
            var fit = before.Fit == WallpaperFit.Center ? WallpaperFit.Tile : WallpaperFit.Center;
            var box = PowerPageScenario.Box(page, "BackgroundFit")!;
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => fit.Equals(item.Tag));
            ShellWindowFixture.PumpUntil(() => windows.Of(screen).Fit == fit);
            Views.Pump(500);
            Views.Save((FrameworkElement)fixture.Window.Content, "background-real");

            // The color is all that is left without the picture.
            MenuBarTabBlendScenario.Descendants<MainWindow.AccentDot>(page).Single(dot => AutomationProperties.GetName(dot) == "Teal")
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => windows.Of(screen).Background == Color.FromRgb(0x03, 0x83, 0x87));
            MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == "BackgroundClear")
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => windows.Of(screen).Picture.Length == 0);

            // Windows takes a moment to say it has a picture again, and the page doesn't show the old answer.
            ShellWindowFixture.PumpUntil(() => Says(MainWindow.LocStatic("Str_Pc_NoPicture")));
            page.Use(picture);
            ShellWindowFixture.PumpUntil(() => Says("real.png"));
            bool Says(string name) => MenuBarTabBlendScenario.Descendants<TextBlock>(page).Any(text => text.IsVisible && text.Text.Contains(name)
                && !(text.TemplatedParent is ContentPresenter || VisualTreeHelper.GetParent(text) is ContentPresenter));
        }
        finally
        {
            bool restored = windows.SetBackground(before.Background) & windows.SetFit(before.Fit)
                & (before.Picture.Length == 0 ? windows.ClearPicture() : windows.SetPicture(null, before.Picture));
            Directory.Delete(folder, recursive: true);
            Assert.True(restored);
        }
        Assert.Equal(before, windows.Of(screen));
    }
}

/// <summary>Windows' light and dark switches, starting as Windows ships them: dark Windows, light apps.</summary>
internal sealed class ModesStandIn : IColorModeStore
{
    internal readonly List<ColorModes> Set = [];
    private ColorModes _now = new(AppsDark: false, WindowsDark: true);

    public ColorModes Read() => _now;

    bool IColorModeStore.Set(ColorModes modes)
    {
        Set.Add(modes);
        _now = modes;
        return true;
    }
}
