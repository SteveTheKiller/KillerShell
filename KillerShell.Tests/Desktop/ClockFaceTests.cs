using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>How big the taskbar's clock is, drawn as on the bar but without a window.</summary>
public sealed class ClockFaceTests
{
    [Fact]
    public Task ALargeClockFillsTheBar() => RuntimeComponentProcess.Run(nameof(ClockFillScenario), 240000);

    [Fact]
    public Task AClockNeverCrowdsTheBar() => RuntimeComponentProcess.Run(nameof(ClockRoomScenario), 120000);

    [Fact]
    public Task TheSettingsPreviewIsTheBarsClock() => RuntimeComponentProcess.Run(nameof(ClockPreviewScenario), 120000);

    [EvidenceFact]
    public Task PicturesOfEveryClock() => RuntimeComponentProcess.Run(nameof(ClockPicturesScenario), 120000);
}

internal static class ClockLook
{
    internal static readonly DateTime Now = new(2026, 12, 23, 10, 28, 36);

    internal static Application Start()
    {
        var app = RuntimeComponentProcess.StartApplication();
        app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/BarStyles.xaml") });
        CultureInfo.CurrentCulture = new CultureInfo("en-US", false);
        return app;
    }

    internal static BarClock Clock(BarShape shape) => new() { Now = () => Now, Shape = shape };

    /// <summary>The clock on a black strip as thick as the bar.</summary>
    internal static Border Strip(BarShape shape)
    {
        var strip = new Border { Background = Brushes.Black, UseLayoutRounding = true, Child = Clock(shape) };
        if (shape.Upright) strip.Width = shape.Size;
        else strip.Height = shape.Size;
        Lay(strip);
        return strip;
    }

    internal static void Lay(FrameworkElement part)
    {
        part.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        part.Arrange(new Rect(part.DesiredSize));
        part.UpdateLayout();
    }

    /// <summary>Where a white clock is drawn on its strip, in the bar's own units. Its glow doesn't count.</summary>
    internal static Rect Ink(FrameworkElement strip, double scale = 1)
    {
        int width = (int)Math.Ceiling(strip.ActualWidth * scale), height = (int)Math.Ceiling(strip.ActualHeight * scale);
        var pixels = new byte[width * height * 4];
        Draw(strip, scale).CopyPixels(pixels, width * 4, 0);
        int left = width, top = height, right = -1, bottom = -1;
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                if (pixels[(y * width + x) * 4 + 1] < 160) continue;
                (left, right) = (Math.Min(left, x), Math.Max(right, x));
                (top, bottom) = (Math.Min(top, y), y);
            }
        Assert.True(right >= 0, "Nothing is drawn.");
        return new Rect(left / scale, top / scale, (right - left + 1) / scale, (bottom - top + 1) / scale);
    }

    internal static RenderTargetBitmap Draw(FrameworkElement part, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(part.ActualWidth * scale), (int)Math.Ceiling(part.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(part);
        return bitmap;
    }

    internal static string Name(string style) => style.Length == 0 ? "Text" : style;
}

