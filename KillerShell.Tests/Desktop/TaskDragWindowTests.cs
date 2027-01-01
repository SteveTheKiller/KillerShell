using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The real mouse drags a button on the real taskbar, full, as a dock and upright, and a tab in the real window.
/// All of them move the same way. The same as TaskDragTests, with everything around the strip in it.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TaskDragWindowTests
{
    [Fact]
    public Task ButtonsAndTabsFollowTheMouseAndMakeRoom() => RuntimeComponentProcess.Run(nameof(TaskDragWindowScenario), 180000);
}

public static class TaskDragWindowScenario
{
    private sealed class Windows : IOpenWindows
    {
        IReadOnlyList<OpenWindow> IOpenWindows.Windows { get; } = [.. Enumerable.Range(1, 4).Select(i =>
            new OpenWindow(new IntPtr(i), "Window " + i, IntPtr.Zero, false, new TaskApp("app" + i, "App " + i, "")))];
        IReadOnlyList<OpenWindow> IOpenWindows.Recent => ((IOpenWindows)this).Windows;
        public IntPtr InFront => new(1);
        public event Action? Changed { add { } remove { } }
        public void Dispose() { }
    }

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        foreach (var shape in new[] { new BarShape(BarEdge.Bottom, 40), new BarShape(BarEdge.Bottom, 40) { Dock = true }, new BarShape(BarEdge.Left, 48) { Dock = true } })
            OnTheBar(screen, shape);
        InThePane(fixture);
    }

    private static void OnTheBar(DesktopNative.Screen screen, BarShape shape)
    {
        var open = new Windows();
        IReadOnlyList<string> order = [];
        BarWindow bar = null!;
        void Show() => bar.ShowWindows(open, everywhere: true, grouped: false, [], order);
        var launcher = new Launcher(new InstalledApps([]), _ => null, (_, _) => { });
        var status = new TrayStatus(new SoundState("Speakers", 40, false), new NetworkState(NetworkKind.Wireless, true, "Home network"), null);
        bar = new BarWindow(screen, shape, new WindowIcons(), status, launcher, (moved, beside, after) =>
        {
            order = TaskOrder.Move(order, TaskOrder.Apply(TaskGroups.Of(((IOpenWindows)open).Windows, false, []), order), moved.Key, beside.Key, after);
            Show();
        });
        bar.Show();
        try
        {
            Show();
            BarTrayScenario.Pump(400);
            var strip = Inside<TaskStrip>(bar).Single();
            var buttons = strip.Children.Cast<TaskButton>().ToList();
            Drag(bar, strip, buttons[0], buttons[1], shape.Upright, $"{shape.Edge}{(shape.Dock ? " dock" : "")}");
            Assert.Equal(new[] { 1, 0, 2, 3 }, strip.Children.Cast<TaskButton>().Select(button => buttons.IndexOf(button)));
        }
        finally
        {
            launcher.Leave();
            bar.Leave();
            BarTrayScenario.Pump(100);
        }
    }

    private static void InThePane(ShellWindowFixture fixture)
    {
        var window = fixture.Window;
        window.Width = 1300;
        window.Height = 760;
        window.Topmost = true;
        window.Opacity = 1;
        foreach (string name in new[] { "Music", "Photos", "Projects" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Title == name);
        }
        BarTrayScenario.Pump(600);
        var strip = window.Pane.TabStrip;
        var tabs = window.Pane.Tabs.ToList();
        FrameworkElement Face(int tab) => (FrameworkElement)strip.ItemContainerGenerator.ContainerFromItem(tabs[tab]);
        Drag(window, strip, () => Face(0), () => Face(1), upright: false, "tabs");
        Assert.Equal(new[] { 1, 0 }, window.Pane.Tabs.Take(2).Select(tab => tabs.IndexOf(tab)));
    }

    private static void Drag(Window window, FrameworkElement strip, FrameworkElement dragged, FrameworkElement passed, bool upright, string what)
        => Drag(window, strip, () => dragged, () => passed, upright, what);

    /// <summary>Takes hold of the first part, pulls it most of the way over the second, and lets go. A tab's container can
    /// be a new one after a move, so both are looked up each time.</summary>
    private static void Drag(Window window, FrameworkElement strip, Func<FrameworkElement> dragged, Func<FrameworkElement> passed, bool upright, string what)
    {
        double Along(Point at) => upright ? at.Y : at.X;
        double Seen(FrameworkElement part) => Along(part.TranslatePoint(new Point(), strip));
        double first = Seen(dragged()), second = Seen(passed()), length = second - first;
        var grip = new Point(dragged().ActualWidth / 2, dragged().ActualHeight / 2);
        var from = dragged().TranslatePoint(grip, strip);

        // Where the pointer has to go for the part to be this far along, on the screen's own pixels.
        void Mouse(double by)
        {
            var at = strip.PointToScreen(upright ? new Point(from.X, from.Y + by) : new Point(from.X + by, from.Y));
            Assert.True(SetCursorPos((int)Math.Round(at.X), (int)Math.Round(at.Y)));
            BarTrayScenario.Pump(30);
        }

        Mouse(0);
        Assert.Equal(new WindowInteropHelper(window).Handle, WindowFromPoint(Pointer()));
        mouse_event(0x0002, 0, 0, 0, UIntPtr.Zero);
        try
        {
            BarTrayScenario.Pump(30);
            for (int step = 1; step <= 4; step++)
            {
                Mouse(0.1 * step * length);
                // A press that hardly moves is still a click.
                // A busy PC can take longer than that to bring the mouse's message.
                if (0.1 * step * length > 10)
                    for (int wait = 0; wait < 20 && Math.Abs(first + 0.1 * step * length - Seen(dragged())) > 2; wait++) BarTrayScenario.Pump(30);
                if (0.1 * step * length > 10) Near(first + 0.1 * step * length, Seen(dragged()), what + ": the part after step " + step);
                Near(second, Seen(passed()), what + ": the other one before it is passed");
            }
            var way = new List<double>();
            void Look(object? sender, EventArgs e) => way.Add(Seen(passed()));
            CompositionTarget.Rendering += Look;
            Mouse(0.6 * length);
            BarTrayScenario.Pump(400);
            CompositionTarget.Rendering -= Look;
            Assert.True(way.Any(at => at > first + 0.05 * length && at < second - 0.05 * length), what + ": the other one jumps. " + string.Join(" ", way.Select(at => at.ToString("0"))));
            Near(first, Seen(passed()), what + ": the other one in its new place");
            Near(first + 0.6 * length, Seen(dragged()), what + ": the part over the other one's place");
        }
        finally { mouse_event(0x0004, 0, 0, 0, UIntPtr.Zero); }

        var home = new List<double>();
        void LookHome(object? sender, EventArgs e) => home.Add(Seen(dragged()));
        CompositionTarget.Rendering += LookHome;
        BarTrayScenario.Pump(400);
        CompositionTarget.Rendering -= LookHome;
        Assert.True(home.Any(at => at > first + 0.62 * length && at < second - 0.02 * length), what + ": the part jumps when it is let go. " + string.Join(" ", home.Select(at => at.ToString("0"))));
        Near(second, Seen(dragged()), what + ": the part in its place");
    }

    private static void Near(double expected, double seen, string what)
        => Assert.True(Math.Abs(expected - seen) <= 2, $"{what} is at {seen:0.0} instead of {expected:0.0}.");

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    private static Pixel Pointer() => GetCursorPos(out var at) ? at : default;

    [StructLayout(LayoutKind.Sequential)] private struct Pixel { public int X; public int Y; }
    [DllImport("user32.dll")] private static extern bool GetCursorPos(out Pixel at);
    [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(Pixel point);
    [DllImport("user32.dll")] private static extern bool SetCursorPos(int x, int y);
    [DllImport("user32.dll")] private static extern void mouse_event(uint flags, uint x, uint y, uint data, UIntPtr extra);
}
