using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Xml;
using System.Xml.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A gray button can be told from whatever it stands on, in every theme and with every accent. Draws the theme's
/// brushes into pictures, so no window opens.</summary>
public sealed class GrayButtonFaceTests
{
    [Fact]
    public Task AGrayButtonCanBeToldFromWhateverItStandsOn() => RuntimeComponentProcess.Run(nameof(GrayButtonFaceScenario), 120000);

    // Its words are dark in the dark themes too, so without its gray they can't be read there.
    [Fact]
    public void NoGrayButtonGivesUpItsGray()
    {
        string? root = AppContext.BaseDirectory;
        while (root != null && !File.Exists(Path.Combine(root, "KillerShell.csproj"))) root = Path.GetDirectoryName(root);
        if (root == null) throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        var gray = (from folder in new[] { "Controls", "Desktop", "Shell", "Tools" }
                    from file in Directory.GetFiles(Path.Combine(root, folder), "*.xaml", SearchOption.AllDirectories)
                    from button in XDocument.Load(file, LoadOptions.SetLineInfo).Descendants()
                    where (string?)button.Attribute("Style") == "{StaticResource SurfaceButton}"
                    select (file, button)).ToArray();
        Assert.NotEmpty(gray);
        Assert.Empty(gray.Where(at => at.button.Attribute("Background") != null || at.button.Attribute("Foreground") != null)
            .Select(at => $"{Path.GetFileName(at.file)}:{((IXmlLineInfo)at.button).LineNumber}"));
    }
}

public static class GrayButtonFaceScenario
{
    // Steps of lightness (CIE L*), where 0 is black and 100 is white.
    private const double Apart = 8, HoverApart = 2.5;

    // The lowest contrast any theme's delete button has. On a face as light as the gray button's it would be lower.
    private const double RedWords = 3.58;

    // The window and the dialogs, cards and bars, panes and lists, flyouts and menus, About's panel, and the file picker.
    private static readonly string[] Surfaces =
    [
        "BackgroundBrush", "OverlayWindowBrush", "TitleBarBrush", "FooterBackgroundBrush", "SurfaceBrush", "PaneBrush",
        "ContentPaneBrush", "ListPaneBrush", "MenuBackgroundBrush", "BgFlyout", "AboutPanelBrush", "FileDialogPaneBrush",
    ];

