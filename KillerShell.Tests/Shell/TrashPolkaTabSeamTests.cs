using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Terminal;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The seam reader on made-up frames: artwork over most of the tab is no seam, and a real one is found
/// under the same artwork.</summary>
public sealed class TabSeamReaderTests
{
    [Theory]
    [InlineData(0, 0, false)]
    [InlineData(0, 0.6, false)]
    [InlineData(8, 0, true)]
    [InlineData(8, 0.6, true)]
    [InlineData(-8, 0.6, true)]
    public void InkIsNotASeamAndASeamIsNotHidden(int pageLevel, double inked, bool seam)
    {
        const int width = 160, height = 40, join = 20, stride = width * 4;
        var grain = new Random(7);
        var frame = new byte[stride * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                // Ink fills the tab down to three rows above the join, like the solid hexagons.
                bool ink = x < width * inked && y < join - 2;
                int level = 26 + grain.Next(-8, 9) + (ink ? 40 : 0) + (y >= join ? pageLevel : 0);
                for (int c = 0; c < 3; c++) frame[y * stride + x * 4 + c] = (byte)Math.Max(0, level);
            }
        string? found = TrashPolkaTabSeamScenario.Join(frame, stride, height, join, 0, width, bottom: false);
        Assert.Equal(seam, found != null);
    }

    /// <summary>Colored artwork whose top edge lies at the join, on a surface that is itself no darker than the gray
    /// ink, as when the orange hexagons begin right under a tab.</summary>
    [Theory]
    [InlineData(0, false)]
    [InlineData(8, true)]
    [InlineData(-8, true)]
    public void ColorThatBeginsAtTheJoinIsNotASeamAndHidesNone(int pageLevel, bool seam)
    {
        const int width = 160, height = 40, join = 20, stride = width * 4;
        var grain = new Random(7);
        var frame = new byte[stride * height];
        for (int y = 0; y < height; y++)
            for (int x = 0; x < width; x++)
            {
                bool color = x < width * 0.6 && y >= join;
                int level = 54 + grain.Next(-8, 9) + (y >= join ? pageLevel : 0);
                int[] add = color ? [0, 20, 60] : [0, 0, 0];   // blue, green, red
                for (int c = 0; c < 3; c++) frame[y * stride + x * 4 + c] = (byte)(level + add[c]);
            }
        string? found = TrashPolkaTabSeamScenario.Join(frame, stride, height, join, 0, width, bottom: false);
        Assert.Equal(seam, found != null);
    }
}

/// <summary>
/// Trash Polka: the active tab and the page it opens are one surface. Every page that can be the active tab is
/// rendered in every accent, with the tabs on top and on the bottom, in one pane and in two, and the rows of
/// pixels across the join are read back. A border line, a shadow band or a step in brightness at the join fails.
/// </summary>
[Trait("Category", "Window")]
public sealed class TrashPolkaTabSeamTests
{
    internal const string CaseVariable = "KILLERSHELL_SEAM_CASE";

    public static IEnumerable<object[]> Cases()
        => from accent in Enum.GetNames(typeof(Accent))
           from placement in new[] { "top", "bottom" }
           from layout in new[] { "single", "dual", "stacked" }
           select new object[] { accent, placement, layout };

    /// <summary>One fresh process per accent, placement and layout: the live tool pages pile up work in a long run,
    /// and the case is handed to the scenario through the environment the child process inherits.</summary>
    [Theory]
    [MemberData(nameof(Cases))]
    public Task ActiveTabsJoinTheirPagesOnTrashPolka(string accent, string placement, string layout)
    {
        Environment.SetEnvironmentVariable(CaseVariable, $"{accent},{placement},{layout}");
        // Two panes read every page twice, focused and not, and then the second pane's own tabs.
        return RuntimeComponentProcess.Run(nameof(TrashPolkaTabSeamScenario), layout == "single" ? 180000 : 900000);
    }

    /// <summary>Only the second pane's tabs, focused and not: the lower pane of a stacked split, where the unlit
    /// pane's top edge ran on under its active tab.</summary>
    [Theory]
    [InlineData("Orange", "top", "stacked")]
    [InlineData("Orange", "bottom", "stacked")]
    [InlineData("Orange", "top", "dual")]
    [InlineData("Orange", "top", "stacked", "1.1")]
    [InlineData("Orange", "bottom", "stacked", "1.1")]
    public Task SecondPaneTabsJoinTheirPages(string accent, string placement, string layout, string scale = "1")
    {
        Environment.SetEnvironmentVariable(CaseVariable, $"{accent},{placement},{layout},{scale},second");
        return RuntimeComponentProcess.Run(nameof(TrashPolkaTabSeamScenario), 300000);
    }

    /// <summary>The same join under an app size other than 100%, where the tab and the page sit in scaled units:
    /// every run above was at 100% and missed a seam that showed at the sizes people use.</summary>
    [Theory]
    [InlineData("Red", "bottom", "single", "1.1")]
    [InlineData("Red", "bottom", "dual", "1.1")]
    [InlineData("Red", "top", "single", "1.1")]
    [InlineData("Red", "top", "single", "1.25")]
    [InlineData("Orange", "bottom", "single", "1.25")]
    public Task ActiveTabsJoinTheirPagesAtAppSize(string accent, string placement, string layout, string scale)
    {
        Environment.SetEnvironmentVariable(CaseVariable, $"{accent},{placement},{layout},{scale}");
        return RuntimeComponentProcess.Run(nameof(TrashPolkaTabSeamScenario), 180000);
    }

    /// <summary>The shell and the editor with their bar put away: the tab then sits on the screen itself, and it has to
    /// take the screen's surface, not the bar's darker menu ink, or it reads as a shadow over the screen.</summary>
    [Theory]
    [InlineData("top")]
    [InlineData("bottom")]
    public Task HiddenBarPagesJoinTheirTabs(string placement)
    {
        Environment.SetEnvironmentVariable(CaseVariable, $"Green,{placement},single");
        return RuntimeComponentProcess.Run(nameof(TrashPolkaHiddenBarSeamScenario), 180000);
    }

    [Fact]
    public Task PerformancePageUsesTheListSurface()
        => RuntimeComponentProcess.Run(nameof(TrashPolkaPerformanceSurfaceScenario));

    /// <summary>The tab just switched away from wears the same see-through face as a tab that was never active, by
    /// a click and by Ctrl+Tab, straight after the switch and after a rest.</summary>
    [Fact]
    public Task OutgoingTabDropsTheActiveFace()
        => RuntimeComponentProcess.Run(nameof(TrashPolkaSwitchAwayScenario), 540000);
}

