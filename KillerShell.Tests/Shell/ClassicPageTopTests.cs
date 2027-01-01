using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>98SE with its tabs in the title bar: the page's white top line runs from the page's corner to the open tab and on
/// behind it, and the bar ends in one row over the sidebar and the page. The window is laid out and never shown.</summary>
public sealed class ClassicPageTopTests
{
    [Fact]
    public Task ThePagesTopLineStartsAtItsCornerAndTheBarEndsInOneRow() => RuntimeComponentProcess.Run(nameof(ClassicPageTopScenario), 240000);
}

public static class ClassicPageTopScenario
{
    private const int White = 0xffffff, Face = 0xc0c0c0;

    public static void Run()
    {
        var missed = new List<string>();
        using (var it = new StagedWindow(new Size(1600, 900)))
        {
            it.Use(Theme.SE98);
            var activate = typeof(MainWindow).GetMethod("ActivateTab", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public)!;
            foreach (int level in new[] { 100, 125, 150, 200 })
            {
                it.Zoom(level);
                foreach (int open in new[] { 0, 1 })
                {
                    activate.Invoke(it.Window, [it.Window.Pane.Tabs[open], .. activate.GetParameters().Skip(1).Select(p => p.DefaultValue!)]);
                    for (int i = 0; i < 4; i++) it.Settle();
                    Look(it, open, $"{level}%, tab {open + 1} open", missed);
                }
            }
        }
        Assert.True(missed.Count == 0, string.Join(Environment.NewLine, missed));
    }

    private static void Look(StagedWindow it, int open, string when, List<string> missed)
    {
        Assert.True(it.Window.TabsInTitleBar, when);
        var at = Pixels(it.Picture());
        Rect page = it.Place(it.Window.Pane.ResultsPane);
        var container = (FrameworkElement)it.Window.Pane.TabStrip.ItemContainerGenerator.ContainerFromIndex(open);
        // The open tab hangs over its place among the others.
        var drawn = (FrameworkElement)VisualTreeHelper.GetChild(container, 0);
        int corner = (int)Math.Round(page.Left), tab = (int)Math.Round(it.Place(drawn).Left);
        // Past the tabs there is nothing but the bar over the page.
        int beside = (int)Math.Round(it.Place(it.Window.Pane.NewTabBtn).Left) - 20, top = (int)page.Top - 8;
        int line = Enumerable.Range(top, 30).First(y => at(beside, y) == White);

        int? gap = Enumerable.Range(corner, tab - corner).Cast<int?>().FirstOrDefault(x => at(x!.Value, line) != White);
        if (gap is { } first) missed.Add($"{when}: the line in row {line} is {at(first, line):x6} at {first}, between the corner at {corner} and the tab at {tab}");

        int End(int x) => Enumerable.Range(top, 30).First(y => at(x, y) == Face);
        int sidebar = End(corner / 2), pane = End(beside);
        if (sidebar != pane) missed.Add($"{when}: the bar ends in row {sidebar - 1} over the sidebar and in row {pane - 1} over the page");
    }

    private static Func<int, int, int> Pixels(BitmapSource picture)
    {
        int wide = picture.PixelWidth;
        var pixels = new int[wide * picture.PixelHeight];
        picture.CopyPixels(pixels, wide * 4, 0);
        return (x, y) => pixels[y * wide + x] & 0xffffff;
    }
}
