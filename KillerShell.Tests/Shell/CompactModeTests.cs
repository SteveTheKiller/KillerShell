using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shell;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Compact mode puts the title bar and the footer away and leaves the tab strip in their place.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class CompactModeTests
{
    [Fact]
    public Task TheTitleBarAndFooterLeaveAndComeBackWhereTheyWere()
        => RuntimeComponentProcess.Run(nameof(CompactModeScenario), timeoutMilliseconds: 240000);

    [Fact]
    public Task AWindowLeftCompactOpensCompact()
        => RuntimeComponentProcess.Run(nameof(CompactStartScenario));

    [Fact]
    public Task ThePanesStandAsFarFromTheTopAsFromTheOtherEdges()
        => RuntimeComponentProcess.Run(nameof(CompactEdgesScenario), timeoutMilliseconds: 120000);
}

/// <summary>Without the title bar and the footer the panes keep the same few pixels to the window's top, foot and side,
/// floating, snapped or maximized. The mouse still reaches a tab at the very top of the screen.</summary>
public static class CompactEdgesScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        ((FrameworkElement)window.FindName("ElevatedTag")).Visibility = Visibility.Collapsed;
        PaneTiling.Settle(window);
        double titled = Faces(window).Min(face => face.Top);
        window.SetCompactMode(true, animate: false);

        // One tab, so there is no strip and the pane itself is at the top.
        Everywhere(window, "lone");

        foreach (string name in new[] { "Music", "Photos" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".txt"), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Title == name && window.Pane.Active.Results.Count == 1);
        }
        Everywhere(window, "tabs");
        window.SetTabPlacement(true, persist: false);
        Everywhere(window, "tabs-below");
        window.SetTabPlacement(false, persist: false);

        var first = window.Pane;
        PaneTiling.Drop(window, first.Tabs.First(), first, 0.95, 0.5);
        Everywhere(window, "side-by-side");
        PaneTiling.Drop(window, first.Tabs.First(), first, 0.5, 0.95);
        Everywhere(window, "stacked");

        ThemeManager.Apply(Theme.TrashPolka);
        Everywhere(window, "trash-polka");
        ThemeManager.Apply(Theme.Dark);
        window.ApplyAppScale(1.25);
        Everywhere(window, "larger-text");
        window.ApplyAppScale(1);

        // The title bar is back and nothing about the window with one has changed.
        window.SetCompactMode(false, animate: false);
        PaneTiling.Settle(window);
        Assert.Equal(titled, Faces(window).Min(face => face.Top), 1);
    }

    private static void Everywhere(MainWindow window, string layout)
    {
        IntPtr handle = new System.Windows.Interop.WindowInteropHelper(window).Handle;
        Check(window, layout + "-floating");
        Assert.True(GetWindowRect(handle, out var was));
        var work = Rect.Transform(SystemParameters.WorkArea, PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice);
        int left = (int)Math.Round(work.Left), top = (int)Math.Round(work.Top), width = (int)Math.Round(work.Width), height = (int)Math.Round(work.Height);
        Move(handle, left + width / 2, top, width - width / 2, height);
        Check(window, layout + "-half");
        Move(handle, left, top, width, height);
        Check(window, layout + "-snapped-full");
        Move(handle, was.Left, was.Top, was.Right - was.Left, was.Bottom - was.Top);
        window.WindowState = WindowState.Maximized;
        Check(window, layout + "-maximized");
        TheTopRowStillWorks(window, layout);
        window.WindowState = WindowState.Normal;
        PaneTiling.Settle(window);
    }

    private static void Check(MainWindow window, string where)
    {
        PaneTiling.Settle(window);
        RightToLeftWindowScenario.Capture(window, where);
        Rect inside = Inside(window);
        var faces = Faces(window);
        double gap = where.StartsWith("larger-text", StringComparison.Ordinal) ? 5 : 4;
        // Every pane along an edge, not only the first one.
        foreach (Rect face in faces.Where(face => face.Top - inside.Top < 12)) Near(gap, face.Top - inside.Top, where + ", top of " + face);
        foreach (Rect face in faces.Where(face => inside.Bottom - face.Bottom < 12)) Near(gap, inside.Bottom - face.Bottom, where + ", foot of " + face);
        foreach (Rect face in faces.Where(face => inside.Right - face.Right < 12)) Near(gap, inside.Right - face.Right, where + ", side of " + face);
        Assert.Contains(faces, face => face.Top - inside.Top < 12);
    }

    // The screen's edge stops the mouse, so its very first row has to do what the control under it does.
    private static void TheTopRowStillWorks(MainWindow window, string layout)
    {
        var content = (FrameworkElement)window.Content;
        double top = Inside(window).Top + 0.5;
        Rect rail = Place(window, (FrameworkElement)window.FindName("IconRail"));
        Assert.True(Within(content.InputHitTest(new Point(rail.Left + rail.Width / 2, top)), (DependencyObject)window.FindName("IconRail")), layout + ": the rail");
        foreach (var pane in ShellWindowFixture.Tiles(window).Tree.Panes)
        {
            Rect page = Place(window, pane.ResultsPane);
            if (window.HasLoneTabGrip(pane) && page.Top < 12 && !window.TabsAtBottom)
            {
                // A lone tab's lip comes out for a pointer resting there.
                var at = new Point(page.Left + page.Width / 2, top);
                Assert.True(Within(content.InputHitTest(at), pane), layout + ": the pane with one tab");
                PaneTabBarScenario.Rest(window, pane, content.TranslatePoint(at, pane.ResultsPane));
                Assert.True(pane.LoneTabGrip.IsVisible, layout + ": the lip of a lone tab");
                Assert.True(Within(content.InputHitTest(at), pane.LoneTabGrip), layout + ": the lip under the pointer");
                pane.LoneTabGrip.Visibility = Visibility.Collapsed;
            }
            if (pane.TabBar.Visibility != Visibility.Visible || Grid.GetRow(pane.TabBar) != 0 || Place(window, pane.TabBar).Top > 12) continue;
            foreach (var tab in pane.Tabs.Where(tab => tab.IsStripVisible))
            {
                var shown = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
                Rect place = Place(window, shown);
                Assert.True(Within(content.InputHitTest(new Point(place.Left + place.Width / 2, top)), shown), layout + ": the tab " + tab.Title);
            }
            Rect tabs = Place(window, pane.TabStripHost), button = Place(window, pane.NewTabBtn);
            if (button.Left - tabs.Right > 8)
                Assert.True(Within(content.InputHitTest(new Point((tabs.Right + button.Left) / 2, top)), pane.TabBar), layout + ": the strip beside the tabs");
        }
    }

    private static bool Within(IInputElement? hit, DependencyObject part)
    {
        var node = hit as DependencyObject;
        while (node != null && !ReferenceEquals(node, part)) node = VisualTreeHelper.GetParent(node);
        return node != null;
    }

    /// <summary>Each pane with its tabs, as it is seen.</summary>
    private static List<Rect> Faces(MainWindow window)
        => [.. ShellWindowFixture.Tiles(window).Tree.Panes.Select(pane =>
        {
            Rect face = Place(window, pane.ResultsPane);
            if (pane.TabBar.Visibility == Visibility.Visible) face.Union(Place(window, pane.TabBar));
            return face;
        })];

    /// <summary>The window without its outline.</summary>
    private static Rect Inside(MainWindow window)
    {
        var content = (FrameworkElement)window.Content;
        var edge = ((Border)window.FindName("WindowFrame")).BorderThickness;
        return new Rect(edge.Left, edge.Top, content.ActualWidth - edge.Left - edge.Right, content.ActualHeight - edge.Top - edge.Bottom);
    }

    private static Rect Place(MainWindow window, FrameworkElement part)
        => part.TransformToAncestor((Visual)window.Content).TransformBounds(new Rect(part.RenderSize));

    private static void Near(double expected, double actual, string where)
        => Assert.True(Math.Abs(expected - actual) < 0.7, $"{where}: {actual:0.##} instead of {expected:0.##}");

    private static void Move(IntPtr window, int left, int top, int width, int height)
        => Assert.True(SetWindowPos(window, IntPtr.Zero, left, top, width, height, 0x0014));   // no activation, no change of order

    [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential)]
    private struct Bounds
    {
        internal int Left, Top, Right, Bottom;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool GetWindowRect(IntPtr window, out Bounds bounds);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(IntPtr window, IntPtr after, int left, int top, int width, int height, uint flags);
}

