using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Selected words can be read in the terminal and in an open document, and the selection can be seen, as both are
/// drawn, in every theme and color. 98SE has its own look.</summary>
public sealed class SelectionFillTests
{
    [Fact]
    public Task SelectedWordsCanBeReadAndSeenInEveryTheme() => RuntimeComponentProcess.Run(nameof(SelectionFillScenario), 240000);
}

public static class SelectionFillScenario
{
    private const int Wide = 400, High = 120;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        ThemeManager.GetSetting = key => key == "FilmGrain" ? "0" : null;
        string file = System.IO.Path.GetTempFileName();
        // Full blocks with gaps between them: every pixel is the letters' color or what is behind them. The red ones are a program's own.
        const string words = "\u2588 \u2588 \u2588 \u2588 \u2588 \u2588", red = "\u001b[31m" + words + "\u001b[0m";
        try
        {
            var faults = new List<string>();
            using var source = new HwndSource(new HwndSourceParameters("selection") { WindowStyle = unchecked((int)0x80000000), Width = Wide, Height = High });
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
            {
                if (theme == Theme.SE98) continue;
                foreach (Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null])
                {
                    ThemeManager.LoadDict(theme, accent);
                    foreach (bool colored in new[] { false, true })
                    {
                        // A program's own colors keep their look where the selection is see-through.
                        if (colored && !SelectionFill.IsSolid) continue;
                        var terminal = new TerminalControl(TerminalSkin.Default);
                        Show(terminal, "TerminalBackgroundBrush");
                        terminal.StartDemo(colored ? red : words);
                        var plain = Draw();
                        terminal.SelectAll();
                        Check(colored ? "red words in the terminal" : "the terminal", plain, Draw());
                    }
                    var editor = new KillerShell.Editing.EditorControl(file) { Text = words };
                    Show(editor, "EditorBackgroundBrush");
                    editor.ApplyTheme();
                    var unselected = Draw();
                    editor.SelectAll();
                    Check("a document", unselected, Draw());

                    void Check(string where, List<Color> before, List<Color> after)
                    {
                        Color ground = before[0], fill = after[0];
                        double contrast = after.Skip(1).Select(c => ColorContrast.Contrast(c, fill)).DefaultIfEmpty(1).Max();
                        if (contrast < 4.5) faults.Add($"{theme} {accent}, {where}: the words have {contrast:0.00} to 1 on {fill}");
                        if (Apart(ground, fill) < 14) faults.Add($"{theme} {accent}, {where}: the selection {fill} is {Apart(ground, fill):0.0} from {ground}");
                    }
                }
            }
            Assert.True(faults.Count == 0, faults.Count + " faults" + Environment.NewLine + string.Join(Environment.NewLine, faults));

            void Show(FrameworkElement what, string ground)
            {
                var page = new Border { Child = what };
                page.Background = KillerFamily.Theming.PaneColors.Find(ground) as Brush;
                source.RootVisual = page;
                page.Measure(new Size(Wide, High));
                page.Arrange(new Rect(0, 0, Wide, High));
                Settle();
            }

            // The colors of the written part of the first line, what is behind the words first.
            List<Color> Draw()
            {
                Settle();
                var page = (Border)source.RootVisual;
                page.UpdateLayout();
                var picture = new RenderTargetBitmap(Wide, High, 96, 96, PixelFormats.Pbgra32);
                picture.Render(page);
                var area = Written(page);
                var pixels = new byte[area.Width * area.Height * 4];
                picture.CopyPixels(area, pixels, area.Width * 4, 0);
                var all = Enumerable.Range(0, pixels.Length / 4).Select(i => Color.FromRgb(pixels[i * 4 + 2], pixels[i * 4 + 1], pixels[i * 4])).ToList();
                // The middle of the first gap. The blocks are every second cell.
                double cell = area.Width / 11.0;
                Color gap = all[area.Width * (area.Height / 2) + (int)(cell * 1.5)];
                return [gap, .. all.GroupBy(c => c).Where(g => g.Count() >= 20 && g.Key != gap).Select(g => g.Key)];
            }
        }
        finally { app.Shutdown(); System.IO.File.Delete(file); }
    }

    private static Int32Rect Written(Border page)
    {
        if (page.Child is TerminalControl)
            return new Int32Rect(4, 6, (int)(11 * Field<double>(page.Child, "_cellW")), (int)Field<double>(page.Child, "_cellH") - 6);
        var editor = (KillerShell.Editing.EditorControl)page.Child;
        var view = editor.TextArea.TextView;
        view.EnsureVisualLines();
        var line = view.GetVisualLine(1)!.TextLines[0];
        var at = view.TranslatePoint(new Point(0, 0), page);
        return new Int32Rect((int)Math.Ceiling(at.X), (int)at.Y + 4, (int)line.Width, (int)line.Height - 6);
    }

    private static T Field<T>(object from, string name) =>
        (T)from.GetType().GetField(name, System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(from)!;

    private static void Settle() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);

    /// <summary>How far apart two colors look (CIELAB, straight line).</summary>
    private static double Apart(Color one, Color other)
    {
        var (l1, a1, b1) = Lab(one);
        var (l2, a2, b2) = Lab(other);
        return Math.Sqrt((l1 - l2) * (l1 - l2) + (a1 - a2) * (a1 - a2) + (b1 - b2) * (b1 - b2));

        static (double, double, double) Lab(Color color)
        {
            double r = Linear(color.R), g = Linear(color.G), b = Linear(color.B);
            double x = F((0.4124 * r + 0.3576 * g + 0.1805 * b) / 0.95047), y = F(0.2126 * r + 0.7152 * g + 0.0722 * b), z = F((0.0193 * r + 0.1192 * g + 0.9505 * b) / 1.08883);
            return (116 * y - 16, 500 * (x - y), 200 * (y - z));
        }
        static double F(double v) => v > 0.008856 ? Math.Pow(v, 1 / 3.0) : 7.787 * v + 16 / 116.0;
        static double Linear(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
    }
}
