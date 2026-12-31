using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// A color to pick is a raised piece of paper: light at its top and left, dark at its bottom and right. 98SE's are flat.
[Trait("Category", "Window")]
public sealed class ColorPickEdgesTests
{
    [Fact]
    public Task TheThemeMenusColorsStandOut() => RuntimeComponentProcess.Run(nameof(ColorPickEdgesScenario));

    [Fact]
    public Task FilmGrainStaysBehindWhatCanBeClicked() => RuntimeComponentProcess.Run(nameof(CardGrainScenario));
}

/// <summary>Film grain belongs to a card's paper. A color, a word or a button on the card is drawn over it, not under.</summary>
public static class CardGrainScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        ThemeManager.Apply(Theme.Dark);
        var window = fixture.Window;
        var wrong = new List<string>();

        var menu = (ContextMenu)window.FindName("ThemeFlyout");
        menu.IsOpen = true;
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
        menu.UpdateLayout();
        Views.Save(menu, "theme-menu-grain", 3);
        for (int i = 0; i < 8; i++)
        {
            var piece = (FrameworkElement)window.FindName("AccentStripDot" + i);
            double spread = SpreadAlong(menu, piece);
            if (spread > 1) wrong.Add($"theme menu, {piece.Tag}: {spread:0.0}");
        }
        menu.IsOpen = false;

        // The other cards by their order: whatever is drawn last lies on top.
        var languages = (ContextMenu)window.FindName("LangMenu");
        languages.IsOpen = true;
        ShellWindowFixture.PumpUntil(() => languages.IsOpen && languages.ActualHeight > 0);
        Order("language menu", languages);
        languages.IsOpen = false;
        Order("search card", ((System.Windows.Controls.Primitives.Popup)window.FindName("TitleSearchPopup")).Child);
        Order("more tools", window.LeftPane.OverflowPopup.Child);
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));

        void Order(string card, DependencyObject root)
        {
            var grain = window.TryFindResource("FlyoutGrain");
            var drawn = All(root).ToList();
            int last = drawn.FindLastIndex(e => e is FrameworkElement f && ReferenceEquals(f.Style, grain));
            int content = drawn.FindIndex(e => e is ItemsPresenter or ScrollViewer or StackPanel);
            if (last < 0 || content < 0) wrong.Add($"{card}: grain {last}, content {content}");
            else if (last > content) wrong.Add($"{card}: the grain lies over the content");
        }
    }

    private static IEnumerable<DependencyObject> All(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var below in All(VisualTreeHelper.GetChild(root, i))) yield return below;
    }

    /// <summary>How much a line across the middle of a piece changes. A color runs from top to bottom, so it is one shade along a line.</summary>
    private static double SpreadAlong(FrameworkElement card, FrameworkElement piece)
    {
        var picture = new RenderTargetBitmap((int)Math.Ceiling(card.ActualWidth), (int)Math.Ceiling(card.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        picture.Render(card);
        var middle = piece.TranslatePoint(new Point(piece.ActualWidth / 2, piece.ActualHeight / 2), card);
        const int width = 12;
        var px = new byte[width * 4];
        picture.CopyPixels(new Int32Rect((int)middle.X - width / 2, (int)middle.Y, width, 1), px, width * 4, 0);
        double[] light = [.. Enumerable.Range(0, width).Select(x => px[x * 4] * 0.11 + px[x * 4 + 1] * 0.59 + px[x * 4 + 2] * 0.3)];
        return light.Max() - light.Min();
    }
}

public static class ColorPickEdgesScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var menu = (ContextMenu)fixture.Window.FindName("ThemeFlyout");
        var wrong = new List<string>();
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.Black, Theme.TrashPolka, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            menu.IsOpen = true;
            ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
            fixture.Window.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => menu.UpdateLayout()));
            Views.Save(menu, "theme-menu-" + theme.ToString().ToLowerInvariant(), 3);
            for (int i = 0; i < 8; i++)
            {
                var piece = (Border)fixture.Window.FindName("AccentStripDot" + i);
                if (piece.BorderBrush is SolidColorBrush { Color.A: > 0 }) continue;   // the picked one has its ring there
                if (PieceEdges.Of(piece) is var edges && edges.Raised == (theme == Theme.SE98)) wrong.Add($"{theme} {piece.Tag}: {edges}");
            }
            menu.IsOpen = false;
            ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }
}

/// <summary>How much lighter or darker than its face a piece is just inside each edge, as it is drawn.</summary>
internal readonly struct PieceEdges(double top, double left, double bottom, double right)
{
    internal bool Raised => top > 6 && left > 6 && bottom < -6 && right < -6;

    public override string ToString() => $"top {top:0}, left {left:0}, bottom {bottom:0}, right {right:0}";

    internal static PieceEdges Of(FrameworkElement piece)
    {
        const int zoom = 4;
        // A piece leans a little out of its box, so there is some room around it.
        var box = new Rect((Point)VisualTreeHelper.GetOffset(piece), piece.RenderSize);
        box.Inflate(3, 3);
        int w = (int)(box.Width * zoom), h = (int)(box.Height * zoom);
        var drawn = new DrawingVisual();
        using (var dc = drawn.RenderOpen())
            dc.DrawRectangle(new VisualBrush(piece) { Viewbox = box, ViewboxUnits = BrushMappingMode.Absolute }, null, new Rect(0, 0, w, h));
        var picture = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        picture.Render(drawn);
        var px = new byte[w * h * 4];
        picture.CopyPixels(px, w * 4, 0);
        double Light(int x, int y) => px[(y * w + x) * 4] * 0.11 + px[(y * w + x) * 4 + 1] * 0.59 + px[(y * w + x) * 4 + 2] * 0.3;
        // From outside to the first whole pixel, then half a unit on for the edge and three for the face beside it.
        double Edge(int x, int y, int dx, int dy)
        {
            while (x >= 0 && y >= 0 && x < w && y < h && px[(y * w + x) * 4 + 3] < 250) (x, y) = (x + dx, y + dy);
            return Light(x + dx * zoom / 2, y + dy * zoom / 2) - Light(x + dx * zoom * 3, y + dy * zoom * 3);
        }
        // Over a few lines around the middle, because the face can have grain.
        double Mean(Func<int, double> line) => Enumerable.Range(-12, 25).Average(line);
        return new(Mean(i => Edge(w / 2 + i, 0, 0, 1)), Mean(i => Edge(0, h / 2 + i, 1, 0)), Mean(i => Edge(w / 2 + i, h - 1, 0, -1)), Mean(i => Edge(w - 1, h / 2 + i, -1, 0)));
    }
}
