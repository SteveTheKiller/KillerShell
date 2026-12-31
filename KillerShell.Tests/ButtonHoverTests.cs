using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Every kind of button changes where anyone can see it when the pointer comes over it, in every theme and with
/// every accent, on a window, a card and a pane. Draws the real styles at rest and hovered and compares the pixels, so no
/// window opens.</summary>
public sealed class ButtonHoverTests
{
    [Fact]
    public Task EveryButtonShowsThatThePointerIsOverIt() => RuntimeComponentProcess.Run(nameof(ButtonHoverScenario), 120000);
}

public static class ButtonHoverScenario
{
    // Steps of lightness (CIE L*, 0 is black and 100 is white). A fill this far off is seen on its own. A smaller one, where
    // the words leave no room for more, needs its edge to light up as well.
    private const double Fill = 6, SmallFill = 2.5, Edge = 15;
    // A red or a yellow can be as light as the gray it covers, so another color counts as well (CIE Lab distance).
    private const double OtherColor = 20;

    private static readonly string[] Surfaces = ["BackgroundBrush", "SurfaceBrush", "PaneBrush"];
    private static readonly string[] TaskbarSurfaces = ["FooterBackgroundBrush", "MenuBackgroundBrush"];   // the bar, and the window previews and Alt+Tab

    private const int Wide = 90, High = 30;

