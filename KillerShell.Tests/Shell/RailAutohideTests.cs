using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// Autohide rail: a closed folder tree's icons leave the window and come back over the panes at that edge. The window is
// built and laid out, never shown, and a stand-in takes the place of the mouse.
public sealed class RailAutohideTests
{
    [Fact]
    public Task AClosedTreesRailLeavesAndComesBackWithoutMovingThePanes() => RuntimeComponentProcess.Run(nameof(RailAutohideScenario), 120000);

    /// <summary>The window with the rail away and with it out, for a look such as "Dark EnUS 100 Left".</summary>
    [EvidenceFact]
    public Task PicturesOfTheRail() => RuntimeComponentProcess.Run(nameof(RailAutohidePictureScenario), 120000);
}

/// <summary>The same with a real window and the real mouse, which is on the window's resize border at the very edge.</summary>
[Trait("Category", "Window")]
public sealed class RailAutohideMouseTests
{
    [Fact]
    public Task TheRealMouseBringsTheRailFromTheWindowsBorderToo() => RuntimeComponentProcess.Run(nameof(RailAutohideMouseScenario), 120000);
}

public static class RailAutohideMouseScenario
{
    [System.Runtime.InteropServices.DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);

    public static void Run()
    {
        var missed = new List<string>();
        foreach (string side in new[] { "Left", "Right" })
        {
            using var it = new RailWindow(new() { ["TreePanelOpen"] = "0", ["TreePanelSide"] = side, [MainWindow.RailAutohideSetting] = "1" }) { Last = side == "Right" };
            it.Window.Autohide.Pointer = it.RealPointer;
            (it.Window.WindowStartupLocation, it.Window.Topmost) = (WindowStartupLocation.Manual, true);
            (it.Window.Left, it.Window.Top, it.Window.Width, it.Window.Height) = (200, 100, 1000, 700);
            it.Window.Show();
            Views.Pump(1500);
            void Sweep(double from, double to)
            {
                for (int step = 0; step <= 20; step++)
                {
                    var at = it.Window.RootGrid.PointToScreen(new Point(from + (to - from) * step / 20, 350));
                    SetCursorPos((int)Math.Round(at.X), (int)Math.Round(at.Y));
                    Views.Pump(15);
                }
            }
            // On the right is the content's scroll bar, where only the outermost pixels call it.
            foreach (int off in side == "Left" ? new[] { 0, 1, 3, 5, 7 } : [0, 1, 2])
            {
                double edge = side == "Left" ? off : it.Width - 1 - off;
                Sweep(500, edge); Views.Pump(900);
                if (!it.Shown) missed.Add($"{side}: resting {off} from the edge didn't bring the rail");
                Sweep(edge, 500); Views.Pump(1300);
                if (it.Shown) missed.Add($"{side}: the rail stayed after the mouse left from {off}");
            }
            // It fades out before it is closed.
            bool closed = false;
            it.Window.Closed += (_, _) => closed = true;
            it.Window.Close();
            for (int waited = 0; !closed && waited < 5000; waited += 100) Views.Pump(100);
        }
        Assert.True(missed.Count == 0, string.Join(Environment.NewLine, missed));
    }
}

