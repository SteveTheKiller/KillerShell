using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Runtime.Serialization;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The whole title bar grows with the app size, and at every size the bar, the page and the footer meet without
/// covering each other. The window is maximized with its tabs in the title bar, laid out and never shown.</summary>
public sealed class TitleBarGrowthTests
{
    [Fact]
    public Task TheTitleBarGrowsAsOnePieceAndNothingCoversItsNeighbor() => RuntimeComponentProcess.Run(nameof(TitleBarGrowthScenario), 600000);

    [Fact]
    public Task TheTabsReachTwoUnderTheTopOfTheTitleBar() => RuntimeComponentProcess.Run(nameof(TitleBarTabsReachScenario), 240000);

    [Fact]
    public Task TheTabsMakeUpTheirMindAtEveryWidth() => RuntimeComponentProcess.Run(nameof(TitleBarSettlesScenario), 240000);
}

public static class TitleBarGrowthScenario
{
    public static void Run()
    {
        var missed = new List<string>();
        using (var it = new StagedWindow(new Size(1600, 900)))
        {
            foreach (Theme theme in new[] { Theme.SE98, Theme.Dark, Theme.Light })
            {
                it.Use(theme);
                it.Zoom(100);
                var parts = new Dictionary<string, FrameworkElement>
                {
                    ["icon"] = it.Named("TitleIcon"),
                    ["name"] = it.Named(theme == Theme.SE98 ? "PlainTitle" : "LogoBar"),
                    ["search button"] = it.Named("SearchPanelBtn"),
                    ["close button"] = it.Named("CloseBtn"),
                };
                var at100 = parts.ToDictionary(part => part.Key, part => it.Place(part.Value));
                var below = new Dictionary<string, FrameworkElement>
                {
                    ["light"] = it.Named("StatusDot"),
                    ["version"] = ((KillerFamily.Controls.FooterCorner)it.Named("FooterCell")).VersionText,
                    ["copyright"] = ((KillerFamily.Controls.FooterCorner)it.Named("FooterCell")).Copyright,
                    ["grip"] = it.Named(theme == Theme.SE98 ? "ResizeGripLines" : "ResizeGripDots"),
                };
                var below100 = below.ToDictionary(part => part.Key, part => it.Place(part.Value));
                double shortest = 0;
                // Every step in 98SE, whose lines have to land on whole pixels.
                for (int level = 70; level <= 250; level += theme == Theme.SE98 ? 2 : 20)
                {
                    it.Zoom(level);
                    double scale = level / 100.0;
                    string when = $"{theme} {level}%";
                    Assert.True(it.Window.TabsInTitleBar, when);
                    foreach (var part in parts)
                    {
                        Rect now = it.Place(part.Value), was = at100[part.Key];
                        // 98SE's buttons are whole pixels, with whole ones around them, and its icon is the largest that leaves
                        // them, so it can be one unit larger. Text off 100% is laid out without hinting, which makes 98SE's narrower.
                        double off = part.Key == "name" ? 1 + 0.1 * was.Width * scale : theme != Theme.SE98 ? 1 : part.Key == "icon" ? 1 + scale : 2;
                        if (Math.Abs(now.Width - was.Width * scale) > off || Math.Abs(now.Height - was.Height * scale) > (part.Key == "name" ? 1 + 0.05 * was.Height * scale : off))
                            missed.Add($"{when}: the {part.Key} is {now.Width:0.##} x {now.Height:0.##}, want {was.Width * scale:0.##} x {was.Height * scale:0.##}");
                    }

                    Rect bar = it.Place(it.Named("TitleBarGrid")), page = it.Place(it.Window.Pane.ResultsPane), footer = it.Place(it.Named("FooterBar"));
                    if (Math.Abs(bar.Height - Math.Round(bar.Height)) > 0.01) missed.Add($"{when}: the bar is {bar.Height:0.##} tall, not whole pixels");
                    if (bar.Height < shortest) missed.Add($"{when}: the bar is {bar.Height:0.##} tall, lower than a step before ({shortest:0.##})");
                    shortest = bar.Height;
                    Rect strip = it.Place(it.Window.Pane.TabBar);
                    if (strip.Top < bar.Top - 0.01) missed.Add($"{when}: the tabs start {bar.Top - strip.Top:0.##} over the bar");
                    foreach (string name in new[] { "icon", "close button" })
                        if (theme == Theme.SE98 && it.Place(parts[name]).Bottom > page.Top + 0.51) missed.Add($"{when}: the page covers {it.Place(parts[name]).Bottom - page.Top:0.##} of the {name}");
                    if (page.Bottom > footer.Top + 0.01) missed.Add($"{when}: the page covers {page.Bottom - footer.Top:0.##} of the footer");
                    if (page.Bottom < footer.Top - 1) missed.Add($"{when}: the page ends {footer.Top - page.Bottom:0.##} over the footer");
                    if (Math.Abs(footer.Height - Math.Round(24 * scale)) > 0.01) missed.Add($"{when}: the footer is {footer.Height:0.##} tall, want {Math.Round(24 * scale)}");
                    foreach (var part in below)
                    {
                        Rect now = it.Place(part.Value), was = below100[part.Key];
                        if (Math.Abs(now.Height - was.Height * scale) > 1.6) missed.Add($"{when}: the footer's {part.Key} is {now.Height:0.##} tall, want {was.Height * scale:0.##}");
                        if (now.Top < footer.Top - 0.01 || now.Bottom > footer.Bottom + 0.01) missed.Add($"{when}: the footer's {part.Key} sticks out of it");
                    }
                    if (theme == Theme.SE98)
                    {
                        // The buttons fill the blue above the page, which starts 26 units down, with 2 over and under them.
                        double blue = Math.Ceiling(26 * scale - 0.01), edge = Math.Floor(2 * scale + 0.5);
                        foreach (var button in new[] { it.Named("MinimizeBtn"), it.Named("MaximizeBtn"), it.Named("CloseBtn"), it.Named("SearchPanelBtn"), it.Window.Pane.NewTabBtn })
                        {
                            Rect at = it.Place(button), want = new(at.X, bar.Top + edge, blue - edge, blue - 2 * edge);
                            if (Math.Abs(at.Top - want.Top) > 0.05 || Math.Abs(at.Height - want.Height) > 0.05 || Math.Abs(at.Width - want.Width) > 0.05)
                                missed.Add($"{when}: {button.Name} is {at.Width:0.##} x {at.Height:0.##} at {at.Top:0.##}, want {want.Width} x {want.Height} at {want.Top:0.##}");
                        }
                    }
                    if (Plus(it, 11 * scale) is { } wrong) missed.Add($"{when}: the plus {wrong}");
                }
            }
        }
        Assert.True(missed.Count == 0, missed.Count + " faults" + Environment.NewLine + string.Join(Environment.NewLine, missed));
    }