public static class TrashPolkaSwitchAwayScenario
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        ThemeManager.ApplyAccent(Theme.TrashPolka, Accent.Orange);
        ThemeManager.Apply(Theme.TrashPolka);
        window.SetTabPlacement(false, persist: false);
        window.FocusPane(pane);
        // The fixture hides its window (Opacity 0); this check reads the composited screen, so it has to be drawn.
        window.Opacity = 1;
        window.Topmost = true;

        // As in the screenshot of the bug: Screenshots is the first tab and the one switched away from, the branding folder beside
        // it the one switched to, and KillerMCP an inactive tab to compare the outgoing face with.
        var tabs = new Dictionary<string, SearchTab>();
        SearchTab OpenFolder(string name)
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, "a.txt"), name);
            int before = pane.Tabs.Count;
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => pane.Tabs.Count > before && pane.Active?.Title == name);
            return pane.Active!;
        }
        foreach (var name in new[] { "Screenshots", "thekiller-branding", "KillerMCP" }) tabs[name] = OpenFolder(name);
        foreach (var extra in pane.Tabs.Where(t => !tabs.ContainsValue(t)).ToArray()) pane.Tabs.Remove(extra);
        // A new tab opens beside the active one, so the order is set here: Ctrl+Tab from Screenshots lands on its neighbour.
        void Order()
        {
            pane.Tabs.Move(pane.Tabs.IndexOf(tabs["Screenshots"]), 0);
            pane.Tabs.Move(pane.Tabs.IndexOf(tabs["thekiller-branding"]), 1);
        }
        Order();
        var switchTo = window.GetType().GetMethod("SwitchToTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var cycle = window.GetType().GetMethod("CycleTab", BindingFlags.NonPublic | BindingFlags.Instance)!;

        // A click goes through the strip's own press and release handlers, which switch on the release.
        void Click(SearchTab target)
        {
            var bd = MenuBarTabBlendScenario.TabBorder(pane, target);
            // The handlers read the real pointer, so it sits on the tab as it would for a click; anywhere else the
            // press reads as the start of a drag and the release tears the tab out.
            var p = bd.PointToScreen(new Point(bd.ActualWidth / 2, bd.ActualHeight / 2));
            SetCursorPos((int)p.X, (int)p.Y);
            Settle(window, 60);
            var press = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount,
                System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonDownEvent, Source = bd };
            window.Tab_DragDown(bd, press);
            var dragTab = window.GetType().GetField("_tabDragTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
            // The move WPF raises as the capture is taken can read a stale press point and start a drag that a still
            // pointer never would; a click is a press and a release in place, so that flag goes back to rest.
            window.GetType().GetField("_tabDragging", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(window, false);
            Assert.True(bd.IsMouseCaptured && ReferenceEquals(dragTab.GetValue(window), target), "The press did not take the tab.");
            var release = new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, Environment.TickCount,
                System.Windows.Input.MouseButton.Left) { RoutedEvent = UIElement.PreviewMouseLeftButtonUpEvent, Source = bd };
            window.Tab_DragUp(bd, release);
        }

        // Ctrl+Tab is the window's key handler calling CycleTab (MainWindow.xaml.cs).
        var outgoing = tabs["Screenshots"];
        var incoming = tabs["thekiller-branding"];
        var ways = new (string Name, Action Switch)[]
        {
            ("click", () => Click(incoming)),
            ("ctrltab", () => cycle.Invoke(window, new object[] { 1 })),
        };
        var failures = new List<string>();
        // Then again with more tabs than the strip holds, so the run of visible tabs and its edges move.
        foreach (bool overflow in new[] { false, true })
        {
            if (overflow)
            {
                for (int i = 1; i <= 6; i++) OpenFolder($"Extra{i}");
                Order();
                window.Width = 900;
                Settle(window, 400);
            }
            foreach (var (way, doSwitch) in ways)
                foreach (bool rest in new[] { false, true })
                {
                    switchTo.Invoke(window, new object[] { outgoing });
                    Order();
                    Settle(window, rest ? 800 : 30);
                    doSwitch();
                    Settle(window, rest ? 800 : 150);
                    string label = $"switch-away-{(overflow ? "overflow" : "plain")}-{way}-{(rest ? "rest" : "quick")}";
                    if (pane.Active != incoming)
                    {
                        failures.Add($"{label}: the switch never happened, {pane.Active?.Title} is active");
                        continue;
                    }
                    var others = pane.Tabs.Where(t => t.IsStripVisible && t != outgoing && t != incoming).ToArray();
                    string? failure = CheckFace(window, pane, outgoing, others,
                        $"{label} (shown {string.Join("|", pane.Tabs.Where(t => t.IsStripVisible).Select(t => t.Title))}, chevron {pane.TabOverflowBtn.Visibility})");
                    if (failure != null) failures.Add(failure);
                }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>The outgoing tab's face against the tabs that were never active: no ink layer, no fill, and the pixels
    /// across the face read within the spread clean inactive tabs show among themselves. A stale active face reads
    /// about 8 above a clean one (11.png: 18 against 10), while clean tabs differ by up to 6 with the ink under
    /// them, so the face is held to the median of every other shown inactive tab with a margin of 7.</summary>
    internal static string? CheckFace(Window window, FilePane pane, SearchTab outgoing, IReadOnlyList<SearchTab> others, string label)
    {
        var outBd = (TabSurfaceBorder)MenuBarTabBlendScenario.TabBorder(pane, outgoing);
        var otherBds = others.Select(t => (FrameworkElement)MenuBarTabBlendScenario.TabBorder(pane, t)).ToArray();
        var neverBd = (TabSurfaceBorder)otherBds[0];
        Border Named(Border bd, string name) => MenuBarTabBlendScenario.Descendants<Border>(bd).Single(b => b.Name == name);
        var ink = Named(outBd, "tabInk");
        var grain = Named(outBd, "tabGrain");
        string state = $"bg={Describe(outBd.Background)} menu={Describe(outBd.MenuBackground)} blend={outBd.BlendProgress:0.00} " +
                       $"ink={ink.Visibility}/{Describe(ink.Background)} grain={grain.Opacity:0.00} never-bg={Describe(neverBd.Background)}";

        var root = PaneRender.Screen(window);
        double scale = PaneRender.DeviceScale(window);
        var pixels = Render(window, out int width, out int height, out int stride);
        double Level(Border bd)
        {
            var face = PaneRender.Device(PaneRender.BoundsIn(bd, root), scale);
            var values = new List<double>();
            // The band above the icon and the title, clear of the stripe an active tab wears on top.
            for (int y = (int)face.Top + 4; y < (int)face.Top + 8; y++)
                for (int x = (int)face.Left + 12; x < (int)face.Right - 12; x++)
                    values.Add(PaneRender.Luma(pixels, stride, x, y));
            values.Sort();
            return values.Count == 0 ? 0 : values[values.Count / 2];
        }
        double Median(IEnumerable<double> values)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
        }
        double outgoingLevel = Level(outBd), neverLevel = Median(otherBds.Select(b => Level((Border)b)));
        // The same band read off the composited window, which is what the screen shows: a face the logical tree has
        // dropped but the screen never repainted only shows up here.
        var (screenOut, screenOthers, screenSpread) = ScreenLevels(window, outBd, otherBds);
        double screenNever = Median(screenOthers);
        state += $" screen {screenOut:0}/{screenNever:0} spread {screenSpread:0}";
        bool clean = ink.Visibility != Visibility.Visible && outBd.Background is SolidColorBrush { Color.A: 0 }
                     && outgoingLevel - neverLevel < 7
                     && (screenSpread < 1 || screenOut - screenNever < 7);
        Console.WriteLine($"  {label}: outgoing {outgoingLevel:0} never {neverLevel:0}; {state}");
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } evidence)
        {
            Directory.CreateDirectory(evidence);
            File.AppendAllText(Path.Combine(evidence, "switch-away.txt"),
                $"{label}: outgoing {outgoingLevel:0} never {neverLevel:0}; {state}{Environment.NewLine}");
        }
        if (clean) return null;
        var crop = PaneRender.Device(PaneRender.BoundsIn(pane.TabStrip, root), scale);
        PaneRender.SaveMagnified(pixels, stride, height,
            new Int32Rect((int)crop.Left, (int)crop.Top, Math.Min((int)crop.Width, width - (int)crop.Left), Math.Min((int)crop.Height + 8, height - (int)crop.Top)), 2, label);
        return $"{label}: outgoing face {outgoingLevel:0} against {neverLevel:0}; {state}";
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr hwnd, IntPtr dc, uint flags);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool ClientToScreen(IntPtr hwnd, ref NativePoint point);
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool GetClientRect(IntPtr hwnd, out NativeRect rect);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr item);
    [System.Runtime.InteropServices.DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
    private struct NativePoint { public int X, Y; }
    private struct NativeRect { public int Left, Top, Right, Bottom; }

    /// <summary>Median luma of each tab's top band in the window's composited client area (PrintWindow with
    /// PW_CLIENTONLY | PW_RENDERFULLCONTENT), plus the spread across the whole capture so a blank one is known.</summary>
    private static (double Outgoing, double[] Others, double Spread) ScreenLevels(Window window, FrameworkElement outgoing, IEnumerable<FrameworkElement> others)
    {
        var pixels = CaptureClient(window, out int width, out int height, out var origin);
        if (pixels == null) return (0, Array.Empty<double>(), 0);
        double Band(FrameworkElement bd)
        {
            var topLeft = bd.PointToScreen(new Point(0, 0));
            var bottomRight = bd.PointToScreen(new Point(bd.ActualWidth, bd.ActualHeight));
            int left = (int)topLeft.X - origin.X, top = (int)topLeft.Y - origin.Y, right = (int)bottomRight.X - origin.X;
            var values = new List<double>();
            for (int y = Math.Max(0, top + 4); y < Math.Min(height, top + 8); y++)
                for (int x = Math.Max(0, left + 12); x < Math.Min(width, right - 12); x++)
                    values.Add(PaneRender.Luma(pixels, width * 4, x, y));
            values.Sort();
            return values.Count == 0 ? 0 : values[values.Count / 2];
        }
        return (Band(outgoing), others.Select(Band).ToArray(), Spread(pixels, width));
    }

    /// <summary>Lowest to highest luma over a sample of the capture: under 1 means PrintWindow handed back a blank.</summary>
    internal static double Spread(byte[] pixels, int width)
    {
        double low = 255, high = 0;
        for (int i = 0; i < pixels.Length; i += 4 * 97)
        {
            double luma = PaneRender.Luma(pixels, width * 4, (i / 4) % width, (i / 4) / width);
            low = Math.Min(low, luma);
            high = Math.Max(high, luma);
        }
        return high - low;
    }

    /// <summary>The window's composited client area as the screen shows it (PrintWindow with PW_CLIENTONLY |
    /// PW_RENDERFULLCONTENT), BGRA, with the client origin in screen pixels. A face the logical tree has dropped but
    /// the screen never repainted only shows up here; RenderTargetBitmap redraws the tree fresh and never sees it.</summary>
    internal static byte[]? CaptureClient(Window window, out int width, out int height, out (int X, int Y) clientOrigin)
    {
        var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        GetClientRect(hwnd, out var client);
        width = client.Right - client.Left;
        height = client.Bottom - client.Top;
        var origin = new NativePoint();
        ClientToScreen(hwnd, ref origin);
        clientOrigin = (origin.X, origin.Y);
        if (width <= 0 || height <= 0) return null;
        IntPtr screen = GetDC(hwnd), memory = CreateCompatibleDC(screen), bitmap = CreateCompatibleBitmap(screen, width, height);
        IntPtr old = SelectObject(memory, bitmap);
        byte[] pixels;
        try
        {
            PrintWindow(hwnd, memory, 3);
            SelectObject(memory, old);
            var source = System.Windows.Interop.Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            var bgra = new FormatConvertedBitmap(source, PixelFormats.Bgra32, null, 0);
            pixels = new byte[width * 4 * height];
            bgra.CopyPixels(pixels, width * 4, 0);
        }
        finally
        {
            DeleteObject(bitmap);
            DeleteDC(memory);
            ReleaseDC(hwnd, screen);
        }
        return pixels;
    }

    private static string Describe(Brush? brush) => brush switch
    {
        null => "null",
        SolidColorBrush s => s.Color.ToString(),
        _ => brush.GetType().Name,
    };

    private static void Settle(Window window, int milliseconds) => TrashPolkaTabSeamScenario.Settle(window, milliseconds);

    private static byte[] Render(Window window, out int width, out int height, out int stride)
        => TrashPolkaTabSeamScenario.Render(window, out width, out height, out stride);
}