public static class RailAutohideScenario
{
    public static void Run()
    {
        foreach (string side in new[] { "Left", "Right" })
        {
            using var it = new RailWindow(new() { ["TreePanelOpen"] = "1", ["TreePanelSide"] = side });
            bool left = side == "Left";
            double Room() => left ? it.Panes.Left : it.Width - it.Panes.Right;

            // Off until somebody turns it on.
            it.Window.ToggleTreePanel(); it.Settle(900);
            Assert.True(it.Shown);
            Assert.Equal(32, Room(), 1);
            Rect usual = it.Panes;

            Assert.Null(it.Settings.TryGetValue(MainWindow.RailAutohideSetting, out var before) ? before : null);
            it.Pick("railautohide");
            Assert.Equal("1", it.Settings[MainWindow.RailAutohideSetting]);
            it.Settle(1200);
            Assert.False(it.Shown, "the rail is still there");
            // The panes have its room now, and the same gap to the window's edge as on the other side.
            Rect folded = it.Panes;
            Assert.Equal(4, Room(), 1);
            Assert.Equal(left ? it.Width - folded.Right : folded.Left, Room(), 1);

            it.Mouse = new Point(left ? 2 : it.Width - 2, 300); it.Settle(900);
            Assert.True(it.Shown, "resting at the edge didn't bring the rail");
            Assert.Equal(left ? 0 : it.Width - 32, it.Rail.Left, 1);
            Assert.Equal(32, it.Rail.Width, 1);
            Assert.Equal(folded, it.Panes);
            it.Mouse = null; it.Settle(1300);
            Assert.False(it.Shown, "the rail stayed after the mouse left");
            Assert.Equal(folded, it.Panes);

            // On its other side it stays away, and comes back the same way.
            it.Pick(left ? "treeright" : "treeleft"); it.Settle(1200);
            Assert.False(it.Shown);
            it.Pick(left ? "treeleft" : "treeright"); it.Settle(1200);
            Assert.Equal(folded, it.Panes);

            // In compact mode the rail stands in for the title bar, so it always stays.
            it.Window.SetCompactMode(true, animate: false); it.Settle(1200);
            Assert.True(it.Shown, "compact mode has no rail");
            Assert.Equal(32, Room(), 1);
            // There it moves the window, so its free part is no button.
            var free = new Point(16, 120);
            Assert.False(it.Window.FreeRail.Down(free));
            it.Window.SetCompactMode(false, animate: false); it.Settle(1200);
            Assert.False(it.Shown);
            Assert.Equal(folded, it.Panes);
            Assert.True(it.Window.FreeRail.Down(free), "the free part of the rail takes no click");
            it.Window.FreeRail.Up(free); it.Settle(900);
            Assert.True(Room() > 180, "the free part of the rail didn't open the tree");
            it.Window.FreeRail.Down(free); it.Window.FreeRail.Up(free); it.Window.FreeRail.Move(null); it.Settle(1500);
            Assert.Equal(folded, it.Panes);

            // 98SE's rail is narrower and its panes meet the frame.
            ThemeManager.Apply(Theme.SE98); it.Settle(1200);
            Assert.False(it.Shown);
            Assert.Equal(left ? it.Width - it.Panes.Right : it.Panes.Left, Room(), 1);
            it.Mouse = new Point(left ? 2 : it.Width - 2, 300); it.Settle(900);
            Assert.True(it.Shown, "98SE's rail doesn't come");
            Assert.Equal(28, it.Rail.Width, 1);
            it.Mouse = null;
            ThemeManager.Apply(Theme.Dark); it.Settle(1300);
            Assert.False(it.Shown);
            Assert.Equal(folded, it.Panes);

            // An open tree has its rail beside it, and closing it again takes the rail away.
            it.Window.ToggleTreePanel(); it.Settle(900);
            Assert.True(it.Shown);
            Assert.True(Room() > 180, "the tree has no room: " + Room());
            it.Window.ToggleTreePanel(); it.Settle(1500);
            Assert.False(it.Shown);
            Assert.Equal(folded, it.Panes);

            it.Pick("railautohide"); it.Settle(600);
            Assert.Equal("0", it.Settings[MainWindow.RailAutohideSetting]);
            Assert.True(it.Shown);
            Assert.Equal(usual, it.Panes);
        }

        // A window that opens with it on starts without the rail.
        using var fresh = new RailWindow(new() { ["TreePanelOpen"] = "0", [MainWindow.RailAutohideSetting] = "1" });
        fresh.Last = true;
        Assert.False(fresh.Shown);
    }
}

