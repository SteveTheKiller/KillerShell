using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class LauncherCenterWindowTests
{
    [Fact]
    public Task TheMenuOpensInTheMiddleOfTheScreenAndFindsEverything()
        => RuntimeComponentProcess.Run(nameof(LauncherCenterScenario), 240000);
}

/// <summary>The menu in the middle of the screen, over apps, windows and files the test made up. With KILLERSHELL_UI_EVIDENCE
/// set it is saved as pictures.</summary>
public static class LauncherCenterScenario
{
    private static readonly InstalledApp[] Apps =
    [
        new("a", "Notepad", @"C:\Windows\System32\notepad.exe"), new("b", "Paint", @"C:\Windows\System32\mspaint.exe"),
        new("c", "Character Map", @"C:\Windows\System32\charmap.exe"), new("d", "Command Prompt", @"C:\Windows\System32\cmd.exe"),
    ];
    private static readonly string[] Files = [@"C:\Contoso\Reports\Quarterly budget.txt", @"C:\Contoso\Notes about the paint.html", @"C:\Contoso\Plan.zip"];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var screen = DesktopNative.Screens().First(one => one.IsMain).Bounds;
        var settings = new Dictionary<string, string?>
        {
            [LauncherList.PinsSetting] = TaskPins.Save([.. Apps.Take(3).Select(app => new TaskApp(app.Id, app.Name, app.Target))]),
        };
        OpenWindow[] windows = [.. Apps.Concat(Apps).Take(7).Select(app => new OpenWindow(IntPtr.Zero, app.Name + " with a longer title", IntPtr.Zero, false, new TaskApp(app.Id, app.Name, app.Target)))];
        var launcher = new Launcher(new InstalledApps(Apps), key => settings.TryGetValue(key, out var value) ? value : null, (key, value) => settings[key] = value,
            new LauncherSources(() => windows, () => Files, typed => [.. Files.Where(file => file.IndexOf(typed, StringComparison.OrdinalIgnoreCase) >= 0)]));
        try
        {
            Assert.False(launcher.ToggleCenter(screen), "The menu left the taskbar without being asked to.");
            settings[KillerSearch.PlaceSetting] = KillerSearch.Center;

            foreach (var locale in new[] { Locale.EnUS, Locale.Ar, Locale.De })
            {
                LocaleManager.Apply(locale);
                Open(launcher, screen);
                var place = DesktopNative.BoundsOf(new WindowInteropHelper(launcher).Handle);
                Assert.InRange((place.Left + place.Right) / 2, (screen.Left + screen.Right) / 2 - 1, (screen.Left + screen.Right) / 2 + 1);
                Assert.InRange((place.Top + place.Bottom) / 2, (screen.Top + screen.Bottom) / 2 - 1, (screen.Top + screen.Bottom) / 2 + 1);
                Views.Save(Root(launcher), $"center-home-{locale}".ToLowerInvariant());
                Box(launcher).Text = "paint";
                Views.Pump(900);
                Views.Save(Root(launcher), $"center-found-{locale}".ToLowerInvariant());
                Box(launcher).Text = "";
                launcher.ToggleCenter(screen);
                Assert.False(launcher.IsUp);
            }
            LocaleManager.Apply(Locale.EnUS);

            Open(launcher, screen);
            var box = Box(launcher);
            var list = Inside<ListBox>(launcher).Single();
            Assert.True(box.IsKeyboardFocused, "The search box doesn't have the keyboard.");
            Assert.Equal((7, 3, 3), (Tiles(launcher, "LauncherWindow"), Tiles(launcher, "LauncherPin"), Tiles(launcher, "LauncherFile")));
            Assert.False(list.IsVisible);

            // Down reaches the tiles and Up comes back.
            Press(box, Key.Down);
            Assert.Equal("LauncherWindow", AutomationProperties.GetAutomationId((DependencyObject)Keyboard.FocusedElement));
            Press((UIElement)Keyboard.FocusedElement, Key.Up);
            Assert.True(box.IsKeyboardFocused);

            // Files come after the apps without moving what is chosen.
            box.Text = "paint";
            Assert.Equal("Paint", Chosen(list));
            Views.Pump(900);
            Assert.Equal("Paint", Chosen(list));
            Assert.Equal(["Files", "Notes about the paint.html"], Names(list).Skip(Names(list).Count - 2));

            // With nothing but files, the first one is what Enter opens.
            box.Text = "quarterly";
            Assert.Equal("Run...", Chosen(list));
            Views.Pump(900);
            Assert.Equal("Quarterly budget.txt", Chosen(list));

            // An answer that comes after the box has changed is dropped.
            box.Text = "plan";
            box.Text = "12*12";
            Views.Pump(900);
            Assert.Equal(["= 144"], Names(list));
            Views.Save(Root(launcher), "center-sum");
            Press(box, Key.Escape);
            Assert.Equal((true, false), (launcher.IsUp, list.IsVisible));

            // All apps, and Esc back out of it one step at a time.
            Inside<Button>(launcher).Single(button => AutomationProperties.GetAutomationId(button) == "LauncherAllApps")
                .RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            Views.Pump(300);
            Assert.Contains("Character Map", Names(list));
            Assert.True(list.IsVisible);
            Views.Save(Root(launcher), "center-all");
            Press(box, Key.Escape);
            Assert.Equal((true, false), (launcher.IsUp, list.IsVisible));
            Press(box, Key.Escape);
            Assert.False(launcher.IsUp);

            // A small screen still has whole tiles, and no heading is wider than its group.
            var small = new DesktopNative.Rect { Left = screen.Left, Top = screen.Top, Right = screen.Left + 1280, Bottom = screen.Top + 720 };
            foreach (var locale in new[] { Locale.De, Locale.EnUS })
            {
                LocaleManager.Apply(locale);
                Open(launcher, small);
                foreach (var tile in Inside<Button>(launcher).Where(button => AutomationProperties.GetAutomationId(button).StartsWith("LauncherW", StringComparison.Ordinal)))
                    Assert.True(tile.ActualWidth >= 96, $"A tile is only {tile.ActualWidth} wide on a small screen.");
                foreach (int percent in new[] { 100, 110, 125 }) SaveAt(Root(launcher), percent, $"center-small-{locale}-{percent}".ToLowerInvariant());
                launcher.ToggleCenter(small);
            }

            foreach (var theme in new[] { Theme.Light, Theme.SE98, Theme.TrashPolka })
            {
                ThemeManager.Apply(theme);
                Open(launcher, screen);
                Views.Save(Root(launcher), $"center-theme-{theme}".ToLowerInvariant());
                launcher.ToggleCenter(screen);
            }
        }
        finally { launcher.Leave(); }
    }

    private static void Open(Launcher launcher, DesktopNative.Rect screen)
    {
        Views.Pump(200);   // the window before it has the keyboard back
        Assert.True(launcher.ToggleCenter(screen));
        Assert.True(launcher.IsUp);
        Views.Pump(900);   // the recent files and the icons come in
        Assert.True(launcher.IsUp, "The menu closed by itself.");
    }

    /// <summary>As Windows draws it at that display scaling.</summary>
    private static void SaveAt(FrameworkElement content, int percent, string name)
    {
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is not { Length: > 0 } folder) return;
        var picture = new RenderTargetBitmap((int)Math.Ceiling(content.ActualWidth * percent / 100), (int)Math.Ceiling(content.ActualHeight * percent / 100),
            96 * percent / 100d, 96 * percent / 100d, PixelFormats.Pbgra32);
        picture.Render(content);
        var file = new PngBitmapEncoder();
        file.Frames.Add(BitmapFrame.Create(picture));
        using var stream = File.Create(Path.Combine(folder, name + ".png"));
        file.Save(stream);
    }

    private static int Tiles(Launcher launcher, string id) => Inside<Button>(launcher).Count(button => AutomationProperties.GetAutomationId(button) == id);

    private static void Press(UIElement on, Key key)
        => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static string? Chosen(ListBox list) => (list.SelectedItem as Launcher.Line)?.Name;

    private static List<string> Names(ListBox list) => [.. list.Items.Cast<Launcher.Line>().Select(line => line.Name)];

    private static TextBox Box(Launcher launcher) => Inside<TextBox>(launcher).Single(box => AutomationProperties.GetAutomationId(box) == "LauncherSearch");

    private static FrameworkElement Root(Launcher launcher) => (FrameworkElement)launcher.Content;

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
