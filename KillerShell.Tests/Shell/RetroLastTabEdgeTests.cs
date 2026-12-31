using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// A Win98 tab's #808080 and black right edges sit outside the tab's own box, where they overlap
// the next tab. When the tabs fill the bar, the last one's edges land past the end of the strip,
// and the strip's ScrollViewer cut them off, so the selected last tab lost its right side.
[Trait("Category", "Window")]
public sealed class RetroLastTabEdgeTests
{
    [Fact]
    public Task TheLastTabKeepsItsRightEdgeWhenTheTabsFillTheBar()
        => RuntimeComponentProcess.Run(nameof(RetroLastTabEdgeScenario));
}

public static class RetroLastTabEdgeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        window.Width = 800;
        window.FocusPane(pane);
        ThemeManager.Apply(Theme.SE98);
        for (int i = 0; i < 8; i++)
        {
            int expected = pane.Tabs.Count + 1;
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(pane.NewTabBtn)
                .GetPattern(PatternInterface.Invoke)).Invoke();
            ShellWindowFixture.PumpUntil(() => pane.Tabs.Count == expected);
        }

        var scroll = (FrameworkElement)pane.FindName("TabScroll");
        var switchTo = window.GetType().GetMethod("SwitchToTab", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;
        var failures = new System.Collections.Generic.List<string>();
        var seen = new System.Collections.Generic.List<string>();
        int filled = 0;
        // Above 100% the band is narrower in tab units, and the overflow squeezes the tabs it keeps
        // until they fill it exactly. That is when the last tab's edges reach the band's end.
        foreach (double scale in new[] { 1.0, 1.1, 1.25, 1.5 })
        foreach (bool lastIsActive in new[] { true, false })
        {
            window.Width = 800;
            window.ApplyAppScale(scale);
            Pump(pane);
            var visible = pane.Tabs.Where(t => t.IsStripVisible).ToList();
            if (visible.Count < 2) continue;
            var last = visible[visible.Count - 1];
            switchTo.Invoke(window, new object[] { lastIsActive ? last : visible[0] });
            Pump(pane);
            visible = pane.Tabs.Where(t => t.IsStripVisible).ToList();
            last = visible[visible.Count - 1];
            if (lastIsActive != ReferenceEquals(pane.Active, last)) continue;

            var cp = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(last);
            // Measured and drawn in the window, whose pixels the tabs stand on once they are drawn larger.
            var all = (FrameworkElement)window.Content;
            Rect Place(FrameworkElement part) => part.TransformToAncestor(all).TransformBounds(new Rect(part.RenderSize));
            // A tab is only so wide, so the window gives up the room that is left beside the last one.
            window.Width -= Math.Floor(Place(scroll).Right - Place(cp).Right);
            TrashPolkaTabSeamScenario.Settle(window, 400);   // the open tab's edges fade in
            Rect tab = Place(cp), strip = Place(scroll);
            seen.Add($"{scale:P0}: {visible.Count} of {pane.Tabs.Count} tabs, the last ends {tab.Right:0.0}, the bar {strip.Right:0.0}");
            if (tab.Right < strip.Right - (3 + visible.Count) * scale) continue;   // whole pixels leave up to one free for each tab
            filled++;

            int w = (int)Math.Ceiling(all.ActualWidth), h = (int)Math.Ceiling(all.ActualHeight);
            var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(all);
            var px = new byte[w * h * 4];
            bitmap.CopyPixels(px, w * 4, 0);

            // Half way down the tab, scan the last few columns of the strip for the gray edge and the black one outside it.
            int y = (int)(tab.Top + tab.Height / 2);
            int gray = -1, black = -1;
            for (int x = (int)tab.Right - 6; x < (int)Math.Ceiling(strip.Right) + 2 && x < w; x++)
            {
                int i = (y * w + x) * 4;
                byte b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
                if (a == 255 && r == 128 && g == 128 && b == 128) gray = x;
                if (a == 255 && r == 0 && g == 0 && b == 0 && gray >= 0 && x == gray + 1) black = x;
            }
            string state = lastIsActive ? "selected" : "unselected";
            if (gray < 0 || black < 0)
                failures.Add($"at {scale:P0}: the {state} last tab has no {(gray < 0 ? "#808080" : "black")} right edge (tab {tab.Left}-{tab.Right}, strip ends {strip.Right}, there is " +
                    string.Join(" ", Enumerable.Range((int)tab.Right - 6, 14).Select(x => $"{px[(y * w + x) * 4 + 2]:X2}{px[(y * w + x) * 4 + 1]:X2}{px[(y * w + x) * 4]:X2}")) + ")");
            else if (black >= strip.Right)
                failures.Add($"at {scale:P0}: the {state} last tab's black right edge is at x={black}, past the strip's end at {strip.Right}");
        }
        window.ApplyAppScale(1.0);
        Assert.True(filled > 0, "the tabs never filled the bar, so nothing was measured: " + string.Join("; ", seen));
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void Pump(FrameworkElement element)
    {
        for (int pass = 0; pass < 3; pass++)
            element.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => element.UpdateLayout()));
    }
}
