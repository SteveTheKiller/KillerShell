using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>With the tabs below the page, the folder's bar stands between its files and the open tab. The shadow that says there
/// is more to scroll lies on the files, and the open tab is as bright as it is in a folder that fits. The window is built and
/// never shown.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class BottomTabShadeTests
{
    [Fact]
    public Task TheOpenTabStaysBrightWhenTheFolderScrolls() => RuntimeComponentProcess.Run(nameof(BottomTabShadeScenario), 240000);
}

public static class BottomTabShadeScenario
{
    private const int Files = 40;

    public static void Run()
    {
        string folder = Path.Combine(Path.GetTempPath(), "killershell-shade-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            for (int i = 0; i < Files; i++) File.WriteAllText(Path.Combine(folder, "row-" + i.ToString("00") + ".txt"), "shade");
            foreach (var theme in new[] { Theme.Dark, Theme.Light }) Check(theme, folder);
        }
        finally { Directory.Delete(folder, true); }
    }

    private static void Check(Theme theme, string folder)
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["Theme"] = theme.ToString() });
        using var screen = new HwndSource(new HwndSourceParameters("BottomTabShadeTests") { Width = 1000, Height = 2400, WindowStyle = 0 });
        screen.RootVisual = it.Content;
        MainWindow.DemoMode = false;   // the demo's folders are too small to scroll
        // The film grain is a random texture, and the pictures are compared pixel by pixel.
        Application.Current.Resources["GrainOpacity"] = 0.0;
        // Without a running message loop a listing started here would come back on another thread.
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        it.Window.OpenFolderTabLeft(folder);
        it.Window.SetTabPlacement(bottom: true, persist: false);
        var pane = it.Window.Pane;
        for (int tries = 0; tries < 60 && pane.Active.Results.Count < Files; tries++) it.Settle(100);
        Assert.Equal(Files, pane.Active.Results.Count);

        it.Room = new Size(1000, 2400);
        it.Settle(600);
        var list = PaneRender.FindScroller(pane.ResultsList)!;
        Assert.True(list.ScrollableHeight < 1, "The folder has to fit a tall window.");
        double[] fits = Tab(pane);

        it.Room = new Size(1000, 330);
        it.Settle(600);
        Assert.True(list.ScrollableHeight > 30, "The folder has to scroll in a low window.");
        Assert.True(pane.LocationRow.ActualHeight > 20, "The folder's bar has to show.");
        double[] scrolls = Tab(pane);
        Assert.Equal(fits.Length, scrolls.Length);
        double apart = fits.Zip(scrolls, (a, b) => Math.Abs(a - b)).Max();
        Assert.True(apart <= 2, theme + ": the open tab is up to " + apart.ToString("0") + " of 255 levels off when the folder scrolls.");

        // The files keep their own shadow at their foot.
        Assert.False(list.Resources.Contains("ScrollBottomCueBrush"), theme + ": the files have no shadow of their own.");

        // With the bar hidden the files run on into their tab, and so does the shadow.
        it.Window.SetMenuBar(pane, hidden: true, animate: false);
        it.Settle(400);
        Assert.True(pane.HasBottomTabPeek, theme + ": the files don't run on into their tab.");
        it.Window.SetMenuBar(pane, hidden: false, animate: false);
        it.Settle(400);
        Assert.False(pane.HasBottomTabPeek, theme + ": the tab is still shaded when the bar comes back.");
    }

    /// <summary>The brightness of the open tab's inside, a pixel for each unit.</summary>
    private static double[] Tab(FilePane pane)
    {
        var tab = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        Rect at = tab.TransformToAncestor(pane).TransformBounds(new Rect(tab.RenderSize));
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(pane.ActualWidth), (int)Math.Ceiling(pane.ActualHeight), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var inside = new Int32Rect((int)at.Left + 6, (int)at.Top + 5, (int)at.Width - 12, (int)at.Height - 9);
        var pixels = new byte[inside.Width * inside.Height * 4];
        bitmap.CopyPixels(inside, pixels, inside.Width * 4, 0);
        return [.. Enumerable.Range(0, inside.Width * inside.Height).Select(i => (pixels[i * 4] + pixels[i * 4 + 1] + pixels[i * 4 + 2]) / 3.0)];
    }
}