/// <summary>A large clock leaves only a few pixels free across the bar, as the start button does, whatever its face, the bar's
/// thickness, its edge or the screen's scale.</summary>
public static class ClockFillScenario
{
    public static void Run()
    {
        var app = ClockLook.Start();
        var wrong = new List<string>();
        try
        {
            foreach (string style in ClockFace.Styles)
                foreach (int thickness in new[] { BarShape.Smallest, BarShape.FirstSize, 48, BarShape.Largest })
                {
                    string name = ClockLook.Name(style) + " on " + thickness;
                    foreach (double scale in new[] { 1, 1.25, 1.5 })
                    {
                        var level = Ink(BarEdge.Bottom, "Large", scale);
                        Few("above", level.Top);
                        Few("below", thickness - level.Bottom);
                        var upright = Ink(BarEdge.Left, "Large", scale);
                        Few("left", upright.Left);
                        Few("right", thickness - upright.Right);

                        void Few(string where, double gap)
                        {
                            if (gap < 0.5 || gap > Math.Max(4, thickness * 0.09)) wrong.Add($"{name} at {scale}: {gap:0.#} free {where}");
                        }
                    }
                    double small = Ink(BarEdge.Bottom, "Small").Height, medium = Ink(BarEdge.Bottom, "").Height, large = Ink(BarEdge.Bottom, "Large").Height;
                    if (!(small < medium && medium < large)) wrong.Add($"{name}: small {small}, medium {medium}, large {large}");

                    // The flip clock's cards are dark on a dark bar, so here they are white.
                    Rect Ink(BarEdge edge, string size, double scale = 1)
                    {
                        var strip = ClockLook.Strip(new BarShape(edge, thickness) { ClockStyle = style, ClockSize = size, ClockColor = "White" });
                        if (style == ClockFace.Flip)
                            foreach (var card in MenuBarTabBlendScenario.Descendants<Border>(strip).Where(border => border.CornerRadius.TopLeft == 3 && border is not CutFace)) card.Background = Brushes.White;
                        strip.UpdateLayout();
                        return ClockLook.Ink(strip, scale);
                    }
                }
        }
        finally { app.Shutdown(); }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}

/// <summary>On a short bar the clock shrinks before the tray's icons lose their place, and all of it stays on the bar.</summary>
public static class ClockRoomScenario
{
    public static void Run()
    {
        var app = ClockLook.Start();
        var wrong = new List<string>();
        try
        {
            using var icons = new WindowIcons();
            foreach (string style in ClockFace.Styles)
                foreach (int thickness in new[] { BarShape.Smallest, 48, BarShape.Largest })
                    foreach (bool dock in new[] { false, true })
                    {
                        const double long_ = 700;
                        var shape = new BarShape(BarEdge.Bottom, thickness) { ClockStyle = style, ClockSize = "Large", ClockSeconds = true, ClockDate = "dddd, d. MMMM yyyy", ClockTime = "h:mm tt", Dock = dock };
                        var tasks = new TaskStrip(icons, (_, _, _) => { }) { Shape = shape };
                        var tray = new Border { Width = 220 };
                        var clock = ClockLook.Clock(shape);
                        var row = new BarRow(tasks) { Most = dock ? long_ : double.NaN };
                        row.Put([tasks, tray, clock], false);
                        row.Measure(new Size(long_, thickness));
                        row.Arrange(new Rect(0, 0, long_, thickness));
                        row.UpdateLayout();

                        var bar = new Rect(-0.5, -0.5, long_ + 1, thickness + 1);
                        string name = $"{ClockLook.Name(style)} on {thickness}{(dock ? ", a dock" : "")}";
                        var face = (FrameworkElement)clock.Content;
                        foreach (var (what, part) in new (string, FrameworkElement)[] { ("tray", tray), ("clock", clock), ("face", face) })
                        {
                            var place = part.TransformToAncestor(row).TransformBounds(new Rect(part.RenderSize));
                            if (!bar.Contains(place)) wrong.Add($"{name}: the {what} is at {place}");
                        }
                        if (face.RenderSize.Width > clock.ActualWidth || clock.ActualWidth > long_ / 2) wrong.Add($"{name}: the face is {face.RenderSize.Width} wide in {clock.ActualWidth}");
                    }
        }
        finally { app.Shutdown(); }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));
    }
}

/// <summary>The strip in Settings is as thick as the bar, and the clock on it as big as the bar's.</summary>
public static class ClockPreviewScenario
{
    public static void Run()
    {
        var app = ClockLook.Start();
        var wrong = new List<string>();
        try
        {
            var dialog = new AppSettingsDialog();
            dialog.Open("clock");   // a part is outside the window until its page is open, and is not laid out there
            foreach (string style in ClockFace.Styles)
                foreach (int thickness in new[] { BarShape.FirstSize, 48 })
                    foreach (var edge in new[] { BarEdge.Bottom, BarEdge.Left })
                        foreach (var (size, _) in ClockFace.Sizes)
                        {
                            var shape = new BarShape(edge, thickness) { ClockStyle = style, ClockSize = size };
                            MainWindow.ShowClockPreview(dialog, shape, ClockLook.Now);
                            var strip = dialog.TaskbarClockPreview;
                            ClockLook.Lay(strip);
                            var bar = Face(ClockLook.Strip(shape));
                            var preview = Face(strip);
                            if (Math.Abs((shape.Upright ? strip.ActualWidth : strip.ActualHeight) - thickness) > 0.5)
                                wrong.Add($"{ClockLook.Name(style)} {size} {edge} {thickness}: the strip is {strip.RenderSize}");
                            if (Math.Abs(bar.Width - preview.Width) > 0.5 || Math.Abs(bar.Height - preview.Height) > 0.5) wrong.Add($"{ClockLook.Name(style)} {size} {edge} {thickness}: {bar} on the bar and {preview} in Settings");
                        }

            // Grayed out, the font looks like the boxes around it: with the taskbar off, whatever face it has.
            dialog.ClockRows.IsEnabled = false;
            foreach (string style in ClockFace.Styles)
            {
                MainWindow.ShowClockPreview(dialog, new BarShape(BarEdge.Bottom, 48) { ClockStyle = style }, ClockLook.Now);
                foreach (var box in new[] { dialog.TaskbarClockFont, dialog.TaskbarClockSize }) { box.ApplyTemplate(); box.UpdateLayout(); }
                if (dialog.TaskbarClockFont.Opacity != dialog.TaskbarClockSize.Opacity)
                    wrong.Add($"{ClockLook.Name(style)}: the font's opacity is {dialog.TaskbarClockFont.Opacity} and the size's {dialog.TaskbarClockSize.Opacity}");
            }
        }
        finally { app.Shutdown(); }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong));

        // As it is drawn, after any shrinking.
        static Size Face(FrameworkElement strip)
        {
            var box = MenuBarTabBlendScenario.Descendants<Viewbox>(strip).First();
            var face = (FrameworkElement)box.Child;
            return face.TransformToAncestor(strip).TransformBounds(new Rect(face.RenderSize)).Size;
        }
    }
}