public static class TrashPolkaHiddenBarSeamScenario
{
    public static void Run()
    {
        string[] parts = (Environment.GetEnvironmentVariable(TrashPolkaTabSeamTests.CaseVariable) ?? "Green,top,single").Split(',');
        var accent = (Accent)Enum.Parse(typeof(Accent), parts[0]);
        bool bottom = parts[1] == "bottom";
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        ThemeManager.ApplyAccent(Theme.TrashPolka, accent);
        ThemeManager.Apply(Theme.TrashPolka);
        window.SetTabPlacement(bottom, persist: false);
        window.FocusPane(pane);

        // PowerShell on the default skin, as in the screenshot of the bug; the LCD skin's scanlines are the page's own pattern.
        window.OpenShell(TerminalProfile.PowerShell(), fixture.Root);
        ShellWindowFixture.PumpUntil(() => pane.Active?.Term != null);
        var terminal = pane.Active!;
        string text = Path.Combine(fixture.Root, "seam.txt");
        File.WriteAllText(text, "seam\r\n");
        window.OpenForEditing(text);
        ShellWindowFixture.PumpUntil(() => pane.Active?.Editor != null);
        var editor = pane.Active!;
        editor.Editor!.Options.HighlightCurrentLine = false;   // the first line lies right under the tab, and its wash is no part of the surface

        var switchTo = window.GetType().GetMethod("SwitchToTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var failures = new List<string>();
        foreach (var (name, tab) in new[] { ("terminal", terminal), ("editor", editor) })
        {
            switchTo.Invoke(window, new object[] { tab });
            window.SetMenuBar(pane, hidden: true, animate: false, persist: false);
            ShellWindowFixture.PumpUntil(() => pane.TerminalBarRow.Visibility != Visibility.Visible
                                               && pane.EditorBarRow.Visibility != Visibility.Visible);
            string label = $"seam-hiddenbar-{parts[1]}-{name}";
            string? failure = TrashPolkaTabSeamScenario.Check(window, pane, tab, bottom, label);
            Console.WriteLine($"{label} {failure ?? "ok"} ink {pane.ActiveTabInkBrush}");
            if (failure != null) failures.Add(failure + "; ink brush " + pane.ActiveTabInkBrush);
            window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }
}

public static class TrashPolkaPerformanceSurfaceScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        ThemeManager.ApplyAccent(Theme.TrashPolka, Accent.Orange);
        ThemeManager.Apply(Theme.TrashPolka);
        window.OpenPerformanceMonitor();
        ShellWindowFixture.PumpUntil(() => pane.Active?.Perf != null);
        var monitor = pane.Active!.Perf!;
        var hardware = new PerformanceHardwareInfo("CPU", "RAM", "GPU", "Network", 8, 1, 1, 1000, [], ["Adapter"], []);
        typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!
            .Invoke(monitor, new object[] { hardware });
        window.UpdateLayout();

        // The page carries the lighter list surface and its ink itself, so it never shows the window through it;
        // the tiles keep the darker face.
        Assert.Equal(MotifPart.Window, ThemeMotif.GetPart(monitor));
        Assert.Equal("ListPaneBrush", ThemeMotif.GetBaseBrush(monitor));
        Assert.NotNull(monitor.Background);
        Assert.Same(Application.Current.TryFindResource("MenuBackgroundBrush"), monitor.Resources["MonitorCellBrush"]);
        var tiles = TrashPolkaTabSeamScenario.Logical(monitor).OfType<Border>()
            .Where(b => ThemeMotif.GetBaseBrush(b) == "MonitorCellBrush" && ThemeMotif.GetPart(b) == MotifPart.Window).ToArray();
        Assert.NotEmpty(tiles);
        Assert.All(tiles, tile => Assert.True(ThemeMotif.GetCell(tile)));
    }
}

