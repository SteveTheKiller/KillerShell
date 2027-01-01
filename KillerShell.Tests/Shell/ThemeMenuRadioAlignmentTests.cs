using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerFamily.Windowing;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The theme menu's rings have to sit on the middle of their labels' capitals on every theme. A
// detached copy of the row passed while the real 98SE menu had every ring 1.5px above its label,
// because the flyout draws text in Display mode and the row's rounding depends on where it lands.
// So this opens the real flyout and measures its rows as rendered.
[Trait("Category", "Window")]
public sealed class ThemeMenuRadioAlignmentTests
{
    [Fact]
    public Task EveryThemeCentersTheMenuRingsOnTheirLabels() => RuntimeComponentProcess.Run(nameof(ThemeMenuRadioAlignmentScenario));
}

public static class ThemeMenuRadioAlignmentScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var menu = (ContextMenu)fixture.Window.FindName("ThemeFlyout");
        var failures = new List<string>();
        // 100%, and two app sizes. The flyout is drawn at the app size, with Ideal text at any size but 100% (Controls/DialogScale.cs).
        foreach (double scale in new[] { 1.0, 1.1, 1.25 })
        {
            fixture.Window.ApplyAppScale(scale);
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
            {
                ThemeManager.Apply(theme);
                menu.IsOpen = true;
                ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
                failures.AddRange(Measure(menu, $"{theme} at {scale:P0}", scale));
                menu.IsOpen = false;
                ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
            }
        }
        fixture.Window.ApplyAppScale(1.0);
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static IEnumerable<string> Measure(ContextMenu menu, string theme, double scale)
    {
        // Only the rings and the labels are colored, so the render shows nothing else in pure red or blue.
        // Every label reads HHHH: capitals only, so a descender never stretches the measured rows.
        // 98SE's unticked box is the sunken edge drawn over the ring, so that is red as well.
        menu.Resources["DimTextBrush"] = new SolidColorBrush(Color.FromRgb(255, 0, 0));
        menu.Resources["PaneBevelDarkBrush"] = menu.Resources["DimTextBrush"];
        menu.Resources["PaneBevelLightBrush"] = menu.Resources["DimTextBrush"];
        menu.Resources["EmptyBoxEdgeBrush"] = menu.Resources["DimTextBrush"];   // the ring beside cut paper
        menu.Resources["TextBrush"] = new SolidColorBrush(Color.FromRgb(0, 0, 255));
        menu.Resources["RadioWellBrush"] = Brushes.Transparent;
        menu.Resources["MenuBackgroundBrush"] = Brushes.White;
        var rows = new List<(ToggleButton Row, object Content)>();
        Walk(menu, rows);
        foreach (var (row, _) in rows) row.Content = "HHHH";
        for (int pass = 0; pass < 3; pass++)
            menu.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => menu.UpdateLayout()));

        double drawn = DialogScale.MenuScale(menu);
        Assert.True(Math.Abs(drawn - scale) < 0.001, $"{theme}: the theme menu is drawn at {drawn:P0}");
        var mode = scale == 1 ? TextFormattingMode.Display : TextFormattingMode.Ideal;
        var root = menu;
        // The picture has the flyout as it is drawn, but places inside it are told at 100%.
        Rect Shown(FrameworkElement part)
        {
            var box = part.TransformToAncestor(root).TransformBounds(new Rect(part.RenderSize));
            box.Scale(scale, scale);
            return box;
        }
        int w = (int)Math.Ceiling(root.ActualWidth * scale), h = (int)Math.Ceiling(root.ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(root);
        var px = new byte[w * h * 4];
        bitmap.CopyPixels(px, w * 4, 0);

        var failures = new List<string>();
        int measured = 0;
        foreach (var (row, content) in rows)
        {
            row.Content = content;
            if (row.IsChecked == true) continue;   // the checked ring and label share PrimaryBrush
            var ring = row.Template.FindName("edge", row) is FrameworkElement { IsVisible: true } cut ? cut : (FrameworkElement)row.Template.FindName("ring", row);
            Rect ringBox = Shown(ring);
            Rect rowBox = Shown(row);
            var ringRows = Rows(px, w, h, ringBox.Left, ringBox.Right, rowBox.Top, rowBox.Bottom, red: true);
            var capRows = Rows(px, w, h, ringBox.Right + 1, rowBox.Right, rowBox.Top, rowBox.Bottom, red: false);
            if (ringRows is null || capRows is null)
            {
                failures.Add($"{theme}: a {row.GetType().Name} row did not render its ring or label");
                continue;
            }
            measured++;
            double offset = (ringRows.Value.Top + ringRows.Value.Bottom) / 2.0 - (capRows.Value.Top + capRows.Value.Bottom) / 2.0;
            if (TextOptions.GetTextFormattingMode(row) != mode)
                failures.Add($"{theme}: theme menu text is {TextOptions.GetTextFormattingMode(row)}, not {mode}");
            if (Math.Abs(offset) > 0.5 * scale)
                failures.Add($"{theme}: ring rows {ringRows.Value.Top}-{ringRows.Value.Bottom}, capitals {capRows.Value.Top}-{capRows.Value.Bottom}, ring is {Math.Abs(offset):0.#}px {(offset < 0 ? "high" : "low")} ({TextOptions.GetTextFormattingMode(row)} text)");
        }
        if (measured == 0) failures.Add($"{theme}: no theme menu rows measured");
        menu.Resources.Remove("DimTextBrush");
        menu.Resources.Remove("PaneBevelDarkBrush");
        menu.Resources.Remove("PaneBevelLightBrush");
        menu.Resources.Remove("EmptyBoxEdgeBrush");
        menu.Resources.Remove("TextBrush");
        menu.Resources.Remove("RadioWellBrush");
        menu.Resources.Remove("MenuBackgroundBrush");
        return failures;
    }

    private static (int Top, int Bottom)? Rows(byte[] px, int w, int h, double left, double right, double top, double bottom, bool red)
    {
        int x0 = Math.Max(0, (int)Math.Floor(left)), x1 = Math.Min(w - 1, (int)Math.Ceiling(right));
        int y0 = Math.Max(0, (int)Math.Floor(top)), y1 = Math.Min(h - 1, (int)Math.Ceiling(bottom));
        int first = -1, last = -1;
        for (int y = y0; y <= y1; y++)
            for (int x = x0; x <= x1; x++)
            {
                int i = (y * w + x) * 4;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                bool hit = red ? r > 200 && g < 120 && b < 120 : b > 200 && r < 120 && g < 120;
                if (!hit) continue;
                if (first < 0) first = y;
                last = y;
                break;
            }
        return first < 0 ? null : (first, last);
    }

    private static void Walk(DependencyObject node, List<(ToggleButton, object)> rows)
    {
        if (node is ToggleButton t && t.Content is string text && t.Template?.FindName("ring", t) is FrameworkElement)
            rows.Add((t, text));
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++) Walk(VisualTreeHelper.GetChild(node, i), rows);
    }
}
