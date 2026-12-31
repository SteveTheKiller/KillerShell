using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SwitcherWindowTests
{
    [Fact]
    public Task AltTabAndWinTabSwitchBetweenWindowsInBothLooks()
        => RuntimeComponentProcess.Run(nameof(SwitcherScenario), 240000);
}

/// <summary>The window switcher over windows the test opens itself, with the keys told to it instead of pressed. With
/// KILLERSHELL_UI_EVIDENCE set it is saved as pictures, the grid's live ones aside, which Windows draws.</summary>
public static class SwitcherScenario
{
    private sealed class Opened : IOpenWindows
    {
        public IReadOnlyList<OpenWindow> Windows { get; set; } = [];
        public IReadOnlyList<OpenWindow> Recent => Windows;
        public IntPtr InFront { get; set; }
        public event Action? Changed;
        public void Dispose() { }
        internal void Tell() => Changed?.Invoke();
    }

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        LocaleManager.Apply(Locale.EnUS);
        var screen = DesktopNative.Screens().First(one => one.IsMain).Bounds;
        (string Name, int Width, int Height, Color Color)[] looks =
        [
            ("Notepad", 900, 600, Colors.SteelBlue), ("Budget for the spring tour with a long title that has to end somewhere", 700, 700, Colors.DarkSeaGreen), ("Paint", 1000, 500, Colors.IndianRed),
            ("Mail", 600, 800, Colors.Goldenrod), ("Music", 800, 600, Colors.MediumPurple), ("Terminal", 900, 500, Colors.DimGray), ("Photos", 900, 650, Colors.Teal),
        ];
        var real = looks.Select(look =>
        {
            var window = new Window
            {
                Title = look.Name, Width = look.Width, Height = look.Height, ShowInTaskbar = false, Background = new SolidColorBrush(look.Color),
                Content = new TextBlock { Text = look.Name, FontSize = 60, TextWrapping = TextWrapping.Wrap, Foreground = Brushes.White, Margin = new Thickness(40) },
            };
            // Drawn by WPF itself, since a hidden desktop has nothing to show from the graphics card.
            HwndSource.FromHwnd(new WindowInteropHelper(window).EnsureHandle())!.CompositionTarget.RenderMode = RenderMode.SoftwareOnly;
            window.Show();
            return window;
        }).ToList();
        OpenWindow[] all = [.. real.Select(window => new OpenWindow(new WindowInteropHelper(window).Handle, window.Title, IntPtr.Zero, false, new TaskApp("", window.Title, "")))];
        Views.Pump(500);

        bool alt = true;
        var settings = new Dictionary<string, string?> { [SwitchKeys.AltTabSetting] = Switcher.Flow, [SwitchKeys.WinTabSetting] = Switcher.InGrid };
        var opened = new Opened { Windows = all, InFront = all[0].Handle };
        using var icons = new WindowIcons();
        var switcher = new Switcher(opened, icons, key => settings.TryGetValue(key, out var value) ? value : null, () => alt);
        var flow = Inside<AlbumFlow>((DependencyObject)switcher.Content).Single();
        var handle = new WindowInteropHelper(switcher).Handle;
        try
        {
            // A quick Alt+Tab goes to the window before this one, and back, without showing anything.
            switcher.Press(KeyAnswer.Next);
            Assert.Equal((true, all[1].Handle, false), (switcher.IsUp, switcher.Chosen, switcher.IsVisible));
            switcher.Press(KeyAnswer.LetGo);
            Assert.False(switcher.IsUp);
            Views.Pump(400);
            Assert.False(switcher.IsVisible, "A quick Alt+Tab showed the windows.");
            switcher.Press(KeyAnswer.Back);
            Assert.Equal(all[6].Handle, switcher.Chosen);
            switcher.Press(KeyAnswer.Cancel);
            opened.InFront = IntPtr.Zero;   // from the desktop, the last used window is the one to go to
            switcher.Press(KeyAnswer.Next);
            Assert.Equal(all[0].Handle, switcher.Chosen);
            switcher.Press(KeyAnswer.Cancel);
            opened.InFront = all[0].Handle;

            // Held, they show, and never take the keyboard.
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                switcher.Press(KeyAnswer.Next);
                Views.Pump(1500);
                Assert.Equal((true, true, 7), (switcher.IsUp, flow.IsVisible, flow.Count));
                Assert.False(switcher.IsActive, "Alt+Tab took the keyboard.");
                InTheMiddle(handle, screen);
                Assert.Equal(1, flow.At(new Point(flow.ActualWidth / 2, flow.ActualHeight / 3)));
                Views.Save((FrameworkElement)switcher.Content, $"switch-flow-{locale}".ToLowerInvariant());
                // The next one stands on the side the language reads toward, and the arrows follow the screen.
                Assert.Equal(locale == Locale.Ar ? 0 : 2, flow.At(new Point(flow.ActualWidth * 0.8, flow.ActualHeight / 3)));
                switcher.Press(KeyAnswer.Right);
                Assert.Equal(all[locale == Locale.Ar ? 0 : 2].Handle, switcher.Chosen);
                switcher.Press(KeyAnswer.Cancel);
                Assert.False(switcher.IsUp);
            }
            LocaleManager.Apply(Locale.EnUS);

            switcher.Press(KeyAnswer.Next);
            foreach (int _ in Enumerable.Range(0, 3)) switcher.Press(KeyAnswer.Next);
            Views.Pump(1500);
            Assert.Equal(4, flow.At(new Point(flow.ActualWidth / 2, flow.ActualHeight / 3)));
            Views.Save((FrameworkElement)switcher.Content, "switch-flow-middle");