public static class TrashPolkaTabSeamScenario
{
    public static void Run()
    {
        string[] parts = (Environment.GetEnvironmentVariable(TrashPolkaTabSeamTests.CaseVariable) ?? "Red,top,single").Split(',');
        var accent = (Accent)Enum.Parse(typeof(Accent), parts[0]);
        bool bottom = parts[1] == "bottom", stacked = parts[2] == "stacked", dual = parts[2] == "dual" || stacked;
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var otherPane = (FilePane)window.FindName("RightPane");
        ThemeManager.ApplyAccent(Theme.TrashPolka, accent);
        ThemeManager.Apply(Theme.TrashPolka);
        window.SetTabPlacement(bottom, persist: false);
        if (dual) window.SplitPane();
        if (stacked) window.SetPaneOrientation(sideBySide: false);
        double appScale = parts.Length > 3 ? double.Parse(parts[3], System.Globalization.CultureInfo.InvariantCulture) : 1.0;
        if (appScale != 1.0) window.ApplyAppScale(appScale);
        window.FocusPane(pane);
        Settle(window, 500);

        // Every kind of page the active tab can open, each kept by reference so it can be brought back.
        var pages = new List<(string Name, SearchTab Tab)> { ("files", pane.Active!) };
        SearchTab Open(Action open, Func<SearchTab, bool> kind)
        {
            open();
            ShellWindowFixture.PumpUntil(() => pane.Active != null && kind(pane.Active));
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} opened {pane.Active!.Title}");
            return pane.Active!;
        }
        pages.Add(("terminal", Open(() => window.OpenShell(TerminalProfile.Cmd(), fixture.Root), t => t.Term != null)));
        string text = Path.Combine(fixture.Root, "seam.txt");
        File.WriteAllText(text, "seam\r\n");
        var editor = Open(() => window.OpenForEditing(text), t => t.Editor != null);
        pages.Add(("editor", editor));
        // A finished search, as the user runs it: its status row ("1 match") shows under the listing, so a bottom tab
        // meets that row and not the list surface.
        editor.Groups[0].Terms[0].Pattern = "seam";
        editor.CurrentFolder = fixture.Root;
        pane.RootPathBox.Text = fixture.Root;
        ShellWindowFixture.Click(window, "SearchButton");
        ShellWindowFixture.PumpUntil(() => !ReferenceEquals(pane.Active, editor) && pane.Active!.HasSearch
            && !pane.Active.IsSearching && pane.Active.Results.Count >= 1
            && pane.PaneStatusBar.Visibility == Visibility.Visible);
        pages.Add(("search", pane.Active!));
        pages.Add(("performance", Open(window.OpenPerformanceMonitor, t => t.Perf != null)));
        pages.Add(("processes", Open(window.OpenTaskManager, t => t.Procs != null)));
        pages.Add(("events", Open(window.OpenEventViewer, t => t.Events != null)));
        pages.Add(("registry", Open(window.OpenRegistryEditor, t => t.Registry != null)));
        pages.Add(("storage", Open(window.OpenStorageAnalyzer, t => t.Storage != null)));