    /// <summary>98SE's icon, name and buttons are smaller without tabs beside them, which leaves the tabs more room. They still
    /// have to make up their mind at every width. Where they can't, the layout never ends and the window freezes.</summary>
    public static void Settles()
    {
        using var it = new StagedWindow(new Size(1600, 900));
        it.Use(Theme.SE98);
        foreach (int zoom in new[] { 100, 150 })
        {
            it.Resize(new Size(300 * zoom / 100, 700));
            it.Zoom(zoom);
            var states = new List<bool>();
            for (int width = 400 * zoom / 100; width <= 480 * zoom / 100; width += 2)
            {
                it.Resize(new Size(width, 700));
                bool up = it.Window.TabsInTitleBar;
                states.Add(up);
                it.Settle();
                Assert.True(up == it.Window.TabsInTitleBar, $"{width} at {zoom}%: the tabs jump in and out of the title bar");
            }
            Assert.Contains(true, states);
            Assert.Contains(false, states);
        }
    }

    /// <summary>What is wrong with the drawn plus, or nothing: both strokes run through the middle, from end to end.</summary>
    private static string? Plus(StagedWindow it, double size)
    {
        var button = it.Window.Pane.NewTabBtn;
        Rect place = it.Place(button);
        var ink = ((SolidColorBrush)button.Foreground).Color;
        var picture = it.Picture();
        // Inside 98SE's two edge lines, which have the plus's color.
        int left = (int)Math.Round(place.Left) + 2, top = (int)Math.Round(place.Top) + 2;
        var spot = new Int32Rect(left, top, (int)Math.Round(place.Right) - 2 - left, (int)Math.Round(place.Bottom) - 2 - top);
        var pixels = new byte[spot.Width * spot.Height * 4];
        picture.CopyPixels(spot, pixels, spot.Width * 4, 0);
        bool Ink(int x, int y)
        {
            int at = (y * spot.Width + x) * 4;
            return Math.Abs(pixels[at] - ink.B) + Math.Abs(pixels[at + 1] - ink.G) + Math.Abs(pixels[at + 2] - ink.R) < 12;
        }
        int across = Enumerable.Range(0, spot.Height).Max(y => Enumerable.Range(0, spot.Width).Count(x => Ink(x, y)));
        int down = Enumerable.Range(0, spot.Width).Max(x => Enumerable.Range(0, spot.Height).Count(y => Ink(x, y)));
        // Two arms and a stroke, all in whole pixels, so it can be up to two pixels smaller than its room.
        return Math.Abs(across - size) <= 2 && across == down ? null : $"is {across} wide and {down} tall, want {size:0.##}";
    }
}

