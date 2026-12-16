using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The whole channel between two panes grabs the divider. When only part of it caught the mouse, aiming at the middle
// of the gap missed about half the time.
[Trait("Category", "Window")]
public sealed class PaneDividerGrabTests
{
    [Fact]
    public Task TheWholeGapBetweenPanesGrabsTheDivider()
        => RuntimeComponentProcess.Run(nameof(PaneDividerGrabScenario));
}

public static class PaneDividerGrabScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        var root = (FrameworkElement)window.Content;
        window.SplitPane();
        var misses = new List<string>();

        foreach (double scale in new[] { 1.0, 1.1 })
        {
            window.ApplyAppScale(scale);
            foreach (bool sideBySide in new[] { true, false })
            {
                window.SetPaneOrientation(sideBySide);
                TrashPolkaTabSeamScenario.Settle(window, 500);
                // The gap the eye sees: from one page's edge to the other's.
                FrameworkElement pageA = sideBySide ? left.ResultsPane : left, pageB = sideBySide ? right.ResultsPane : right;
                var a = pageA.TransformToAncestor(root).TransformBounds(new Rect(pageA.RenderSize));
                var b = pageB.TransformToAncestor(root).TransformBounds(new Rect(pageB.RenderSize));
                var splitter = Assert.Single(ShellWindowFixture.Tiles(window).Dividers);
                double from = sideBySide ? a.Right : a.Bottom, to = sideBySide ? b.Left : b.Top;
                Assert.True(to - from >= 4, $"no channel at {scale} sideBySide={sideBySide}: {a} {b}");
                for (double at = from + 0.5; at < to; at += 1)
                {
                    var point = sideBySide ? new Point(at, (a.Top + a.Bottom) / 2) : new Point((a.Left + a.Right) / 2, at);
                    if (!Hits(root, point, splitter))
                        misses.Add($"scale {scale} {(sideBySide ? "side by side" : "stacked")} at {at:0.0} (channel {from:0.0} to {to:0.0})");
                }
            }
        }
        Assert.True(misses.Count == 0, "The divider misses: " + string.Join("; ", misses));

        // The keyboard can reach the divider, so a screen reader has a name for it and the eye has a mark for it.
        var divider = (System.Windows.Controls.Primitives.Thumb)Assert.Single(ShellWindowFixture.Tiles(window).Dividers);
        Assert.Equal(MainWindow.LocStatic("Str_Pane_Divider"), System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(divider).GetName());
        Assert.NotNull(divider.FocusVisualStyle);
    }

    private static bool Hits(Visual root, Point point, DependencyObject splitter)
    {
        for (var hit = (root as UIElement)!.InputHitTest(point) as DependencyObject; hit != null; hit = VisualTreeHelper.GetParent(hit))
            if (ReferenceEquals(hit, splitter)) return true;
        return false;
    }
}