        var switchTo = window.GetType().GetMethod("SwitchToTab", BindingFlags.NonPublic | BindingFlags.Instance)!;
        var failures = new List<string>();
        bool secondOnly = parts.Length > 4 && parts[4] == "second";
        foreach (var (name, tab) in secondOnly ? Enumerable.Empty<(string, SearchTab)>() : pages)
        {
            switchTo.Invoke(window, new object[] { tab });
            // A page with more below runs on into a bottom tab on purpose (the list peek), so read the join with
            // every scroller at its end, where the tab meets the page surface itself.
            Settle(window, 300);
            foreach (var scroller in Visuals(pane).OfType<ScrollViewer>()) scroller.ScrollToEnd();
            pane.RefreshBottomTabPeek();
            string label = $"seam-{accent}-{(bottom ? "bottom" : "top")}-{parts[2]}{(appScale != 1.0 ? "-" + (int)(appScale * 100) : "")}-{name}".ToLowerInvariant();
            string? failure = Check(window, pane, tab, bottom, label);
            Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {label} {failure ?? "ok"}");
            SaveWindow(window, label);
            if (failure != null) failures.Add(failure);
            // With two panes open, the pane without focus keeps its active tab, and that tab joins its page too.
            if (dual)
            {
                window.FocusPane(otherPane);
                Settle(window, 400);
                string? unfocused = Check(window, pane, tab, bottom, label + "-unfocused");
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {label}-unfocused {unfocused ?? "ok"}");
                if (unfocused != null) failures.Add(unfocused);
                window.FocusPane(pane);
                Settle(window, 200);
            }
        }
        // The second pane's own active tab, under focus and without it: in a stacked split it is the lower pane,
        // whose tab row sits right under the upper pane.
        if (dual)
        {
            window.FocusPane(otherPane);
            Settle(window, 300);
            // Performance moves over from the first pane, the way the tab card's Next pane button sends it.
            var files = otherPane.Active!;
            var performance = pages.Single(p => p.Name == "performance").Tab;
            window.FocusPane(pane);
            switchTo.Invoke(window, new object[] { performance });
            window.GetType().GetMethod("MoveTabToPaneAt", BindingFlags.NonPublic | BindingFlags.Instance)!
                .Invoke(window, new object[] { performance, otherPane, otherPane.Tabs.Count });
            ShellWindowFixture.PumpUntil(() => ReferenceEquals(otherPane.Active, performance));
            window.FocusPane(otherPane);
            foreach (var (name, tab) in new[] { ("files", files), ("performance", performance) })
            {
                switchTo.Invoke(window, new object[] { tab });
                string label = $"seam-{accent}-{(bottom ? "bottom" : "top")}-{parts[2]}-second-{name}".ToLowerInvariant();
                foreach (bool focused in new[] { true, false })
                {
                    window.FocusPane(focused ? otherPane : pane);
                    ScrollToFoot(window, otherPane);
                    string full = label + (focused ? "" : "-unfocused");
                    string? failure = Check(window, otherPane, tab, bottom, full);
                    Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {full} {failure ?? "ok"}");
                    SaveWindow(window, full);
                    if (failure != null) failures.Add(failure);
                }
                window.FocusPane(otherPane);
            }

            // The pane as people end up with it (from a 1.6.2 screenshot): Processes follows Performance over, the
            // folder tab goes back, so the active Performance tab is the FIRST tab, with an inactive one beside it,
            // under a terminal in the first pane.
            var processes = pages.Single(p => p.Name == "processes").Tab;
            var move = window.GetType().GetMethod("MoveTabToPaneAt", BindingFlags.NonPublic | BindingFlags.Instance)!;
            window.FocusPane(pane);
            switchTo.Invoke(window, new object[] { processes });
            move.Invoke(window, new object[] { processes, otherPane, otherPane.Tabs.Count });
            ShellWindowFixture.PumpUntil(() => ReferenceEquals(otherPane.Active, processes));
            move.Invoke(window, new object[] { files, pane, pane.Tabs.Count });
            ShellWindowFixture.PumpUntil(() => !otherPane.Tabs.Contains(files));
            window.FocusPane(otherPane);
            switchTo.Invoke(window, new object[] { performance });
            window.FocusPane(pane);
            switchTo.Invoke(window, new object[] { pages.Single(p => p.Name == "terminal").Tab });
            string first = $"seam-{accent}-{(bottom ? "bottom" : "top")}-{parts[2]}-second-first-performance".ToLowerInvariant();
            foreach (bool focused in new[] { false, true })
            {
                window.FocusPane(focused ? otherPane : pane);
                ScrollToFoot(window, otherPane);
                string full = first + (focused ? "" : "-unfocused");
                string? failure = Check(window, otherPane, performance, bottom, full);
                Console.WriteLine($"{DateTime.Now:HH:mm:ss.fff} {full} {failure ?? "ok"} tabs {string.Join("|", otherPane.Tabs.Select(t => t.Title))}");
                SaveWindow(window, full);
                if (failure != null) failures.Add(failure);
            }
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    /// <summary>
    /// The lower pane of a stacked split is short, so the Performance cards overflow it and a card's own edge can scroll
    /// past the join. Read it the way the first pane's pages are read: every scroller at its end, where the tab meets
    /// the page's foot.
    /// </summary>
    private static void ScrollToFoot(Window window, FilePane pane)
    {
        Settle(window, 300);
        foreach (var scroller in Visuals(pane).OfType<ScrollViewer>()) scroller.ScrollToEnd();
        pane.RefreshBottomTabPeek();
        Settle(window, 100);
    }

    /// <summary>The whole window as well, for the theme audit: ink strength, page against card tiers and the tab join
    /// read by eye across every page, accent and placement. Evidence runs only.</summary>
    private static void SaveWindow(Window window, string label)
    {
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is not { Length: > 0 }) return;
        var whole = Render(window, out int w, out int h, out int s);
        PaneRender.Save(BitmapSource.Create(w, h, 96, 96, PixelFormats.Pbgra32, null, whole, s), label + "-window");
    }

