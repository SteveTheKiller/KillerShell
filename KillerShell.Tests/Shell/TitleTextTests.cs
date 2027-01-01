using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The title bar text beside the wordmark ("PowerShell Terminal") draws like KillerPDF's file name: Killer Sans
/// at 18 in FilenameBrush, Ideal formatting and ClearType. It inherited the window's Display formatting, which
/// hints Killer Sans into a thinner face that reads as another font. Builds the text without opening a window.
/// </summary>
public sealed class TitleTextTests
{
    [Fact]
    public Task TitleTextDrawsLikeKillerPdfFileName()
        => RuntimeComponentProcess.Run(nameof(TitleTextScenario));
}

public static class TitleTextScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                bool flat = theme == Theme.SE98;
                var host = new Grid();
                TextOptions.SetTextFormattingMode(host, TextFormattingMode.Display);
                var text = KillerShell.Shell.MainWindow.CreateTitleText();
                text.Text = "PowerShell Terminal";
                host.Children.Add(text);

                Assert.Same(app.FindResource("FileNameFont"), text.FontFamily);
                Assert.Same(app.FindResource("FilenameBrush"), text.Foreground);
                Assert.Same(app.FindResource("FileNameTransform"), text.RenderTransform);
                Assert.Equal(flat ? 11.0 : 18.0, text.FontSize);
                // On the 29px bar, a 3px top margin and a 3px drop put the text on the line "Killer" stands on in
                // the one piece of icon and name. Beside the name in letters it's 2 higher (PlainFileNameTransform).
                Assert.Equal(flat ? 0.0 : 3.0, ((TranslateTransform)text.RenderTransform).Y);
                Assert.Equal(flat ? 0.0 : 1.0, ((TranslateTransform)app.FindResource("PlainFileNameTransform")).Y);
                if (!flat)
                {
                    Assert.Equal(29.0, (double)app.FindResource("TitleBarHeight"));
                    Assert.Equal(new Thickness(4, 0, 0, 0), (Thickness)app.FindResource("TitleLogoMargin"));
                    Assert.Equal(3.0, ((TranslateTransform)app.FindResource("TitleLogoTransform")).Y);
                    Assert.Equal(new Thickness(0, -1, 4, 0), (Thickness)app.FindResource("PaneOuterMargin"));
                }
                Assert.Equal(new Thickness(flat ? 16 : 8, flat ? 0 : 3, 12, 0), text.Margin);
                Assert.Equal(TextFormattingMode.Ideal, TextOptions.GetTextFormattingMode(text));
                Assert.Equal(TextRenderingMode.ClearType, TextOptions.GetTextRenderingMode(text));
                Assert.Equal(ClearTypeHint.Enabled, RenderOptions.GetClearTypeHint(text));
                Assert.Null(text.Effect);
                if (!flat)
                {
                    // The face that actually draws the Latin text is the bundled Killer Sans file. The stack
                    // leads with a composite family (CJK at 90%, #490), which has no single glyph face of its
                    // own, so the check reads the glyph runs the text renders.
                    host.Measure(new Size(600, 40));
                    host.Arrange(new Rect(0, 0, 600, 40));
                    GlyphTypeface? drawn = FirstGlyphFace(VisualTreeHelper.GetDrawing(text));
                    Assert.True(drawn != null, theme + ": the title text draws glyphs");
                    Assert.Equal("KILLERSANS-REGULAR.TTF", Path.GetFileName(drawn!.FontUri.LocalPath).ToUpperInvariant());
                }
            }
        }
        finally { app.Shutdown(); }
    }

    private static GlyphTypeface? FirstGlyphFace(Drawing? drawing)
    {
        switch (drawing)
        {
            case GlyphRunDrawing run: return run.GlyphRun?.GlyphTypeface;
            case DrawingGroup group:
                foreach (Drawing child in group.Children)
                    if (FirstGlyphFace(child) is { } face) return face;
                return null;
            default: return null;
        }
    }
}
