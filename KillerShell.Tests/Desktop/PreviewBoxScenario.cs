using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The previews without their window (PreviewLookTests.cs).</summary>
public static class PreviewBoxScenario
{
    internal static readonly (string Title, int Width, int Height, Color Color)[] Windows =
    [
        ("Budget for the spring tour", 1600, 900, Color.FromRgb(0x2F, 0x6F, 0xB5)), ("Notes", 540, 900, Color.FromRgb(0x4B, 0x8F, 0x5A)), ("Mail", 1170, 900, Color.FromRgb(0xB0, 0x55, 0x46)),
    ];
    internal static readonly (string Name, PreviewLook Look)[] Forms = [("plain", new(false, false)), ("frame", new(true, false)), ("title", new(false, true)), ("both", new(true, true))];

    public static void Run()
    {
        RuntimeComponentProcess.StartApplication();
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            foreach (double scale in new[] { 1, 1.25, 1.5 })
                foreach (var (form, look) in Forms)
                    for (int count = 1; count <= 3; count++)
                        Check(theme, scale, form, look, count);
        }

        // As the close button has them, and turned round.
        ThemeManager.Apply(Theme.Dark);
        LocaleManager.Apply(Locale.Ar);
        Check(Theme.Dark, 1, "title", new(false, true), 2, "-arabic");
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void Check(Theme theme, double scale, string form, PreviewLook look, int count, string more = "")
    {
        string name = $"{theme}-{(scale * 100).ToString("0", CultureInfo.InvariantCulture)}-{form}-{count}{more}".ToLowerInvariant();
        var shape = new BarShape(BarEdge.Bottom, 40);
        var shown = Windows.Take(count).ToList();
        var windows = shown.Select(w => new OpenWindow(IntPtr.Zero, w.Title, IntPtr.Zero, false, new TaskApp("", w.Title, ""))).ToList();
        var places = shown.Select(_ => new Border()).ToList();
        var box = new PreviewBox { Margin = PreviewBox.Halo, FlowDirection = LayoutDirection.Current };
        var sheet = new Grid { FlowDirection = LayoutDirection.Current };
        sheet.Children.Add(box);
        VisualTreeHelper.SetRootDpi(sheet, new DpiScale(scale, scale));
        sheet.UseLayoutRounding = true;
        box.Fill(windows, places, [.. shown.Select(w => new Size(w.Width / scale, w.Height / scale))], look, 240, shape, new Size(1800, 900), scale, (_, _) => { });
        sheet.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        sheet.Arrange(new Rect(sheet.DesiredSize));
        sheet.UpdateLayout();
        box.PaintUnder();
        sheet.UpdateLayout();
        Views.Pump(5);

        // Without a picture there is a hole where it goes, and around it only a shadow, unless the frame or the title is on.
        var bare = Views.Picture(sheet, scale);
        var alpha = Alpha(bare);
        int At(double x, double y) => alpha[(int)Math.Min(bare.PixelHeight - 1, y), (int)Math.Min(bare.PixelWidth - 1, x)];
        foreach (var place in places)
        {
            var at = LivePictures.PixelsOf(place, sheet, scale);
            Assert.True(At(at.Left + at.Width / 2, at.Top + at.Height / 2) <= 1, name + ": something is painted under a picture");
            Assert.True(At(at.Left + 1, at.Top + 1) <= 1, name + ": something is painted under a picture's corner");
        }
        int most = alpha.Cast<int>().Max();
        if (!look.Frame && !look.Title) Assert.True(theme == Theme.SE98 ? most <= 1 : most < 200, name + ": more than a shadow is painted, " + most);
        else Assert.Equal(255, most);
        var texts = Inside<TextBlock>(box).Select(text => text.Text).Where(text => shown.Any(w => text.Contains(w.Title))).ToList();
        Assert.Equal(look.Title ? count : 0, texts.Count);
        Assert.Equal(count, box.Cells.Count());
        // Each picture has its window's shape.
        foreach (var (place, window) in places.Zip(shown, (place, window) => (place, window)))
            Assert.True(Math.Abs(place.ActualWidth / place.ActualHeight - (double)window.Width / window.Height) < 0.03, name + ": a picture has lost its shape");

        if (scale == 1 && form == "plain" && more.Length == 0) Views.Write(Over(sheet, bare, places, shown, scale, corner: true), name + "-close");
        Views.Write(Over(sheet, bare, places, shown, scale, corner: false), name);

        box.Clear();
        sheet.UpdateLayout();
        Assert.Equal(0, Alpha(Views.Picture(sheet, scale)).Cast<int>().Max());
    }