/// <summary>One sheet for each bar: every face at every size, with the start button and a few of the tray's icons beside it.</summary>
public static class ClockPicturesScenario
{
    public static void Run()
    {
        var app = ClockLook.Start();
        try
        {
            ThemeManager.LoadDict(Theme.TrashPolka, Accent.Red);
            app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/KillerShell;component/Desktop/BarStyles.xaml") });
            foreach (int thickness in new[] { BarShape.FirstSize, 48 }) Sheet(thickness, BarEdge.Bottom, false);
            Sheet(BarShape.FirstSize, BarEdge.Bottom, true);
            Sheet(48, BarEdge.Left, false);
            // The bar turns around in a right-to-left language, and the clock's digits don't.
            CultureInfo.CurrentCulture = new CultureInfo("fa-IR", false);
            Sheet(BarShape.FirstSize, BarEdge.Bottom, false, FlowDirection.RightToLeft);
        }
        finally { app.Shutdown(); }
    }

    private static void Sheet(int thickness, BarEdge edge, bool seconds, FlowDirection direction = FlowDirection.LeftToRight)
    {
        var sheet = new Grid { FlowDirection = direction, Background = new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3A)) };
        for (int column = 0; column < 4; column++) sheet.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        for (int row = 0; row <= ClockFace.Styles.Length; row++) sheet.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
        for (int column = 0; column < 3; column++) Put(new TextBlock { Text = new[] { "Small", "Medium", "Large" }[column], Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI"), Margin = new Thickness(8, 6, 8, 2) }, 0, column + 1);
        for (int row = 0; row < ClockFace.Styles.Length; row++)
        {
            string style = ClockFace.Styles[row];
            Put(new TextBlock { Text = ClockLook.Name(style), Foreground = Brushes.White, FontFamily = new FontFamily("Segoe UI"), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 8, 0) }, row + 1, 0);
            for (int column = 0; column < 3; column++)
                Put(Bar(new BarShape(edge, thickness) { ClockStyle = style, ClockSize = ClockFace.Sizes[column].Value, ClockSeconds = seconds, ClockColor = style is ClockFace.Led or ClockFace.Flip ? "Green" : "" }), row + 1, column + 1);
        }
        var page = new Border { Child = sheet };   // which is where WPF turns the sheet around
        ClockLook.Lay(page);
        ClockLook.Lay(page);

        string directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE")!;
        Directory.CreateDirectory(directory);
        var png = new PngBitmapEncoder();
        png.Frames.Add(BitmapFrame.Create(ClockLook.Draw(page, 2)));
        using var file = File.Create(Path.Combine(directory, $"clocks-{(edge == BarEdge.Bottom ? "level" : "upright")}-{thickness}{(seconds ? "-seconds" : "")}{(direction == FlowDirection.RightToLeft ? "-persian" : "")}.png"));
        png.Save(file);

        void Put(UIElement part, int row, int column)
        {
            Grid.SetRow(part, row);
            Grid.SetColumn(part, column);
            sheet.Children.Add(part);
        }
    }

    private static Border Bar(BarShape shape)
    {
        var parts = new StackPanel { Orientation = shape.Upright ? Orientation.Vertical : Orientation.Horizontal };
        parts.Children.Add(new AppIcon { Source = BarMenu.Artwork(), Width = shape.Size - 2, Height = shape.Size - 2, Margin = new Thickness(1) });
        foreach (string glyph in new[] { "\uE702", "\uE767", "\uEA8F" })
        {
            var icon = new TextBlock { Text = glyph, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = shape.Size >= 48 ? 16 : 14, Margin = shape.Upright ? new Thickness(0, 7, 0, 7) : new Thickness(7, 0, 7, 0), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            icon.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            parts.Children.Add(icon);
        }
        parts.Children.Add(ClockLook.Clock(shape));
        var bar = new Border { Child = parts, UseLayoutRounding = true,BorderThickness = shape.Upright ? new Thickness(0, 0, 1, 0) : new Thickness(0, 1, 0, 0), Margin = new Thickness(8), HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top };
        if (shape.Upright) bar.Width = shape.Size;
        else bar.Height = shape.Size;
        bar.SetResourceReference(Border.BackgroundProperty, "FooterBackgroundBrush");
        bar.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
        return bar;
    }
}