    /// <summary>
    /// Let the ink land: the raster layers are built in the background and repainted when they arrive. Background
    /// priority, because a live monitor keeps the dispatcher from ever going idle.
    /// </summary>
    internal static void Settle(Window window, int milliseconds)
    {
        var until = DateTime.UtcNow.AddMilliseconds(milliseconds);
        while (DateTime.UtcNow < until)
        {
            var frame = new System.Windows.Threading.DispatcherFrame();
            window.Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background,
                new Action(() => frame.Continue = false));
            System.Windows.Threading.Dispatcher.PushFrame(frame);
            System.Threading.Thread.Sleep(15);
        }
        window.UpdateLayout();
    }

    /// <summary>
    /// Reads the pixel rows across the join inside the tab's width, column by column, and takes the median over the
    /// columns, so an ink shape that happens to cross the join moves a few columns and not the answer. The tab side
    /// and the page side match, and no row jumps from its neighbour: a line or a shadow band shows as a jump, a
    /// different surface as a step. The frame is read only once two renders a moment apart agree, so a blend or a
    /// raster still landing is reported as unstable rather than as a seam. The marker stroke that fills the open tab
    /// ends a few rows before the join and is no part of the surface, so it is put away meanwhile.
    /// </summary>
    internal static string? Check(Window window, FilePane pane, SearchTab tab, bool bottom, string label)
    {
        var stroke = Visuals(MenuBarTabBlendScenario.TabBorder(pane, tab)).OfType<KillerFamily.Theming.MarkerBack>().Single(back => back.Name == "tabMark");
        stroke.Visibility = Visibility.Hidden;
        try { return CheckSurface(window, pane, tab, bottom, label); }
        finally { stroke.ClearValue(UIElement.VisibilityProperty); }
    }

    private static string? CheckSurface(Window window, FilePane pane, SearchTab tab, bool bottom, string label)
    {
        var root = PaneRender.Screen(window);
        double scale = PaneRender.DeviceScale(window);
        byte[]? pixels = null;
        int width = 0, height = 0, stride = 0, left = 0, right = 0, seam = 0;
        Rect face = default;
        bool stable = false;
        for (int attempt = 0; attempt < 12 && !stable; attempt++)
        {
            Settle(window, attempt == 0 ? 400 : 250);
            var tabBorder = MenuBarTabBlendScenario.TabBorder(pane, tab);
            face = PaneRender.Device(PaneRender.BoundsIn(tabBorder, root), scale);
            byte[] next = Render(window, out width, out height, out stride);
            left = (int)Math.Ceiling(face.Left) + 10;
            right = Math.Min(width - 1, (int)Math.Floor(face.Right) - 10);
            seam = (int)Math.Round(bottom ? face.Top : face.Bottom);
            if (pixels != null && pixels.Length == next.Length)
            {
                double change = 0;
                int count = 0;
                for (int y = Math.Max(0, seam - 10); y < Math.Min(height, seam + 10); y++)
                    for (int x = left; x < right; x++, count++)
                        change += Math.Abs(PaneRender.Luma(next, stride, x, y) - PaneRender.Luma(pixels, stride, x, y));
                stable = count > 0 && change / count < 1.0;
            }
            pixels = next;
        }

        var parts = Visuals(MenuBarTabBlendScenario.TabBorder(pane, tab)).OfType<Border>().ToArray();
        var ink = parts.Single(b => b.Name == "tabInk");
        string inkState = $"tab ink {ThemeMotif.GetBaseBrush(ink)} screen={ThemeMotif.GetScreen(ink)}";
        // The active tab's accent line runs along its foot by design (KillerPDF's tab), so its rows are the one line
        // the join is allowed. They are read past, and the rows on either side of it still have to match.
        var accentRows = new HashSet<int>();
        if (parts.FirstOrDefault(b => b.Name == "tabAccentLine") is { IsVisible: true } accent)
        {
            var line = PaneRender.Device(PaneRender.BoundsIn(accent, root), scale);
            int into = bottom ? -1 : 1;
            for (int y = (int)Math.Floor(line.Top); y < (int)Math.Ceiling(line.Bottom); y++) accentRows.Add((y - seam) * into);
            // Its soft edge spills one row further into the tab. The rows at the join itself are always read.
            if (accentRows.Min() < 0) accentRows.Add(accentRows.Min() - 1);
        }
        // A tool page's toolbar controls are not the page surface. From a control's edge on, the rows are the
        // control's. Nothing may start in the first two rows, where a line at the join would be.
        if ((tab.Procs ?? tab.Events ?? tab.Registry ?? (DependencyObject?)tab.Storage) is { } tool)
            foreach (var control in Visuals(tool).OfType<FrameworkElement>().Where(e => e.IsVisible && e.ActualWidth > 0
                && e is TextBox or System.Windows.Controls.Primitives.ButtonBase or Border { BorderThickness.Top: > 0, Background: not null }))
            {
                var area = PaneRender.Device(PaneRender.BoundsIn(control, root), scale);
                if (area.Right <= left || area.Left >= right) continue;
                int edge = bottom ? seam - (int)Math.Ceiling(area.Bottom) : (int)Math.Floor(area.Top) - seam;
                // One row early: a box's outline is drawn by a frame around it.
                if (edge is >= 3 and <= 6) for (int y = edge - 1; y <= 6; y++) accentRows.Add(y);
            }
        Console.WriteLine($"{label} rows left out {string.Join(",", accentRows.OrderBy(y => y))}");
        // Brightness alone only says whether a line or a shadow runs along the join: no row may jump from its neighbor.
        // Whether the two sides are one surface is the picture's question (Picture below), because the Trash Polka
        // artwork can be lighter or darker on one side of the join by itself (a dark trace lying right along it).
        string? rendered = Join(pixels!, stride, height, seam, left, right, bottom, accentRows, levels: false);
        if (stable && rendered != null)
        {
            // A long stroke of the artwork can lie right along the join. A line or a shadow is still there without the
            // artwork, and the artwork itself is compared in Picture.
            byte[] bare = WithoutArtwork(window);
            if (Join(bare, stride, height, seam, left, right, bottom, accentRows, levels: false) == null)
            {
                Console.WriteLine($"{label} only the artwork: {rendered}");
                (pixels, rendered) = (bare, null);
            }
        }
        if (stable && rendered == null)
        {
            // The same frame with a faint line drawn along the join, in the first page row the reader reads next to
            // another read row, has to fail, or the pass says nothing. Where a toolbar's controls fill every row there,
            // the picture check below stands alone.
            int[] readable = new[] { 1, 2, 0 }.Where(o => !accentRows.Contains(o)
                && (!accentRows.Contains(o - 1) || (o < 2 && !accentRows.Contains(o + 1)))).ToArray();
            if (readable.Length == 0) return Picture(window, pane, tab, bottom, label, seam, left, right, accentRows);
            int planted = seam + readable[0] * (bottom ? -1 : 1);
            bool sees = new[] { 8, -8 }.Any(by =>
            {
                var moved = (byte[])pixels!.Clone();
                for (int x = left; x < right; x++)
                    for (int c = 0; c < 3; c++)
                        moved[planted * stride + x * 4 + c] = (byte)Math.Max(0, Math.Min(255, moved[planted * stride + x * 4 + c] + by));
                return Join(moved, stride, height, seam, left, right, bottom, accentRows, levels: false) != null;
            });
            if (!sees) return $"{label}: the reader misses a seam put into this frame";
            return Picture(window, pane, tab, bottom, label, seam, left, right, accentRows);
        }
        SaveMagnified(pixels!, stride, width, height,
            new Int32Rect((int)face.Left - 24, (int)face.Top - 24, (int)face.Width + 48, (int)face.Height + 48), 4, label);
        return $"{label}: {(stable ? "" : "UNSTABLE ")}{rendered ?? "no seam in the last frame"}; {inkState}";
    }

    /// <summary>The window with its surfaces, edges, shadows and grain, and none of Trash Polka's artwork.</summary>
    private static byte[] WithoutArtwork(Window window)
    {
        var resources = Application.Current.Resources;
        resources["ThemeMotif"] = false;
        try
        {
            ThemeMotif.Retune();
            Settle(window, 400);
            return Render(window, out _, out _, out _);
        }
        finally
        {
            resources.Remove("ThemeMotif");
            ThemeMotif.Retune();
            Settle(window, 400);
        }
    }

    /// <summary>
    /// Whether the active tab shows the page's own picture. The inked surface just across the join is found, and a
    /// patch carrying exactly its ink (part, base brush, strength) is laid over the tab's face, under the pane's
    /// shadows like the tab itself. The ink is pinned to the window, so the patch shows what the page would show at
    /// those pixels. With grain and the accent line put away on both, the tab's rows next to the join have to match it
    /// pixel for pixel; a tab inked with another brush or strength does not, and the check proves that on every run.
    /// </summary>
    internal static string? Picture(Window window, FilePane pane, SearchTab tab, bool bottom, string label,
        int seam, int left, int right, ISet<int> skip)
    {
        var root = PaneRender.Screen(window);
        double scale = PaneRender.DeviceScale(window);
        var tabBorder = MenuBarTabBlendScenario.TabBorder(pane, tab);
        var parts = Visuals(tabBorder).OfType<Border>().ToArray();
        int into = bottom ? -1 : 1;

        // The page surface: the topmost inked element three rows across the join that is not part of the tab. Hit testing
        // skips surfaces that ignore the mouse (the tool pages' face backing), so the tree is walked in drawing order
        // instead, and the last inked element drawn over that point wins. A scroller's clip hides what lies outside it.
        var probe = new Point((left + right) / 2.0 / scale, (seam + 3 * into + 0.5) / scale);
        bool Shown(FrameworkElement fe)
        {
            if (!PaneRender.BoundsIn(fe, root).Contains(probe)) return false;
            for (var at = VisualTreeHelper.GetParent(fe) as FrameworkElement; at != null && !ReferenceEquals(at, root);
                 at = VisualTreeHelper.GetParent(at) as FrameworkElement)
                if ((at is ScrollContentPresenter || at.ClipToBounds || at.Clip != null) && !PaneRender.BoundsIn(at, root).Contains(probe))
                    return false;
            return true;
        }
        var page = Visuals(root).OfType<FrameworkElement>()
            .Where(fe => ThemeMotif.GetPart(fe) != MotifPart.None && fe.IsVisible && fe.ActualWidth > 0 && fe.Opacity > 0
                && !ReferenceEquals(fe, tabBorder) && !fe.IsAncestorOf(tabBorder) && !tabBorder.IsAncestorOf(fe) && Shown(fe))
            .LastOrDefault();
        if (page == null) return $"{label}: no inked page surface across the join";
        string pageInk = $"page {page.GetType().Name}/{page.Name} {ThemeMotif.GetBaseBrush(page)} screen={ThemeMotif.GetScreen(page)} cell={ThemeMotif.GetCell(page)}";

        var stack = pane.PaneStack;
        Rect box = tabBorder.TransformToAncestor(stack).TransformBounds(new Rect(tabBorder.RenderSize));
        var patch = new Border
        {
            IsHitTestVisible = false, HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Top,
            Margin = new Thickness(box.X, box.Y, 0, 0), Width = box.Width, Height = box.Height,
        };
        Grid.SetRowSpan(patch, Math.Max(1, stack.RowDefinitions.Count));
        Grid.SetColumnSpan(patch, Math.Max(1, stack.ColumnDefinitions.Count));
        Panel.SetZIndex(patch, 25);   // over the tab bar (20), under the scroll shadow (30)
        patch.SetResourceReference(Border.BackgroundProperty, ThemeMotif.GetBaseBrush(page));
        ThemeMotif.SetBaseBrush(patch, ThemeMotif.GetBaseBrush(page));
        ThemeMotif.SetMotifBrush(patch, ThemeMotif.GetMotifBrush(page));
        ThemeMotif.SetScreen(patch, ThemeMotif.GetScreen(page));
        ThemeMotif.SetCell(patch, ThemeMotif.GetCell(page));
        ThemeMotif.SetPage(patch, ThemeMotif.GetPage(page));
        ThemeMotif.SetPreview(patch, ThemeMotif.GetPreview(page));
        ThemeMotif.SetSecondPane(patch, ThemeMotif.GetSecondPane(page));
        ThemeMotif.SetPart(patch, ThemeMotif.GetPart(page));

        var hidden = parts.Where(b => b.Name is "tabGrain" or "tabAccentLine" or "tabListPeek" && b.Visibility == Visibility.Visible).ToArray();
        foreach (var part in hidden) part.Visibility = Visibility.Hidden;
        string original = pane.ActiveTabInkBrush;
        try
        {
            int stride = (int)Math.Ceiling(root.ActualWidth * scale) * 4;
            // Only the compared rows have to hold still: the live graphs elsewhere on a Performance page never do.
            int from = bottom ? seam : seam - 8, to = bottom ? seam + 8 : seam;
            bool Same(byte[] a, byte[] b)
            {
                if (a.Length != b.Length) return false;
                for (int y = from; y < to; y++)
                    for (int i = y * stride + left * 4; i < y * stride + right * 4; i++)
                        if (a[i] != b[i]) return false;
                return true;
            }
            byte[] Steady()
            {
                byte[]? last = null;
                for (int attempt = 0; attempt < 6; attempt++)
                {
                    Settle(window, attempt == 0 ? 250 : 150);
                    var frame = Render(window, out _, out _, out _);
                    if (last != null && Same(last, frame)) return frame;
                    last = frame;
                }
                return last!;
            }
            var withTab = Steady();
            stack.Children.Add(patch);
            var withPage = Steady();
            stack.Children.Remove(patch);

            // The tab's rows next to the join, inside its width; the title and the close button sit above them.
            (double Median, double Tail) Compare(byte[] tabFrame)
            {
                var diffs = new List<int>();
                for (int o = 1; o <= 8; o++)
                {
                    int y = bottom ? seam + o - 1 : seam - o;
                    for (int x = left; x < right; x++)
                    {
                        int i = y * stride + x * 4, worst = 0;
                        for (int c = 0; c < 3; c++) worst = Math.Max(worst, Math.Abs(tabFrame[i + c] - withPage[i + c]));
                        diffs.Add(worst);
                    }
                }
                diffs.Sort();
                return (diffs[diffs.Count / 2], diffs[diffs.Count * 9 / 10]);
            }
            var (median, tail) = Compare(withTab);
            Console.WriteLine($"{label} picture median {median} tail {tail}; {pageInk}; tab ink {pane.ActiveTabInkBrush}");

            // The same tab inked with another surface's brush has to fail, or the pass says nothing. Several surfaces
            // share a color on some themes (the terminal and the list), so the one furthest from the tab's own is used.
            Color Of(string key) => (Application.Current.TryFindResource(key) as SolidColorBrush)?.Color ?? Colors.Transparent;
            int Distance(Color a, Color b) => Math.Abs(a.R - b.R) + Math.Abs(a.G - b.G) + Math.Abs(a.B - b.B);
            pane.ActiveTabInkBrush = new[] { "ListPaneBrush", "MenuBackgroundBrush", "PaneBrush", "ToolBarBrush" }
                .Where(key => key != original).OrderByDescending(key => Distance(Of(key), Of(original))).First();
            var (wrongMedian, wrongTail) = Compare(Steady());
            pane.ActiveTabInkBrush = original;
            Console.WriteLine($"{label} picture with the wrong brush: median {wrongMedian} tail {wrongTail}");
            if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } evidence)
                File.AppendAllText(Path.Combine(evidence, "seam-picture.txt"),
                    $"{label} median {median} tail {tail}, wrong brush median {wrongMedian} tail {wrongTail}; {pageInk}{Environment.NewLine}");

            if (median > PictureMedian || tail > PictureTail)
            {
                var crop = new Int32Rect(left - 34, Math.Min(seam, seam - 40 * into), right - left + 68, 40);
                SaveMagnified(withTab, stride, stride / 4, withTab.Length / stride, crop, 4, label + "-tab");
                SaveMagnified(withPage, stride, stride / 4, withPage.Length / stride, crop, 4, label + "-page");
                return $"{label}: the tab's picture is not the page's (median {median}, 90% {tail}); {pageInk}; tab ink {original}";
            }
            if (wrongMedian <= PictureMedian && wrongTail <= PictureTail)
                return $"{label}: the picture check misses a tab inked with the wrong brush";
            return null;
        }
        finally
        {
            if (stack.Children.Contains(patch)) stack.Children.Remove(patch);
            if (pane.ActiveTabInkBrush != original) pane.ActiveTabInkBrush = original;
            foreach (var part in hidden) part.Visibility = Visibility.Visible;
            Settle(window, 200);
        }
    }

    /// <summary>How far the tab's picture may stray from the page's: rounding where two pieces of one bitmap are drawn
    /// at different places, and the odd glyph pixel of the title.</summary>
    private const int PictureMedian = 3, PictureTail = 12;

    /// <summary>
    /// The join test itself on one frame: the rows across the join inside the tab's width, column by column, medians
    /// over the columns. Null when the tab and the page are one surface, otherwise what the rows read.
    /// </summary>
    internal static string? Join(byte[] frame, int stride, int height, int seam, int left, int right, bool bottom,
        ISet<int>? skip = null, bool levels = true)
    {
        skip ??= new HashSet<int>();
        // Positive offsets go into the page, negative ones into the tab.
        int into = bottom ? -1 : 1;
        double At(int x, int offset)
            => PaneRender.Luma(frame, stride, x, Math.Max(0, Math.Min(height - 1, seam + offset * into)));
        var columns = Enumerable.Range(left, Math.Max(0, right - left)).ToArray();
        double Median(IEnumerable<double> values)
        {
            var sorted = values.OrderBy(v => v).ToArray();
            return sorted.Length == 0 ? 0 : sorted[sorted.Length / 2];
        }
        // A table row's text can run right down to the join. A seam spans the tab's whole width, so the columns a
        // glyph crosses near the join are left out rather than read as a lighter page. Grain never strays this far.
        // The tab side is read from its first four rows clear of the accent line, which can sit a row or two off the
        // join and would otherwise read as a lighter tab.
        var tabRows = Enumerable.Range(3, 8).Select(o => -o).Where(o => !skip.Contains(o)).Take(4).ToArray();
        double tabLevel = Median(columns.Select(x => tabRows.Average(o => At(x, o))));
        var clear = columns.Where(x => Enumerable.Range(1, 6).All(o => Math.Abs(At(x, o) - tabLevel) < 60)).ToArray();
        if (clear.Length >= columns.Length / 4) columns = clear;
        // A control standing right under the tab (the Search box of the tool pages, at 110%) takes its rows out.
        var pageSide = Enumerable.Range(2, 4).Where(o => !skip.Contains(o)).ToArray();
        // One row of grain can sit three levels off the next, so a level needs four of them. The two rows at the join
        // make up the number when a control has taken some.
        if (pageSide.Length < 4) pageSide = [.. Enumerable.Range(0, 2).Where(o => !skip.Contains(o)), .. pageSide];
        if (pageSide.Length == 0) pageSide = [1];
        // Rows in skip (the accent line) are left out of the jump. A jump is a change between neighboring rows, so the rows
        // on either side of the line are not compared with each other: they lie four or more rows apart, and the artwork
        // itself changes over that distance (the Performance tab on Trash Polka, where the tab's hexagons end at the line).
        // The step below still holds the tab above the line to the page.
        var read = Enumerable.Range(-6, 9).Where(o => !skip.Contains(o)).ToArray();
        // Solid ink that ends near the join can cover most of a tab and is no seam. The columns without any are the
        // bare surface, and a seam runs through those too. When hardly any are bare, every column is read.
        bool Inked(int x, int offset)
        {
            int i = Math.Max(0, Math.Min(height - 1, seam + offset * into)) * stride + x * 4;
            return Math.Max(frame[i], Math.Max(frame[i + 1], frame[i + 2])) > 48 || Colored(x, offset);
        }
        bool Colored(int x, int offset)
        {
            int i = Math.Max(0, Math.Min(height - 1, seam + offset * into)) * stride + x * 4;
            return Math.Max(frame[i], Math.Max(frame[i + 1], frame[i + 2]))
                 - Math.Min(frame[i], Math.Min(frame[i + 1], frame[i + 2])) > 14;
        }
        int[] near = [.. tabRows.Concat(read).Concat(pageSide).Distinct()];
        var bare = columns.Where(x => !near.Any(o => Inked(x, o))).ToArray();
        // A surface lighter than that has no bare columns, and there the ones without color stand in for them. Artwork
        // in the accent color that begins at the join would otherwise read as a lighter page.
        var plain = columns.Where(x => !near.Any(o => Colored(x, o))).ToArray();
        if (bare.Length >= (right - left) / 4) columns = bare;
        else if (plain.Length >= (right - left) / 4) columns = plain;
        double step = Median(columns.Select(x => pageSide.Average(o => At(x, o)) - tabRows.Average(o => At(x, o))));
        // Ink that crosses most columns somewhere near the join leaves too few of them bare from end to end, and ink
        // that stops there then reads as a step. The bare pixels of each side say whether the surface itself changes.
        if (Math.Abs(step) >= 6 && columns != bare)
        {
            double[] Bare(int[] rows) => [.. from o in rows from x in columns where !Inked(x, o) select At(x, o)];
            double[] page = Bare(pageSide), tab = Bare(tabRows);
            if (page.Length >= pageSide.Length * columns.Length / 4 && tab.Length >= tabRows.Length * columns.Length / 4 && tab.Length > 0)
                step = page.Average() - tab.Average();
        }
        // Signed, so the grain's pixel-to-pixel noise cancels out and only a change most columns share is left. Read
        // through the tab and up to two rows into the page: a line or a shadow at the join sits there, while deeper
        // page rows carry the page's own pattern (the LCD screen's scanlines).
        double jump = Enumerable.Range(0, read.Length - 1).Where(i => read[i + 1] - read[i] == 1)
            .Select(i => Math.Abs(Median(columns.Select(x => At(x, read[i + 1]) - At(x, read[i]))))).DefaultIfEmpty(0).Max();
        // A different surface is a level change with flat sides. The soft edge of a brush stroke lying along the join
        // (Yellow's wide stroke under a bottom Performance tab) ramps the page rows themselves by more than the step,
        // with no row jumping, and the tab carries the same ink on through: that is the art, not a seam.
        var pageRows = pageSide.Select(o => Median(columns.Select(x => At(x, o)))).ToArray();
        bool pageRamps = pageRows.Max() - pageRows.Min() > Math.Abs(step);
        if ((!levels || Math.Abs(step) < 6 || pageRamps) && jump < 6) return null;
        string rows = string.Join(" ", Enumerable.Range(-6, 12).Select(o => $"{o}:{Median(columns.Select(x => At(x, o))):0}"));
        return $"step {step:0.0} jump {jump:0.0} rows {rows}";
    }

    internal static byte[] Render(Window window, out int width, out int height, out int stride)
    {
        var root = PaneRender.Screen(window);
        for (int pass = 0; pass < 3; pass++)
            root.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Loaded, new Action(() => root.UpdateLayout()));
        root.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { }));
        double scale = PaneRender.DeviceScale(window);
        width = (int)Math.Ceiling(root.ActualWidth * scale);
        height = (int)Math.Ceiling(root.ActualHeight * scale);
        var bitmap = new RenderTargetBitmap(width, height, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render(root);
        stride = width * 4;
        var pixels = new byte[stride * height];
        bitmap.CopyPixels(pixels, stride, 0);
        return pixels;
    }

    private static void SaveMagnified(byte[] pixels, int stride, int width, int height, Int32Rect crop, int magnification, string name)
    {
        int x = Math.Max(0, crop.X), y = Math.Max(0, crop.Y);
        crop = new Int32Rect(x, y, Math.Min(crop.Width, width - x), Math.Min(crop.Height, height - y));
        PaneRender.SaveMagnified(pixels, stride, height, crop, magnification, name);
    }

    private static IEnumerable<DependencyObject> Visuals(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var d in Visuals(VisualTreeHelper.GetChild(root, i))) yield return d;
    }

    internal static IEnumerable<DependencyObject> Logical(DependencyObject root)
    {
        yield return root;
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            foreach (var d in Logical(child)) yield return d;
    }
}