    private static readonly DependencyPropertyKey Over = (DependencyPropertyKey)typeof(UIElement)
        .GetField("IsMouseOverPropertyKey", BindingFlags.NonPublic | BindingFlags.Static)!.GetValue(null)!;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        ThemeManager.GetSetting = key => key == "FilmGrain" ? "0" : null;
        var faults = new List<string>();
        try
        {
            var taskbar = new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/BarStyles.xaml") };
            (string Name, Func<object?> Style, Func<ButtonBase> Make)[] kinds =
            [
                Kind("OutlineButton"), Kind("PrimaryButton"), Kind("SurfaceButton"), Kind("ToolbarButton"), Kind("ViewToggleBtn"),
                Kind("AnnotationBarButton"), Kind("BareButton"), Kind("BarButton"),
                ("SurfaceToggle", () => app.TryFindResource("SurfaceToggle"), () => new ToggleButton()),
                ("SurfaceToggle that is on", () => app.TryFindResource("SurfaceToggle"), () => new ToggleButton { IsChecked = true }),
                ("BarButton of the taskbar", () => taskbar["BarButton"], () => new Button()),
            ];
            var looks = from Theme theme in Enum.GetValues(typeof(Theme))
                        from Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null]
                        select (theme, accent);
            foreach (var (theme, accent) in looks)
            {
                ThemeManager.LoadDict(theme, accent);
                string name = $"{theme} {accent}";
                // A gray button built in code or in XAML has one hover, and the words on it and on a toolbar button can be read.
                foreach (string key in new[] { "ChipHoverBrush", "ButtonHoverFaceBrush" })
                    if (Solid(key) != Solid("ChipHoverFaceBrush")) faults.Add($"{name}: {key} isn't the gray button's hover");
                foreach (string key in new[] { "ChipHoverFaceBrush", "ToolHoverFaceBrush" })
                    if (ColorContrast.Contrast(Solid("TextBrush"), Solid(key)) is var words && words < (key == "ToolHoverFaceBrush" ? 3.8 : 4.5))   // a toolbar button has an icon
                        faults.Add($"{name}: the words on {key} have a contrast of {words:0.0}");
                // An accent icon on a gray button. Under the pointer it takes the words' color, which is held to more above.
                double icon = app.TryFindResource("ChipAccentBrush") is SolidColorBrush own ? ColorContrast.Contrast(own.Color, Solid("ChipFaceBrush")) : 0;
                if (icon < 3) faults.Add($"{name}: an accent icon on a gray button has a contrast of {icon:0.0}");
                foreach (var (kind, style, make) in kinds)
                {
                    if (style() is not Style look) { faults.Add($"{name}: there is no {kind}"); continue; }
                    foreach (string surface in kind.EndsWith("of the taskbar", StringComparison.Ordinal) ? TaskbarSurfaces : Surfaces)
                    {
                        var (fill, edge, color) = Change(look, make(), surface);
                        double edgeNeeds = theme == Theme.SE98 ? 0 : SmallFill;   // a Windows 98 toolbar button keeps its gray and raises its edge
                        if (fill >= Fill || color >= OtherColor || (edge >= Edge && fill >= edgeNeeds)) continue;
                        faults.Add($"{name}: {kind} on {surface} changes its fill by {fill:0.0}, its edge by {edge:0.0} and its color by {color:0}");
                    }
                }
            }
            Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults));
        }
        finally { app.Shutdown(); }

        (string, Func<object?>, Func<ButtonBase>) Kind(string key) => (key, () => app.TryFindResource(key), () => new Button());
    }

    private static (double Fill, double Edge, double Color) Change(Style look, ButtonBase button, string surface)
    {
        (button.Style, button.Width, button.Height, button.Margin) = (look, Wide, High, new Thickness(0));
        // The caption is a dot in the middle, so the fill is measured beside it.
        button.Content = new Border { Width = 4, Height = 4 };
        var host = new Border { Child = button, Width = Wide, Height = High };
        host.SetResourceReference(Border.BackgroundProperty, surface);
        var size = new Size(Wide, High);
        host.Measure(size); host.Arrange(new Rect(size)); host.UpdateLayout();
        Color[] rest = Pixels(host);
        button.SetValue(Over, true);
        host.UpdateLayout();
        Color[] hot = Pixels(host);
        List<double> fill = [], edge = [], color = [];
        for (int y = 0; y < High; y++)
            for (int x = 0; x < Wide; x++)
            {
                Color before = rest[y * Wide + x], after = hot[y * Wide + x];
                double change = Math.Abs(ColorContrast.Lightness(after) - ColorContrast.Lightness(before));
                int inside = Math.Min(Math.Min(x, Wide - 1 - x), Math.Min(y, High - 1 - y));
                bool corner = Math.Min(x, Wide - 1 - x) < 6 && Math.Min(y, High - 1 - y) < 6;
                if (inside == 0 && !corner) edge.Add(change);
                else if (inside >= 4 && x < 30) { fill.Add(change); color.Add(Lab(before, after)); }
            }
        return (Middle(fill), Middle(edge), Middle(color));
    }

    private static double Middle(List<double> values) { values.Sort(); return values[values.Count / 2]; }

    private static double Lab(Color a, Color b)
    {
        static double[] Of(Color c)
        {
            static double Line(byte v) { double x = v / 255.0; return x <= 0.04045 ? x / 12.92 : Math.Pow((x + 0.055) / 1.055, 2.4); }
            static double F(double v) => v > 216.0 / 24389 ? Math.Pow(v, 1.0 / 3) : (24389.0 / 27 * v + 16) / 116;
            double r = Line(c.R), g = Line(c.G), b = Line(c.B);
            double x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.9505), y = F(0.2126 * r + 0.7152 * g + 0.0722 * b), z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.089);
            return [116 * y - 16, 500 * (x - y), 200 * (y - z)];
        }
        return Math.Sqrt(Of(a).Zip(Of(b), (one, other) => (one - other) * (one - other)).Sum());
    }

    private static Color[] Pixels(Visual visual)
    {
        var picture = new RenderTargetBitmap(Wide, High, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[Wide * High * 4];
        picture.CopyPixels(pixels, Wide * 4, 0);
        return [.. Enumerable.Range(0, Wide * High).Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4]))];
    }

    private static Color Solid(string key) => ((SolidColorBrush)Application.Current.FindResource(key)).Color;
}