    /// <summary>The previews over a pretend desktop, with drawn windows where Windows puts the live ones.</summary>
    private static BitmapSource Over(FrameworkElement sheet, BitmapSource bare, List<Border> places, List<(string Title, int Width, int Height, Color Color)> windows, double scale, bool corner)
    {
        if (corner)
        {
            var close = Inside<Border>(sheet).First(border => border is { Visibility: Visibility.Hidden, Child: Button });
            close.Visibility = Visibility.Visible;
            sheet.UpdateLayout();
            Views.Pump(5);
            bare = Views.Picture(sheet, scale);
            close.Visibility = Visibility.Hidden;
        }
        var drawing = new DrawingVisual();
        RenderOptions.SetBitmapScalingMode(drawing, BitmapScalingMode.HighQuality);
        using (var context = drawing.RenderOpen())
        {
            var all = new Rect(0, 0, bare.PixelWidth, bare.PixelHeight);
            context.DrawRectangle(new LinearGradientBrush(Color.FromRgb(0x8F, 0xB8, 0xD8), Color.FromRgb(0xE9, 0xD9, 0xBC), 60), null, all);
            context.DrawImage(bare, all);
            for (int i = 0; i < places.Count; i++)
            {
                var window = Window(windows[i]);
                foreach (var (to, from) in LivePictures.Parts(LivePictures.PixelsOf(places[i], sheet, scale), window.PixelWidth, window.PixelHeight, (int)Math.Round(PreviewBox.Corner * scale), cut: corner && i == 0, left: false))
                    context.DrawImage(new CroppedBitmap(window, new Int32Rect(from.Left, from.Top, from.Width, from.Height)), new Rect(to.Left, to.Top, to.Width, to.Height));
            }
        }
        var picture = new RenderTargetBitmap(bare.PixelWidth, bare.PixelHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        return picture;
    }

    private static BitmapSource Window((string Title, int Width, int Height, Color Color) window)
    {
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen()) Draw(context, window);
        var picture = new RenderTargetBitmap(window.Width, window.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawing);
        return picture;
    }

    internal static void Draw(DrawingContext context, (string Title, int Width, int Height, Color Color) window)
    {
        context.DrawRectangle(Brushes.White, null, new Rect(0, 0, window.Width, window.Height));
        context.DrawRectangle(new SolidColorBrush(window.Color), null, new Rect(0, 0, window.Width, 80));
        context.DrawText(new FormattedText(window.Title, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 44, Brushes.White, 1), new Point(24, 10));
        for (int line = 0; 150 + line * 60 < window.Height - 40; line++)
            context.DrawRectangle(new SolidColorBrush(Color.FromRgb(0xC4, 0xC9, 0xD0)), null, new Rect(50, 140 + line * 60, window.Width * (0.45 + line * 7 % 5 / 11.0), 22));
    }

    internal static int[,] Alpha(BitmapSource picture)
    {
        var pixels = new byte[picture.PixelWidth * picture.PixelHeight * 4];
        picture.CopyPixels(pixels, picture.PixelWidth * 4, 0);
        var alpha = new int[picture.PixelHeight, picture.PixelWidth];
        for (int y = 0; y < picture.PixelHeight; y++) for (int x = 0; x < picture.PixelWidth; x++) alpha[y, x] = pixels[(y * picture.PixelWidth + x) * 4 + 3];
        return alpha;
    }

    internal static IEnumerable<T> Inside<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }
}
