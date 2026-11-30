using System;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// With the tabs at the bottom, the bar moves down beside them and the selected tab opens straight
// into it. Every 98SE bar drew its #808080 edge along its own bottom, which with the bar moved down
// was a line across the top of the selected tab, between the tab and the bar it belongs to.
[Trait("Category", "Window")]
public sealed class RetroBottomTabJoinTests
{
    [Fact]
    public Task TheSelectedBottomTabOpensIntoItsBarWithNoLine()
        => RuntimeComponentProcess.Run(nameof(RetroBottomTabJoinScenario));
}

public static class RetroBottomTabJoinScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = window.Pane;
        ThemeManager.Apply(Theme.SE98);
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        ShellWindowFixture.PumpUntil(() => pane.TabStrip.Items.Count == 2 && pane.Active.IsBrowsing);
        pane.ResultsList.Focus();
        Assert.True(PaneKeyboardScenario.Raise(pane.ResultsList, System.Windows.Input.Key.Down,
            System.Windows.Input.ModifierKeys.Alt | System.Windows.Input.ModifierKeys.Shift).Handled);
        Assert.True(window.TabsAtBottom);
        for (int pass = 0; pass < 3; pass++)
            pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => pane.UpdateLayout()));

        var cp = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        Rect tab = cp.TransformToAncestor(pane).TransformBounds(new Rect(cp.RenderSize));
        int w = (int)Math.Ceiling(pane.ActualWidth), h = (int)Math.Ceiling(pane.ActualHeight);
        var bitmap = new RenderTargetBitmap(w, h, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var px = new byte[w * h * 4];
        bitmap.CopyPixels(px, w * 4, 0);

        // Down three columns inside the tab, from a few rows up in the bar to the tab's top: all face, no line.
        var failures = new System.Collections.Generic.List<string>();
        foreach (double f in new[] { 0.25, 0.5, 0.75 })
        {
            int x = (int)(tab.Left + tab.Width * f);
            for (int y = Math.Max(0, (int)tab.Top - 5); y <= (int)tab.Top + 1 && y < h; y++)
            {
                int i = (y * w + x) * 4;
                byte b = px[i], g = px[i + 1], r = px[i + 2];
                if ((r == 128 && g == 128 && b == 128) || (r == 0 && g == 0 && b == 0))
                    failures.Add($"a {(r == 0 ? "black" : "#808080")} pixel at x={x}, y={y} between the selected tab (top {tab.Top}) and its bar");
            }
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }
}