/// <summary>A tab in the title bar is 2 shorter than the bar, and its name stands 2 higher than in a row of its own, on the
/// app name's line. 98SE has its own heights. A contrast theme going on or off sizes the bar again.</summary>
public static class TitleBarTabsReachScenario
{
    public static void Run()
    {
        using var it = new StagedWindow(new Size(1600, 900));
        foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
        {
            it.Use(theme);
            it.Window.WindowState = WindowState.Normal;
            it.Resize(new Size(1590, 900));
            for (int i = 0; i < 5; i++) it.Settle();
            Assert.False(it.Window.TabsInTitleBar);
            double height = it.Place(it.Window.Pane.TabBar).Height, low = Low(it);

            it.Window.WindowState = WindowState.Maximized;
            it.Resize(new Size(1600, 900));
            for (int i = 0; i < 5; i++) it.Settle();
            Assert.True(it.Window.TabsInTitleBar);
            bool classic = theme == Theme.SE98;
            Rect bar = it.Place(it.Named("TitleBarGrid")), strip = it.Place(it.Window.Pane.TabBar);
            Assert.Equal(height, strip.Height, 1);
            Assert.Equal(low + (classic ? 0 : 4), Low(it), 1);
            if (classic) continue;
            Assert.Equal(34, bar.Height, 1);
            Assert.Equal(2, strip.Top - bar.Top, 1);
            foreach (int zoom in new[] { 70, 150, 200 })   // as long as more than the open tab fits
            {
                it.Zoom(zoom);
                for (int i = 0; i < 4; i++) it.Settle();
                double over = it.Place(it.Window.Pane.TabBar).Top - it.Place(it.Named("TitleBarGrid")).Top;
                Assert.True(Math.Abs(over - 2 * zoom / 100.0) <= 0.6, $"{theme} {zoom}%: {over:0.##} over the tabs");
            }
            it.Zoom(100);
        }

        it.Use(Theme.Dark);
        var parts = (FrameworkElement)it.Window.CaptionPanel.Parent;
        Thickness room = parts.Margin;
        parts.Margin = new Thickness(0);
        KillerFamily.Accessibility.HighContrastResources.RefreshSystemColors();
        for (int i = 0; i < 3; i++) it.Settle();
        Assert.Equal(room, parts.Margin);
    }

    /// <summary>How much more room a tab's name has under it than over it.</summary>
    private static double Low(StagedWindow it)
    {
        Rect strip = it.Place(it.Window.Pane.TabBar);
        Rect name = it.Place(MenuBarTabBlendScenario.Descendants<TextBlock>(it.Window.Pane.TabStrip).Last(text => text.Name == "tabLbl"));
        return strip.Bottom - name.Bottom - (name.Top - strip.Top);
    }
}