public static class RailAutohidePictureScenario
{
    public static void Run()
    {
        string look = Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS 100 Left";
        string[] parts = look.Split(' ');
        using var it = new RailWindow(new()
        {
            ["Theme"] = parts[0], ["TreePanelOpen"] = "0", ["TreePanelSide"] = parts[3], [MainWindow.RailAutohideSetting] = "1",
        }, parts[1]) { Last = true };
        it.Window.ApplyAppScale(double.Parse(parts[2]) / 100); it.Settle(600);
        string name = "-" + look.Replace(' ', '-').ToLowerInvariant();
        Views.Save(it.Content, "rail-away" + name);
        it.Mouse = new Point(parts[3] == "Left" ? 2 : it.Width - 2, 300); it.Settle(900);
        Views.Save(it.Content, "rail-out" + name);
        it.Window.ToggleRailAutohide(); it.Settle(600);
        Views.Save(it.Content, "rail-stays" + name);

        var card = it.Window.RailCard();
        card.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        card.Arrange(new Rect(card.DesiredSize));
        card.UpdateLayout();
        foreach (var root in MenuBarTabBlendScenario.Descendants<Grid>(card))
            if (root.Name == "MenuRoot") { root.BeginAnimation(UIElement.OpacityProperty, null); root.Opacity = 1; }
        Views.Save(card, "rail-card" + name);
    }
}

/// <summary>KillerShell's window, laid out at a fixed size and never shown.</summary>
internal sealed class RailWindow : IDisposable
{
    private static Application? _app;

    internal Dictionary<string, string> Settings { get; }
    internal MainWindow Window { get; }
    internal FrameworkElement Content => (FrameworkElement)Window.Content;
    internal Size Room = new(1000, 700);
    internal Point? Mouse;
    internal Func<(Point At, bool Pressed)?> RealPointer { get; }
    internal bool Last;
    internal double Width => Window.RootGrid.ActualWidth;   // inside the window's own edge line

    internal RailWindow(Dictionary<string, string> settings, string language = "EnUS")
    {
        if (_app == null) System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        _app ??= RuntimeComponentProcess.StartApplication();
        Settings = settings;
        ThemeManager.GetSetting = key => settings.TryGetValue(key, out var value) ? value : key switch
        {
            "HomeFolder" => Path.GetTempPath(),
            "EscQuit" => "quit",
            "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" or "ShowWhatsNew" => "0",
            _ => null,
        };
        ThemeManager.SetSetting = (key, value) => settings[key] = value;
        MainWindow.DemoMode = true;
        ThemeManager.Initialize();
        LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), language));
        ThemeManager.LoadDict(settings.TryGetValue("Theme", out var theme) ? (Theme)Enum.Parse(typeof(Theme), theme) : Theme.Dark, Accent.Blue);
        Window = new MainWindow();
        // The window fades in and gets its reading direction as it opens, which this one never does.
        Window.RootGrid.Opacity = 1;
        Window.FlowDirection = LayoutDirection.Current;
        RealPointer = Window.Autohide.Pointer;
        Window.Autohide.Pointer = () => Mouse is { } at ? (Window.RootGrid.TranslatePoint(at, Window.ScaleHost), false) : null;
        Window.Autohide.KeyboardInside = () => false;
        Settle(600);
    }

    internal Rect Panes => Place(Window.Pane.ResultsPane);
    internal Rect Rail => Place(Window.IconRail);

    internal bool Shown
    {
        get
        {
            for (DependencyObject? at = Window.IconRail; at != null && !ReferenceEquals(at, Content); at = VisualTreeHelper.GetParent(at))
                if (at is UIElement part && (part.Visibility != Visibility.Visible || part.Opacity <= 0)) return false;
            return true;
        }
    }

    private Rect Place(FrameworkElement part) => part.TransformToAncestor(Window.RootGrid).TransformBounds(new Rect(part.RenderSize));

    /// <summary>Clicks a tile of the rail's right-click card, which is built and never opened.</summary>
    internal void Pick(string tile) => Views.Click(Views.Tile(Window.RailCard(), tile));

    internal void Settle(int milliseconds)
    {
        for (int spent = 0; spent < milliseconds; spent += 100)
        {
            // Without a window behind it nothing else says that the mouse moved.
            Window.Autohide.Look();
            Views.Pump(100);
            Content.Measure(Room);
            Content.Arrange(new Rect(Room));
            Content.UpdateLayout();
        }
    }

    public void Dispose()
    {
        MainWindow.DemoMode = false;
        Window.Close();
        if (Last) _app?.Shutdown();
    }
}