    private static readonly Dictionary<Brush, Color[]> Drawn = [];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        ThemeManager.GetSetting = key => key == "FilmGrain" ? "0" : null;
        var faults = new List<string>();
        try
        {
            var looks = from Theme theme in Enum.GetValues(typeof(Theme))
                        from Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null]
                        select (theme, accent);
            foreach (var (theme, accent) in looks)
            {
                ThemeManager.LoadDict(theme, accent);
                string name = $"{theme} {accent}";
                // 98SE's button is told apart by the bevel's black edge and Trash Polka's by its gray outline.
                string face = theme switch { Theme.SE98 => "BevelOuterDarkBrush", Theme.TrashPolka => "ChipEdgeBrush", _ => "ChipFaceBrush" };
                // None stands on the file picker's list pane, which is closer to the gray in Light.
                foreach (string surface in Surfaces.Where(surface => theme != Theme.Light || surface != "FileDialogPaneBrush"))
                    AtLeast(Distance(face, surface), Apart, $"{name}: {face} on {surface}");

                // A delete button is filled with red and its words read on that. 98SE's keeps its gray, and its words are red.
                var delete = new Button();
                KillerFamily.Theming.DangerButton.Paint(delete);
                if (theme == Theme.SE98) AtLeast(Words("DangerRed", Pixels(Of("SurfaceBrush"))), RedWords, $"{name}: the red words of a delete button");
                else AtLeast(Pixels((Brush)delete.FindResource("PrimaryButtonFaceBrush")).Min(b => ColorContrast.Contrast(Pixels((Brush)delete.FindResource("PrimaryButtonTextBrush"))[0], b)), 4.5, $"{name}: the words of a delete button");
                // The gray button with words. None stands on the file picker's list pane.
                if (theme is not (Theme.SE98 or Theme.TrashPolka))
                    foreach (string surface in Surfaces.Where(surface => surface != "FileDialogPaneBrush"))
                        AtLeast(Distance("SecondaryFaceBrush", surface), Apart, $"{name}: SecondaryFaceBrush on {surface}");
                foreach (string gray in new[] { "SecondaryFaceBrush", "SecondaryHoverFaceBrush" })
                    AtLeast(Words("SecondaryTextBrush", Pixels(Of(gray))), 4.5, $"{name}: the words on {gray}");
                if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } folder && accent is null or Accent.Blue or Accent.Yellow)
                    Picture(Path.Combine(folder, $"search-{name.Trim().Replace(' ', '-')}.png"));
                if (theme == Theme.SE98) continue;

                AtLeast(Words("TextBrush", Pixels(Of("ChipFaceBrush"))), 4.5, $"{name}: the words on it");
                if (theme == Theme.TrashPolka) continue;    // the pointer takes its artwork away and leaves a gray
                if (Pixels(Of("ButtonFaceBrush"))[0] != Pixels(Of("ChipFaceBrush"))[0]) faults.Add($"{name}: ButtonFaceBrush isn't the gray button's");
                if (Of("IconButtonFaceBrush") is not SolidColorBrush { Color.A: 0 }) faults.Add($"{name}: an icon has a face at rest");
                AtLeast(Distance("ChipHoverFaceBrush", "ChipFaceBrush"), HoverApart, $"{name}: the change under the pointer");
                AtLeast(Words("TextBrush", Pixels(Of("ChipHoverFaceBrush"))), 4.5, $"{name}: the words under the pointer");
            }
            Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults));
        }
        finally { app.Shutdown(); }

        void AtLeast(double is_, double least, string what)
        {
            if (is_ < least) faults.Add($"{what}: {is_:0.00}, and {least} is the least");
        }
    }

    // The search panel's own buttons, cut out of the window and drawn at twice their size, for someone to look at. This runs
    // in another program from a copy of the tests, so only this file's own path leads to the window's.
    private static void Picture(string file, [System.Runtime.CompilerServices.CallerFilePath] string here = "")
    {
        XName named = XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml");
        var window = XDocument.Load(Path.GetFullPath(Path.Combine(here, "..", "..", "Shell", "MainWindow.xaml")));
        var parts = window.Descendants().Where(e => (string?)e.Attribute(named) is "SearchActions" or "SearchAddFilterButton" || (string?)e.Attribute("Content") == "{DynamicResource Str_Btn_AddTerm}");
        var rows = new StackPanel { Width = 330, Margin = new Thickness(16) };
        foreach (var part in parts)
        {
            var copy = new XElement(part);
            foreach (var inside in copy.DescendantsAndSelf()) { inside.Attribute(named)?.Remove(); inside.Attribute("Click")?.Remove(); }
            var made = (FrameworkElement)System.Windows.Markup.XamlReader.Parse(copy.ToString());
            made.HorizontalAlignment = HorizontalAlignment.Left;
            made.Margin = new Thickness(0, 0, 0, 12);
            rows.Children.Add(made);
        }
        var answers = new StackPanel { Orientation = Orientation.Horizontal };
        foreach (var (words, style) in new[] { ("OK", "PrimaryButton"), ("Cancel", "SurfaceButton"), ("Delete", "") })
        {
            var button = new Button { Content = words, MinWidth = 80, Margin = new Thickness(0, 0, 8, 0), IsDefault = words == "Cancel" };
            if (style.Length > 0) button.Style = (Style)Application.Current.FindResource(style);
            else KillerFamily.Theming.DangerButton.Paint(button);
            answers.Children.Add(button);
        }
        rows.Children.Add(answers);
        var panel = new Border { Child = rows, Background = Of("BgFlyout") };
        panel.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        panel.Arrange(new Rect(panel.DesiredSize));
        panel.UpdateLayout();
        // The frame of a default button picks its color when it is loaded, which nothing is without a window.
        foreach (var frame in answers.Children.OfType<Button>().Select(b => b.Template.FindName("defaultFrame", b)).OfType<KillerFamily.Accessibility.FocusRing>())
            frame.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        panel.UpdateLayout();
        var picture = new RenderTargetBitmap((int)panel.ActualWidth * 2, (int)panel.ActualHeight * 2, 192, 192, PixelFormats.Pbgra32);
        picture.Render(panel);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var stream = File.Create(file);
        png.Save(stream);
    }

    private static Brush Of(string key) => (Brush)Application.Current.FindResource(key);

    /// <summary>How far apart two brushes are where they come closest. A gradient counts with every color it has.</summary>
    private static double Distance(string one, string other)
    {
        double[] others = [.. Pixels(Of(other)).Select(Lightness)];
        return Pixels(Of(one)).Select(Lightness).Min(l => others.Min(o => Math.Abs(l - o)));
    }

    private static double Words(string text, Color[] behind) => behind.Min(b => ColorContrast.Contrast(Pixels(Of(text))[0], b));

    private static double Lightness(Color c)
    {
        double y = ColorContrast.Luminance(c);
        return y > 216.0 / 24389 ? 116 * Math.Pow(y, 1.0 / 3) - 16 : y * 24389 / 27;
    }

    private static Color[] Pixels(Brush brush)
    {
        if (Drawn.TryGetValue(brush, out var known)) return known;
        const int size = 64;
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen()) draw.DrawRectangle(brush, null, new Rect(0, 0, size, size));
        var picture = new RenderTargetBitmap(size, size, 96, 96, PixelFormats.Pbgra32);
        picture.Render(visual);
        var pixels = new byte[size * size * 4];
        picture.CopyPixels(pixels, size * 4, 0);
        return Drawn[brush] = [.. Enumerable.Range(0, size * size).Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4])).Distinct()];
    }
}
