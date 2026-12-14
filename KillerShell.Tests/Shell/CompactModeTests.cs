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
