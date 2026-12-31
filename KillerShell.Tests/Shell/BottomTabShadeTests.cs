using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>With the tabs below the page, the folder's bar stands between its files and the open tab. The shadow that says there
/// is more to scroll lies on the files, and the open tab is as bright as it is in a folder that fits. The window is built and
/// never shown, but there is a native window behind it.</summary>
[Trait("Category", "Window")]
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
        Application.Current.Resources["TabMarkerBrush"] = Brushes.Transparent;   // the paper under the open tab's stroke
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

        // With the bar hidden the files meet their tab, and the two are one surface.
        it.Window.SetMenuBar(pane, hidden: true, animate: false);
        it.Settle(400);
        Assert.True(pane.HasBottomTabPeek, theme + ": the files don't run on into their tab.");
        list.ScrollToVerticalOffset(43);   // the room between two rows of icons is at the foot
        it.Settle(200);
        Joined(theme + ", files", it, pane, bottom: true);
        it.Window.SetMenuBar(pane, hidden: false, animate: false);
        it.Settle(400);
        Assert.False(pane.HasBottomTabPeek, theme + ": the files still run on into the tab when the bar comes back.");
        Assert.False(list.Resources.Contains("ScrollBottomCueMask"), theme + ": the mask stayed when the folder's bar came back.");
        int over = Shade(pane, bottom: true, under: true);
        Assert.True(over > 10, $"{theme}: over the folder's bar the files' edge is only {over} levels darker, {list.VerticalOffset:0} of {list.ScrollableHeight:0} scrolled.");

        // The same with the tabs on top, where the shadow says there is more above.
        it.Window.SetMenuBar(pane, hidden: true, animate: false);
        it.Window.SetTabPlacement(bottom: false, persist: false);
        it.Settle(400);
        list.ScrollToVerticalOffset(142);   // and here it is at the top
        it.Settle(200);
        Joined(theme + ", files with their tab on top", it, pane, bottom: false);
        it.Window.SetMenuBar(pane, hidden: false, animate: false);
        it.Settle(400);
        Assert.True(Shade(pane, bottom: false, under: true) > 10, theme + ": the files' shadow has a gap under the folder's bar.");

        // Performance has no bar in between. Its tab is as gray below the page as it is on top of it.
        it.Window.OpenPerformanceMonitor();
        for (int tries = 0; tries < 60 && pane.Active?.Perf == null; tries++) it.Settle(100);
        typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(pane.Active!.Perf, new object[] { new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000, [], ["Adapter"], []) });
        it.Window.SetTabPlacement(bottom: false, persist: false);
        it.Settle(900);
        int page = OneSurface(theme + ", Performance with its tab on top", pane, bottom: false);
        it.Window.SetTabPlacement(bottom: true, persist: false);
        it.Settle(900);
        Assert.InRange(OneSurface(theme + ", Performance with its tab below", pane, bottom: true), page - 2, page + 2);
    }

    /// <summary>The page has its shadow beside the open tab and none across it, wherever the tab is.</summary>
    private static void Joined(string what, RailWindow it, FilePane pane, bool bottom)
    {
        void Look(string where)
        {
            if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } folder) Picture(Path.Combine(folder, (what + where).Replace(", ", "-").Replace(' ', '-') + ".png"), it.Content);
            OneSurface(what + where, pane, bottom);
            int beside = Shade(pane, bottom, under: false);
            Assert.True(beside > 10, $"{what}{where}: beside the tab the page's edge is only {beside} levels darker than the page.");
        }
        Look("");
        it.Room = new Size(760, 330);
        it.Settle(300);
        Look(", in a narrower window");
        // As while it is dragged or glides: the tab is drawn away from its place, and nothing is laid out for that.
        var tab = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        tab.RenderTransform = new TranslateTransform(170, 0);
        tab.InvalidateArrange();
        it.Settle(200);
        Look(", with its tab further right");
        ((TranslateTransform)tab.RenderTransform).X = 120;
        it.Settle(200);
        Look(", with its tab on the way back");
        tab.RenderTransform = null;
        it.Settle(200);
        Look(", with its tab back in its place");
        it.Room = new Size(1000, 330);
        it.Settle(300);
    }

    private static void Picture(string file, FrameworkElement what)
    {
        var bitmap = new RenderTargetBitmap((int)what.ActualWidth, (int)what.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(what);
        var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } };
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        using var stream = File.Create(file);
        png.Save(stream);
    }

    /// <summary>How much darker the scroll shadow makes the page's edge, across the open tab or at the page's far side.</summary>
    private static int Shade(FilePane pane, bool bottom, bool under)
    {
        var tab = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        Rect at = tab.TransformToAncestor(pane).TransformBounds(new Rect(tab.RenderSize));
        Rect page = pane.ResultsPane.TransformToAncestor(pane).TransformBounds(new Rect(pane.ResultsPane.RenderSize));
        var scroller = PaneRender.FindScroller(pane.ResultsList)!;
        Rect list = scroller.TransformToAncestor(pane).TransformBounds(new Rect(scroller.RenderSize));
        int wide = (int)Math.Ceiling(pane.ActualWidth), high = (int)Math.Ceiling(pane.ActualHeight);
        var row = new Int32Rect(under ? (int)at.Left + 10 : (int)page.Right - 100, (int)(bottom ? list.Bottom - 3 : list.Top + 3), under ? (int)at.Width - 20 : 70, 1);
        double Row()
        {
            pane.UpdateLayout();
            var bitmap = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(pane);
            var pixels = new byte[row.Width * 4];
            bitmap.CopyPixels(row, pixels, row.Width * 4, 0);
            return Enumerable.Range(0, row.Width).Average(x => pixels[x * 4 + 1]);
        }
        double shaded = Row();
        scroller.Resources["EdgeShadowOpacity"] = 0.0;
        double plain = Row();
        scroller.Resources.Remove("EdgeShadowOpacity");
        return (int)(plain - shaded);
    }

    private static int OneSurface(string what, FilePane pane, bool bottom)
    {
        var (join, middle, far) = Grays(pane, bottom);
        Assert.True(Math.Abs(join - middle) <= 2 && Math.Abs(join - far) <= 2, $"{what}: the page is {join} where it meets its tab, the tab {middle} in the middle and {far} at its end.");
        return join;
    }

    /// <summary>The bare surface, without letters, icons and the accent: the page where it meets the open tab, and the tab in its
    /// middle and at its far end.</summary>
    private static (int Join, int Middle, int Far) Grays(FilePane pane, bool bottom)
    {
        var tab = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        Rect at = tab.TransformToAncestor(pane).TransformBounds(new Rect(tab.RenderSize));
        Rect page = pane.ResultsPane.TransformToAncestor(pane).TransformBounds(new Rect(pane.ResultsPane.RenderSize));
        int wide = (int)Math.Ceiling(pane.ActualWidth), high = (int)Math.Ceiling(pane.ActualHeight);
        var bitmap = new RenderTargetBitmap(wide, high, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(pane);
        var pixels = new byte[wide * high * 4];
        bitmap.CopyPixels(pixels, wide * 4, 0);
        // Between the title and the X, where the tab is bare.
        int Row(double y) => Enumerable.Range((int)at.Right - 26, 7).Select(x => ((int)y * wide + x) * 4)
            .Where(i => Math.Abs(pixels[i] - pixels[i + 1]) < 4 && Math.Abs(pixels[i + 1] - pixels[i + 2]) < 4)
            .GroupBy(i => (int)pixels[i + 1]).OrderByDescending(gray => gray.Count()).First().Key;
        // A cut tab's end slants, and has its edge up to five units inside.
        return bottom ? (Row(page.Bottom - 3), Row(at.Top + at.Height / 2), Row(at.Bottom - 8)) : (Row(page.Top + 3), Row(at.Top + at.Height / 2), Row(at.Top + 8));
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