            // An Alt that came up where nobody heard it doesn't leave them up.
            alt = false;
            Views.Pump(400);
            Assert.False(switcher.IsUp, "The windows stayed up after Alt came up unheard.");

            // Win+Tab leaves them open with the keyboard in them.
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                switcher.Press(KeyAnswer.Tasks);
                Views.Pump(900);
                Assert.Equal((true, false, 7), (switcher.IsUp, flow.IsVisible, Inside<Button>((DependencyObject)switcher.Content).Count()));
                InTheMiddle(handle, screen);
                Views.Save((FrameworkElement)switcher.Content, $"switch-grid-{locale}".ToLowerInvariant());
                Press(switcher, Key.Tab);
                Assert.Equal(all[2].Handle, switcher.Chosen);
                Press(switcher, Key.Escape);
                Assert.False(switcher.IsUp);
                Views.Pump(200);
            }
            LocaleManager.Apply(Locale.EnUS);

            // Alt+Tab over them and then Escape, or an Alt nobody heard come up, gives the keyboard back. Whatever is
            // typed next has nothing to switch to.
            foreach (bool unheard in new[] { false, true })
            {
                switcher.Press(KeyAnswer.Tasks);
                Views.Pump(400);
                alt = true;
                switcher.Press(KeyAnswer.Next);
                if (unheard) { alt = false; Views.Pump(400); }
                else switcher.Press(KeyAnswer.Cancel);
                Assert.False(switcher.IsUp);
                Assert.NotEqual(handle, DesktopNative.GetForegroundWindow());
                Press(switcher, Key.Enter);
                Press(switcher, Key.Space);
                Views.Pump(200);
            }
            alt = false;

            // A window that closes leaves, and the same one stays chosen.
            switcher.Press(KeyAnswer.Tasks);
            switcher.Press(KeyAnswer.Tasks);
            Views.Pump(300);
            opened.Windows = [.. all.Where((_, i) => i != 1)];
            opened.Tell();
            Assert.Equal((all[2].Handle, 6), (switcher.Chosen, Inside<Button>((DependencyObject)switcher.Content).Count()));
            opened.Windows = [];
            opened.Tell();
            Assert.False(switcher.IsUp);
            switcher.Press(KeyAnswer.Tasks);
            Assert.False(switcher.IsUp, "Nothing to switch between, and it opened.");

            // One window, two, and more than the screen has room for.
            Views.Pump(200);
            foreach (int count in new[] { 1, 2, 400 })
                foreach (string look in new[] { Switcher.InGrid, Switcher.Flow })
                {
                    settings[SwitchKeys.WinTabSetting] = look;
                    opened.Windows = count <= 2 ? [.. all.Take(count)]
                        : [.. Enumerable.Range(0, count).Select(i => new OpenWindow(new IntPtr(0x7FFF0000 + i), "Window " + i, IntPtr.Zero, false, new TaskApp("", "Window", "")))];
                    switcher.Press(KeyAnswer.Tasks);
                    Views.Pump(900);
                    Assert.True(switcher.IsUp);
                    InTheMiddle(handle, screen);
                    Views.Save((FrameworkElement)switcher.Content, $"switch-{look}-{count}".ToLowerInvariant());
                    if (count > 2)
                    {
                        switcher.Press(KeyAnswer.Back);
                        switcher.Press(KeyAnswer.Back);
                        Assert.Equal(opened.Windows[count - 1].Handle, switcher.Chosen);
                        if (look == Switcher.InGrid) Assert.Equal((1, 0), Picked(switcher));
                    }
                    Press(switcher, Key.Escape);
                    Views.Pump(200);
                }

            opened.Windows = all;
            foreach (var theme in new[] { Theme.Light, Theme.SE98, Theme.TrashPolka })
            {
                ThemeManager.Apply(theme);
                foreach (string look in new[] { Switcher.InGrid, Switcher.Flow })
                {
                    settings[SwitchKeys.WinTabSetting] = look;
                    switcher.Press(KeyAnswer.Tasks);
                    Views.Pump(900);
                    Views.Save((FrameworkElement)switcher.Content, $"switch-{look}-{theme}".ToLowerInvariant());
                    if (look == Switcher.InGrid) Assert.Equal((1, theme == Theme.SE98 ? 1 : 0), Picked(switcher));
                    Press(switcher, Key.Escape);
                    Views.Pump(200);
                }
            }
        }
        finally
        {
            switcher.Leave();
            foreach (var window in real) window.Close();
        }
    }

    /// <summary>How many windows in the grid are marked as the picked one, and how many have the frame that 98SE adds.</summary>
    private static (int Marked, int Framed) Picked(Switcher switcher)
    {
        var grid = (DependencyObject)switcher.Content;
        return (Inside<Button>(grid).Count(button => OpenSign.GetLook(button) == OpenSign.On),
            Inside<Border>(grid).Count(border => border.BorderThickness.Left == 2 && border.IsVisible));
    }

    private static void InTheMiddle(IntPtr window, DesktopNative.Rect screen)
    {
        var place = DesktopNative.BoundsOf(window);
        Assert.True(place.Width > 0 && place.Width <= screen.Width && place.Height <= screen.Height, $"{place.Width} by {place.Height} doesn't fit the screen.");
        Assert.InRange((place.Left + place.Right) / 2, (screen.Left + screen.Right) / 2 - 1, (screen.Left + screen.Right) / 2 + 1);
        Assert.InRange((place.Top + place.Bottom) / 2, (screen.Top + screen.Bottom) / 2 - 1, (screen.Top + screen.Bottom) / 2 + 1);
    }

    private static void Press(UIElement on, Key key)
        => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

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