public static class CompactStartScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["CompactMode"] = "1" });
        PaneTiling.Settle(fixture.Window);
        CompactModeScenario.CheckCompact(fixture.Window);
    }
}

public static class CompactModeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        LayoutDirection.Install();
        ((FrameworkElement)window.FindName("ElevatedTag")).Visibility = Visibility.Collapsed;
        PaneTiling.Settle(window);

        // A lone tab has no strip, in compact mode either.
        Assert.Equal(Visibility.Collapsed, window.Pane.TabBar.Visibility);
        RoundTrip(window);
        Assert.Equal(Visibility.Collapsed, window.Pane.TabBar.Visibility);

        foreach (string name in new[] { "Music", "Photos", "Projects" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            foreach (string file in new[] { "one.txt", "two.log", "three.csv" }) File.WriteAllText(Path.Combine(folder, name + "-" + file), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Title == name && window.Pane.Active.Results.Count == 3);
        }
        PaneTiling.Settle(window);
        RightToLeftWindowScenario.Capture(window, "compact-off");
        RoundTrip(window);

        // Maximized, the tabs come down out of the title bar as it goes, and go back up with it.
        window.WindowState = WindowState.Maximized;
        PaneTiling.Settle(window);
        Assert.True(window.TabsInTitleBar);
        RightToLeftWindowScenario.Capture(window, "compact-maximized-off");
        RoundTrip(window);
        Assert.True(window.TabsInTitleBar);
        Switch(window, true);
        Assert.False(window.TabsInTitleBar);
        RightToLeftWindowScenario.Capture(window, "compact-maximized");
        window.WindowState = WindowState.Normal;
        PaneTiling.Settle(window);
        CheckCompact(window);

        // The search lives in the title bar, so it brings the bar back for as long as it is open.
        window.Activate();
        ToolSearchBox.Open(window);
        PaneTiling.Settle(window);
        Assert.True(Part(window, "TitleBarGrid").IsVisible);
        Assert.False(Part(window, "FooterBar").IsVisible);
        RightToLeftWindowScenario.Capture(window, "compact-tool-search");
        window.ToggleToolSearch();
        PaneTiling.Settle(window);
        CheckCompact(window);
        ToolSearchBox.OpenFileSearch(window);
        PaneTiling.Settle(window);
        Assert.True(Part(window, "TitleBarGrid").IsVisible);
        window.ToggleSearchPanel();
        PaneTiling.Settle(window);
        CheckCompact(window);

        // The window's own menu offers the way out.
        Assert.True(WindowCard(window).Checked == true);

        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            CheckCompact(window);
            RightToLeftWindowScenario.Capture(window, "compact-" + theme);
        }
        foreach (var theme in new[] { Theme.SE98, Theme.Dark })
        {
            ThemeManager.Apply(theme);
            PaneTiling.Settle(window);
            Switch(window, false);
            RoundTrip(window);
            SetAway(window, 0.5);
            RightToLeftWindowScenario.Capture(window, "compact-halfway-" + theme);
            SetAway(window, 0);
            Switch(window, true);
        }

        foreach (double scale in new[] { 1.1, 1.25 })
        {
            window.ApplyAppScale(scale);
            PaneTiling.Settle(window);
            CheckCompact(window);
            RightToLeftWindowScenario.Capture(window, "compact-scale-" + scale.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
        window.ApplyAppScale(1);
        PaneTiling.Settle(window);

        // Side by side, and with the tabs along the bottom.
        var first = window.Pane;
        PaneTiling.Drop(window, first.Tabs.First(), first, 0.95, 0.5);
        CheckCompact(window);
        RightToLeftWindowScenario.Capture(window, "compact-two-panes");
        window.SetTabPlacement(true, persist: false);
        PaneTiling.Settle(window);
        Assert.False(Part(window, "TitleBarGrid").IsVisible);
        RightToLeftWindowScenario.Capture(window, "compact-tabs-bottom");
        window.SetTabPlacement(false, persist: false);

        LocaleManager.Apply(Locale.Ar);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.RightToLeft);
        PaneTiling.Settle(window);
        CheckCompact(window);
        RightToLeftWindowScenario.Capture(window, "compact-arabic");
        LocaleManager.Apply(Locale.EnUS);
    }

    /// <summary>Into compact mode and out again, which has to leave everything exactly where it was.</summary>
    private static void RoundTrip(MainWindow window)
    {
        Rect title = Place(window, Part(window, "TitleBarGrid")), footer = Place(window, Part(window, "FooterBar")), page = Place(window, window.Pane.ResultsPane);
        double caption = WindowChrome.GetWindowChrome(window).CaptionHeight;
        Switch(window, true);
        CheckCompact(window);
        Switch(window, false);
        Near(title, Place(window, Part(window, "TitleBarGrid")));
        Near(footer, Place(window, Part(window, "FooterBar")));
        Near(page, Place(window, window.Pane.ResultsPane));
        Assert.Equal(caption, WindowChrome.GetWindowChrome(window).CaptionHeight, 1);
    }

    private static void Switch(MainWindow window, bool on)
    {
        Assert.Equal(!on, window.Compact);
        Assert.True(PaneKeyboardScenario.Raise(window, Key.F11, ModifierKeys.None).Handled);
        Assert.Equal(on, window.Compact);
        // The page glides from one place to the other and never past either.
        double from = Place(window, window.Pane.ResultsPane).Top;
        var tops = new List<double>();
        ShellWindowFixture.PumpUntil(() =>
        {
            tops.Add(Place(window, window.Pane.ResultsPane).Top);
            // A bar holds a height of its own for as long as it is sliding.
            return new[] { "FooterBar", "TitleBarGrid" }.All(name => on ? !Part(window, name).IsVisible : double.IsNaN(Part(window, name).Height));
        });
        PaneTiling.Settle(window);
        double to = Place(window, window.Pane.ResultsPane).Top;
        Assert.All(tops, top => Assert.True(top >= Math.Min(from, to) - 1.5 && top <= Math.Max(from, to) + 1.5,
            "from " + from + " to " + to + " by way of " + string.Join(", ", tops)));
    }

    internal static void CheckCompact(MainWindow window)
    {
        Assert.True(window.Compact);
        ShellWindowFixture.PumpUntil(() => !Part(window, "TitleBarGrid").IsVisible && !Part(window, "FooterBar").IsVisible);
        Assert.Equal(0, WindowChrome.GetWindowChrome(window).CaptionHeight, 1);
        var content = (FrameworkElement)window.Content;
        Rect strip = Place(window, window.Pane.TabBar), tiles = Place(window, ShellWindowFixture.Tiles(window));
        // Each pane shows its tabs only when it has more than one, and starts at the top of the window either way.
        foreach (var pane in ShellWindowFixture.Tiles(window).Tree.Panes)
            Assert.Equal(pane.Tabs.Count > 1, pane.TabBar.Visibility == Visibility.Visible);
        bool strips = window.Pane.TabBar.Visibility == Visibility.Visible;
        Rect top = strips ? strip : Place(window, window.Pane.ResultsPane);
        Assert.True(top.Top is > -1 and < 12, "top " + top);
        Assert.True(content.ActualHeight - tiles.Bottom is > -1 and < 12, "panes " + tiles + " of " + content.ActualHeight);

        // The window is moved by the empty part of the icon rail, and of a strip where there is one.
        Rect rail = Place(window, Part(window, "IconRail"));
        Assert.Same(Part(window, "IconRail"), content.InputHitTest(new Point(rail.Left + rail.Width / 2, rail.Top + rail.Height * 0.3)));
        if (!strips) return;
        Rect tabs = Place(window, window.Pane.TabStripHost), button = Place(window, window.Pane.NewTabBtn);
        double grip = window.Pane.TabOverflowBtn.IsVisible ? 0 : button.Left - tabs.Right;
        if (grip <= 4) return;
        var hit = content.InputHitTest(new Point((tabs.Right + button.Left) / 2, strip.Top + strip.Height / 2)) as DependencyObject;
        while (hit != null && !ReferenceEquals(hit, window.Pane.TabBar)) hit = VisualTreeHelper.GetParent(hit);
        Assert.NotNull(hit);
    }

    private static KillerFamily.Controls.CardTile WindowCard(MainWindow window)
    {
        var groups = new List<List<KillerFamily.Controls.CardTile>> { new(), new(), new() };
        typeof(MainWindow).GetMethod("AddSystemMenuTiles", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
            .Invoke(window, [groups]);
        return groups.SelectMany(g => g).Single(t => t.Id == "compact");
    }

    private static void SetAway(MainWindow window, double part)
    {
        foreach (string name in new[] { "TitleAwayProperty", "FooterAwayProperty" })
            window.SetValue((DependencyProperty)typeof(MainWindow).GetField(name, System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic)!.GetValue(null), part);
        PaneTiling.Settle(window);
    }

    private static void Near(Rect before, Rect after)
        => Assert.True(Math.Abs(before.Top - after.Top) < 0.6 && Math.Abs(before.Bottom - after.Bottom) < 0.6
            && Math.Abs(before.Left - after.Left) < 0.6 && Math.Abs(before.Right - after.Right) < 0.6, "was " + before + ", now " + after);

    private static FrameworkElement Part(MainWindow window, string name) => (FrameworkElement)window.FindName(name);

    private static Rect Place(MainWindow window, FrameworkElement part)
        => part.TransformToAncestor((Visual)window.Content).TransformBounds(new Rect(part.RenderSize));
}
