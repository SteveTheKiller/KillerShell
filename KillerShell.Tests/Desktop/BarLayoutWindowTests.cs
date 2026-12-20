using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class BarLayoutWindowTests
{
    [Fact]
    public Task ThePartsGoInTheChosenOrderAndADockGrowsWithItsApps()
        => RuntimeComponentProcess.Run(nameof(BarLayoutScenario), 360000);
}

/// <summary>
/// The real bar in other orders and as a dock, on every edge and in both reading directions, with windows the test made
/// up. With KILLERSHELL_UI_EVIDENCE set, each is saved as a picture.
/// </summary>
public static class BarLayoutScenario
{
    private const string Mirror = "Clock,Tray,Apps,Start", StartLast = "Apps,Tray,Clock,Start";

    private sealed class Windows(int count) : IOpenWindows
    {
        IReadOnlyList<OpenWindow> IOpenWindows.Windows { get; } = [.. Enumerable.Range(1, count).Select(i =>
            new OpenWindow(new IntPtr(i), "Window " + i, IntPtr.Zero, false, new TaskApp("app" + i, "App " + i, "")))];
        IReadOnlyList<OpenWindow> IOpenWindows.Recent => ((IOpenWindows)this).Windows;
        public IntPtr InFront => new(1);
        public event Action? Changed { add { } remove { } }
        public void Move(TaskGroup moved, TaskGroup beside, bool after) { }
        public void Dispose() { }
    }

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(s => s.IsMain);

        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                foreach (string order in new[] { BarShape.UsualOrder, Mirror, StartLast })
                    foreach (bool dock in new[] { false, true })
                        Open(screen, new BarShape(edge, 48) { Order = order, Dock = dock },
                            (bar, launcher) => Check(bar, launcher, screen, order, dock, $"layout-{edge}-{locale}-{(dock ? "dock" : "full")}-{order.Replace(",", "")}".ToLowerInvariant()));
            }

        LocaleManager.Apply(Locale.EnUS);
        Open(screen, new BarShape(BarEdge.Bottom, 40) { Dock = true }, (bar, _) => Grows(bar, screen));
        Open(screen, new BarShape(BarEdge.Bottom, 40) { Dock = true, ClockSeconds = true }, (bar, _) =>
        {
            // The clock's digits aren't all one width, and the dock doesn't move with them. A wider second may grow it once.
            Pump(11000);
            var now = Place(bar);
            Pump(5000);
            Assert.Equal((now.Left, now.Right), (Place(bar).Left, Place(bar).Right));
        });
        Open(screen, new BarShape(BarEdge.Bottom, 40, Hides: true) { Dock = true }, (bar, _) =>
        {
            Pump(2500);
            var away = Place(bar);
            Assert.Equal(screen.WorkArea.Bottom, away.Bottom);
            Assert.True(away.Height <= 4 * Scale(bar), $"The dock is put away and {away.Height} of it shows.");
        });
        // Changed while it is up, as from App Settings, and back.
        Open(screen, new BarShape(BarEdge.Bottom, 40), (bar, _) =>
        {
            var full = Place(bar);
            bar.Place(new BarShape(BarEdge.Bottom, 40) { Dock = true, Order = Mirror });
            Pump(250);
            Assert.True(Place(bar).Width < full.Width / 2, "The dock is still as wide as the screen.");
            bar.Place(new BarShape(BarEdge.Bottom, 40));
            Pump(250);
            Assert.Equal(full, Place(bar));
        });
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            Open(screen, new BarShape(BarEdge.Bottom, 40) { Dock = true }, (bar, _) => Save((FrameworkElement)bar.Content, $"layout-theme-{theme}".ToLowerInvariant()));
        }
    }

    private static void Check(BarWindow bar, Launcher launcher, DesktopNative.Screen screen, string order, bool dock, string name)
    {
        Show(bar, 3);
        var content = (FrameworkElement)bar.Content;
        Save(content, name);
        bool upright = content.ActualHeight > content.ActualWidth, mirrored = content.FlowDirection == FlowDirection.RightToLeft && !upright;
        var inBar = new Rect(content.RenderSize);

        // Everything is on the bar, whole, and in the order that was asked for.
        var parts = new Dictionary<string, FrameworkElement>
        {
            ["Start"] = BarTrayScenario.Find(bar, "BarMenu"), ["Clock"] = BarTrayScenario.Find(bar, "BarClock"),
            ["Tray"] = Inside<BarTray>(bar).Single(), ["Apps"] = Inside<TaskStrip>(bar).Single(),
        };
        var starts = new Dictionary<string, double>();
        foreach (var part in parts)
        {
            var place = part.Value.TransformToAncestor(content).TransformBounds(new Rect(part.Value.RenderSize));
            Assert.True(inBar.Contains(place), $"{name}: {part.Key} is at {place} in {inBar}.");
            starts[part.Key] = upright ? place.Top : place.Left;
        }
        Assert.Equal((name, order), (name, string.Join(",", starts.OrderBy(part => part.Value).Select(part => part.Key))));

        var at = Place(bar);
        double scale = Scale(bar);
        int gap = (int)Math.Round(4 * scale);
        var room = screen.WorkArea;   // read before the bar was up: what Windows' own taskbar leaves
        var edges = (at.Left - room.Left, at.Top - room.Top, room.Right - at.Right, room.Bottom - at.Bottom);
        if (dock)
        {
            int before = upright ? edges.Item2 : edges.Item1, after = upright ? edges.Item4 : edges.Item3;
            Assert.True(Math.Abs(before - after) <= 1 && before > gap, $"{name}: the dock has {before} before it and {after} after it.");
            Assert.Equal(gap, new[] { edges.Item1, edges.Item2, edges.Item3, edges.Item4 }.Min());
            // Every window's button is at its full length, with nothing left over past them.
            var strip = parts["Apps"];
            var buttons = Inside<TaskButton>(strip).ToList();
            double used = buttons.Sum(b => upright ? b.ActualHeight + b.Margin.Top + b.Margin.Bottom : b.ActualWidth + b.Margin.Left + b.Margin.Right);
            Assert.True(Math.Abs((upright ? strip.ActualHeight : strip.ActualWidth) - used) <= 2, $"{name}: the buttons take {used} of {strip.RenderSize}.");
        }
        else Assert.Equal((name, 0, 0), (name, upright ? edges.Item2 : edges.Item1, upright ? edges.Item4 : edges.Item3));

        // The menu and the clock's card open at their own buttons.
        Button start = (Button)parts["Start"], clock = (Button)parts["Clock"];
        start.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(250);
        Near(name + ": the menu", DesktopNative.BoundsOf(new WindowInteropHelper(launcher).Handle), start);
        start.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(100);

        clock.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(350);
        var card = PresentationSource.CurrentSources.OfType<PresentationSource>().Select(s => s.RootVisual).OfType<DependencyObject>()
            .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);
        var root = (FrameworkElement)card.Template.FindName("MenuRoot", card);
        Point one = root.PointToScreen(new Point()), two = root.PointToScreen(new Point(root.ActualWidth, root.ActualHeight));
        Near(name + ": the clock's card", new DesktopNative.Rect
        {
            Left = (int)Math.Min(one.X, two.X), Top = (int)one.Y, Right = (int)Math.Max(one.X, two.X), Bottom = (int)two.Y,
        }, clock);
        card.IsOpen = false;
        Pump(250);

        void Near(string what, DesktopNative.Rect opened, FrameworkElement button)
        {
            Assert.True(opened.Left >= screen.Bounds.Left && opened.Top >= screen.Bounds.Top && opened.Right <= screen.Bounds.Right && opened.Bottom <= screen.Bounds.Bottom, what + " leaves the screen.");
            Assert.True(opened.Right <= at.Left || opened.Left >= at.Right || opened.Bottom <= at.Top || opened.Top >= at.Bottom, what + " covers the bar.");
            var middle = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
            double along = upright ? middle.Y : middle.X;
            int from = upright ? opened.Top : opened.Left, to = upright ? opened.Bottom : opened.Right;
            Assert.True(along >= from && along <= to, $"{what} runs from {from} to {to}, and its button is at {along}.");
        }
    }

    private static void Grows(BarWindow bar, DesktopNative.Screen screen)
    {
        int Wide(int windows) { Show(bar, windows); return Place(bar).Width; }
        double scale = Scale(bar);
        int none = Wide(0), one = Wide(1), three = Wide(3);
        Save((FrameworkElement)bar.Content, "dock-three");
        Assert.True(Math.Abs(one - none - 190 * scale) <= 2 && Math.Abs(three - one - 380 * scale) <= 2, $"The dock is {none}, {one} and {three} wide.");
        int full = Wide(40);
        Pump(300);
        Save((FrameworkElement)bar.Content, "dock-full");
        Assert.Equal(screen.Bounds.Width - 2 * (int)Math.Round(4 * scale), full);
        Assert.True(Place(bar).Height > 60 * scale, "A full dock didn't grow a row.");
        Wide(1);
        Pump(300);
        Assert.True(Math.Abs(Place(bar).Width - one) <= 12 * scale, $"The dock was {one} wide and came back {Place(bar).Width}.");
        Assert.True(Place(bar).Height < 60 * scale, "The dock kept a row it doesn't need.");
    }

    private static void Show(BarWindow bar, int windows)
    {
        bar.ShowWindows(new Windows(windows), everywhere: true, grouped: false, [], []);
        Pump(150);
    }

    private static void Open(DesktopNative.Screen screen, BarShape shape, Action<BarWindow, Launcher> check)
    {
        var launcher = new Launcher(new InstalledApps([]), _ => null, (_, _) => { });
        var status = new TrayStatus(new SoundState("Speakers", 40, false), new NetworkState(NetworkKind.Wireless, true, "Home network"), null);
        var bar = new BarWindow(screen, shape, new WindowIcons(), status, launcher, (_, _, _) => { });
        bar.Show();
        try
        {
            bar.ShowTray(true);
            Pump(250);
            check(bar, launcher);
        }
        finally
        {
            launcher.Leave();
            bar.Leave();
            Pump(100);
        }
    }

    private static DesktopNative.Rect Place(BarWindow bar) => DesktopNative.BoundsOf(new WindowInteropHelper(bar).Handle);

    private static double Scale(BarWindow bar) => DesktopNative.ScaleOf(new WindowInteropHelper(bar).Handle);

    private static void Pump(int milliseconds) => BarTrayScenario.Pump(milliseconds);

    private static void Save(FrameworkElement part, string name) => BarTrayScenario.Save(part, name);

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }
}