public static class TitleBarSettlesScenario
{
    public static void Run() => TitleBarGrowthScenario.Settles();
}

/// <summary>The main window, maximized, with three folder tabs and its content told that it is on show, so the tabs go up
/// into the title bar. There is no native window.</summary>
internal sealed class StagedWindow : IDisposable
{
    private const BindingFlags All = BindingFlags.Instance | BindingFlags.Static | BindingFlags.NonPublic | BindingFlags.Public;
    private readonly RailWindow _it;
    private readonly Stage _stage = new();

    internal StagedWindow(Size room)
    {
        SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
        _it = new RailWindow([]) { Room = room, Last = true };
        Window.WindowState = WindowState.Maximized;
        var tabs = Window.Pane.Tabs;
        var blank = tabs.ToList();
        object first = Call("AddDemoBrowseTab", @"C:\Users\Demo\Documents", "Documents")!;
        Call("AddDemoBrowseTab", @"C:\Users\Demo\Pictures", "Pictures");
        Call("AddDemoBrowseTab", @"C:\Users\Demo\code", "code");
        foreach (var old in blank) tabs.Remove(old);
        Call("UpdateTabBar");
        Call("ActivateTab", first);
        Call("OnStateChanged", EventArgs.Empty);
        _stage.RootVisual = _it.Content;
        _it.Settle(1000);
    }

    internal MainWindow Window => _it.Window;
    internal FrameworkElement Named(string name) => (FrameworkElement)Window.FindName(name);
    internal Rect Place(FrameworkElement part) => part.TransformToAncestor(_it.Content).TransformBounds(new Rect(part.RenderSize));

    internal void Use(Theme theme)
    {
        ThemeManager.Apply(theme);
        _it.Settle(500);
    }

    internal void Zoom(int percent)
    {
        Window.ApplyAppScale(percent / 100.0);
        _it.Settle(200);
    }

    internal void Resize(Size room)
    {
        _it.Room = room;
        Settle();
    }

    internal void Settle() => _it.Settle(100);

    internal BitmapSource Picture()
    {
        var picture = new RenderTargetBitmap((int)_it.Room.Width, (int)_it.Room.Height, 96, 96, PixelFormats.Pbgra32);
        picture.Render(_it.Content);
        return picture;
    }

    public void Dispose() => _it.Dispose();

    private object? Call(string name, params object[] values)
    {
        var method = typeof(MainWindow).GetMethods(All).Where(m => m.Name == name && m.GetParameters().Length >= values.Length)
            .OrderBy(m => m.GetParameters().Length).First();
        return method.Invoke(Window, [.. values, .. method.GetParameters().Skip(values.Length).Select(p => p.DefaultValue!)]);
    }

    /// <summary>Tells WPF that its root is on show, at 100% Windows scaling.</summary>
    private sealed class Stage : PresentationSource
    {
        private readonly CompositionTarget _target = Target();
        private Visual? _root;

        public override bool IsDisposed => false;
        protected override CompositionTarget GetCompositionTargetCore() => _target;
        public override Visual RootVisual
        {
            get => _root!;
            set
            {
                AddSource();
                var old = _root;
                _root = value;
                RootChanged(old, value);
            }
        }

        // Its constructor asks for a native window.
        private static CompositionTarget Target()
        {
            var target = (CompositionTarget)FormatterServices.GetUninitializedObject(typeof(HwndTarget));
            GC.SuppressFinalize(target);
            foreach (var field in typeof(HwndTarget).GetFields(All))
            {
                if (field.FieldType.Name == "DpiScale2") field.SetValue(target, Activator.CreateInstance(field.FieldType, All, null, [1.0, 1.0], null));
                else if (field.FieldType == typeof(DpiScale)) field.SetValue(target, new DpiScale(1, 1));
            }
            return target;
        }
    }
}
