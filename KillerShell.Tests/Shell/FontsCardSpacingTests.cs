using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The Fonts card follows the dialog rule: content 8px in from the card's sides, top and bottom,
/// 8px between groups, 4px between pieces that sit side by side. Measured on the laid-out card.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class FontsCardSpacingTests
{
    [Fact]
    public Task TheFontsCardUsesEightAndFour()
        => RuntimeComponentProcess.Run(nameof(FontsCardSpacingScenario));
}

public static class FontsCardSpacingScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1200;
        window.Height = 800;
        var report = new System.Collections.Generic.List<string>();
        bool failed = false;

        foreach (var theme in new[] { Theme.TrashPolka, Theme.Dark })
        {
            ThemeManager.Apply(theme);
            ((Button)window.FindName("FontsRowBtn")).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            var overlay = (Grid)window.FindName("FontsOverlay");
            ShellWindowFixture.PumpUntil(() => overlay.IsVisible && overlay.ActualWidth > 0, diagnostic: () => "Fonts card never showed");
            window.UpdateLayout();
            var card = overlay.Children.OfType<Border>().First();
            double inL = card.BorderThickness.Left, inT = card.BorderThickness.Top;
            double innerW = card.ActualWidth - card.BorderThickness.Left - card.BorderThickness.Right;
            double innerH = card.ActualHeight - card.BorderThickness.Top - card.BorderThickness.Bottom;
            Rect At(FrameworkElement e)
            {
                var r = e.TransformToAncestor(card).TransformBounds(new Rect(e.RenderSize));
                r.Offset(-inL, -inT);
                return r;
            }
            // Without the room around them for the marker stroke of a heading.
            Rect Words(TextBlock t)
            {
                var r = At(t);
                return new Rect(r.Left + t.Padding.Left, r.Top + t.Padding.Top, r.Width - t.Padding.Left - t.Padding.Right, r.Height - t.Padding.Top - t.Padding.Bottom);
            }
            var app = At((FrameworkElement)window.FindName("FontAppCombo"));
            var term = At((FrameworkElement)window.FindName("FontTermCombo"));
            var termSlider = At((FrameworkElement)window.FindName("FontTermSize"));
            var termLabel = At((FrameworkElement)window.FindName("FontTermSizeLabel"));
            var editorSlider = At((FrameworkElement)window.FindName("FontEditorSize"));
            var heading = MenuBarTabBlendScenario.Descendants<TextBlock>(card)
                .Where(t => t.IsVisible && t.FontSize >= 18).Select(Words).OrderBy(r => r.Top).First();
            var hint = MenuBarTabBlendScenario.Descendants<TextBlock>(card)
                .Where(t => t.IsVisible && t.TextWrapping == TextWrapping.Wrap && t.FontSize < 11).Select(t => At(t)).OrderBy(r => r.Bottom).Last();

            void Expect(string what, double actual, double want)
            {
                bool ok = Math.Abs(actual - want) < 0.6;
                failed |= !ok;
                report.Add($"{theme} {what}: {actual:0.#}{(ok ? "" : "  <-- want " + want)}");
            }
            Expect("box left", app.Left, 8);
            Expect("box right", innerW - app.Right, 8);
            Expect("heading left", heading.Left, 8);
            Expect("heading top", heading.Top, theme == Theme.SE98 ? 20 : 8);
            Expect("heading to first label", MenuBarTabBlendScenario.Descendants<TextBlock>(card)
                .Where(t => t.IsVisible && t.FontSize == 10).Select(t => At(t)).OrderBy(r => r.Top).First().Top - heading.Bottom, 8);
            Expect("app box to terminal label", term.Top - app.Bottom - 4 - MenuBarTabBlendScenario.Descendants<TextBlock>(card)
                .Where(t => t.IsVisible && t.FontSize == 10).Select(t => At(t)).OrderBy(r => r.Top).ElementAt(1).Height, 8);
            Expect("terminal box to slider", termSlider.Top - term.Bottom, 8);
            Expect("slider to size", termLabel.Left - termSlider.Right, 4);
            Expect("size right", innerW - termLabel.Right, 8);
            Expect("hint bottom", innerH - hint.Bottom, 20);
            _ = editorSlider;

            Capture(card, theme + "-fonts");
            overlay.Visibility = Visibility.Collapsed;
        }

        Assert.False(failed, string.Join(Environment.NewLine, report));
    }

    private static void Capture(FrameworkElement card, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        // The card fades in, so settle it at full opacity, and draw it through a brush so its place in the window
        // does not offset the picture.
        var overlay = (UIElement)VisualTreeHelper.GetParent(card);
        overlay.BeginAnimation(UIElement.OpacityProperty, null);
        overlay.Opacity = 1;
        card.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { }));
        int w = (int)Math.Ceiling(card.ActualWidth) + 16, h = (int)Math.Ceiling(card.ActualHeight) + 16;
        var visual = new DrawingVisual();
        using (var dc = visual.RenderOpen())
        {
            dc.DrawRectangle(new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)), null, new Rect(0, 0, w, h));
            dc.DrawRectangle(new VisualBrush(card), null, new Rect(8, 8, card.ActualWidth, card.ActualHeight));
        }
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
