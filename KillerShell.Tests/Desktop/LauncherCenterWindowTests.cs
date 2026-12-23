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

    [Fact]
    public Task TheMenuInTheMiddleFitsWhatIsInIt()
        => RuntimeComponentProcess.Run(nameof(LauncherFitScenario), 240000);

    [Fact]
    public Task TheOtherKillerAppsHaveAGroupOfTheirOwn()
        => RuntimeComponentProcess.Run(nameof(LauncherFamilyScenario), 120000);
}

/// <summary>The Killer apps that are installed, in the middle of the screen and beside the bar.</summary>
public static class LauncherFamilyScenario
{
    private static readonly string[] Names = ["Killendar", "KillerBench", "KillerMCP", "KillerNotes", "KillerPDF", "KillerScan", "KillerShot"];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var main = DesktopNative.Screens().First(one => one.IsMain);
        // For pictures with the right icons, put them in the evidence folder's icons folder, as KillerPDF.ico and so on.
        string icons = Path.Combine(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } evidence ? evidence : Path.GetTempPath(), "icons");
        InstalledApp App(string name) => new(name, name, File.Exists(Path.Combine(icons, name + ".ico")) ? Path.Combine(icons, name + ".ico") : Path.Combine(Environment.SystemDirectory, "notepad.exe"));
        foreach (int count in new[] { 0, 1, 4, 7 })
        {
            InstalledApp[] apps = [App("Notepad"), App("Paint"), App("KillerShell"), .. Names.Take(count).Select(App)];
            var settings = new Dictionary<string, string?>
            {
                [KillerSearch.PlaceSetting] = KillerSearch.Center,
                [LauncherList.PinsSetting] = TaskPins.Save([new TaskApp("Notepad", "Notepad", ""), new TaskApp("Paint", "Paint", "")]),
            };
            var center = new Launcher(new InstalledApps(apps), key => settings.TryGetValue(key, out var value) ? value : null, (key, value) => settings[key] = value, new LauncherSources(() => [], () => [], _ => []));
            try
            {
                LauncherCenterScenario.Open(center, main.Bounds);
                Views.Save(LauncherCenterScenario.Root(center), $"family-center-{count}");
                Check(center, count, across: Math.Max(1, count));
            }
            finally { center.Leave(); }
            LauncherScenario.Open(main, new BarShape(BarEdge.Bottom, 40), (_, beside) =>
            {
                Views.Pump(500);
                Views.Save(LauncherCenterScenario.Root(beside), $"family-bar-{count}");
                Check(beside, count, across: 3);
            }, apps);
        }
    }

    private static void Check(Launcher launcher, int count, int across)
    {
        var tiles = LauncherCenterScenario.Inside<Button>(launcher).Where(button => AutomationProperties.GetAutomationId(button) == "LauncherKiller").ToList();
        Assert.Equal(Names.Take(count), tiles.Select(AutomationProperties.GetName));
        Assert.Equal(count > 0, LauncherCenterScenario.Inside<TextBlock>(launcher).Any(text => text.Text == "Killer Tools"));
        Assert.Equal((count + across - 1) / across, tiles.Select(tile => tile.TranslatePoint(new Point(), launcher).Y).Distinct().Count());
        foreach (var name in tiles.SelectMany(LauncherCenterScenario.Inside<TextBlock>).Where(text => text.Text.Contains("Kill")))
        {
            var whole = new TextBlock { Text = name.Text, FontSize = name.FontSize, FontWeight = name.FontWeight, FontFamily = name.FontFamily };
            whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Assert.True(whole.DesiredSize.Width <= name.ActualWidth + 1, $"The name {name.Text} is cut off.");
        }
    }
}

/// <summary>The menu in the middle of the screen around few and many windows, pins and recent files: nothing in it stands
/// empty. With KILLERSHELL_UI_EVIDENCE set each is saved as a picture, before anything is checked.</summary>
public static class LauncherFitScenario
{
    private static readonly (string Name, string File)[] Programs =
    [
        ("Notepad", "notepad.exe"), ("Paint", "mspaint.exe"), ("Command Prompt", "cmd.exe"), ("Task Manager", "taskmgr.exe"),
        ("Remote Desktop Connection", "mstsc.exe"), ("Character Map", "charmap.exe"), ("System Information", "msinfo32.exe"), ("Event Viewer", "eventvwr.exe"),
        ("Disk Cleanup", "cleanmgr.exe"), ("Performance Monitor", "perfmon.exe"),
    ];
    private static readonly string[] Names = ["budget 2027.xlsx", "invoice 06.pdf", "setlist.txt", "deploy.ps1", "network plan.docx", "old invoices.zip", "router notes.txt", "site survey.pdf"];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        var main = DesktopNative.Screens().First(one => one.IsMain).Bounds;
        DesktopNative.Rect Sized(int wide, int high)
        {
            int left = (main.Left + main.Right - wide) / 2, top = (main.Top + main.Bottom - high) / 2;
            return new DesktopNative.Rect { Left = left, Top = top, Right = left + wide, Bottom = top + high };
        }
        InstalledApp[] apps = [.. Enumerable.Range(0, 30).Select(at => new InstalledApp("app" + at, Programs[at % 10].Name, Path.Combine(Environment.SystemDirectory, Programs[at % 10].File)))];
        int open = 0, recent = 0;
        var settings = new Dictionary<string, string?> { [KillerSearch.PlaceSetting] = KillerSearch.Center };
        var launcher = new Launcher(new InstalledApps(apps), key => settings.TryGetValue(key, out var value) ? value : null, (key, value) => settings[key] = value,
            new LauncherSources(() => [.. apps.Take(open).Select(app => new OpenWindow(IntPtr.Zero, app.Name, IntPtr.Zero, false, new TaskApp(app.Id, app.Name, app.Target)))],
                () => [.. Names.Take(recent).Select(name => @"C:\Contoso\" + name)], _ => []));
        var problems = new List<string>();
        void Show(DesktopNative.Rect screen, int windows, int pins, int files, string name)
        {
            (open, recent) = (windows, files);
            settings[LauncherList.PinsSetting] = TaskPins.Save([.. apps.Take(pins).Select(app => new TaskApp(app.Id, app.Name, app.Target))]);
            LauncherCenterScenario.Open(launcher, screen);   // the recent files of the case before are still in it for a moment
            Views.Save(LauncherCenterScenario.Root(launcher), "fit-" + name);
            problems.AddRange(Empty(launcher, windows, pins, files).Select(what => $"{name}: {what}"));
            var place = Place(launcher);
            if (Math.Abs(place.Left + place.Right - screen.Left - screen.Right) > 2 || Math.Abs(place.Top + place.Bottom - screen.Top - screen.Bottom) > 2)
                problems.Add($"{name}: it isn't in the middle of the screen.");
        }
        try
        {
            foreach (var (windows, pins, files) in new[]
            {
                (1, 10, 0), (1, 10, 8), (1, 3, 0), (1, 1, 0), (1, 0, 0), (1, 0, 8), (1, 30, 0), (1, 30, 8), (2, 12, 1), (4, 6, 6),
                (7, 10, 8), (12, 3, 0), (12, 3, 8), (20, 10, 8), (0, 6, 0), (0, 3, 8), (0, 0, 0),
            })
            {
                Show(main, windows, pins, files, $"w{windows}-p{pins}-f{files}");
                launcher.ToggleCenter(main);
            }
            foreach (var (wide, high) in new[] { (1280, 720), (2560, 1440) })
                foreach (var (windows, pins, files) in new[] { (1, 10, 0), (1, 3, 0), (4, 6, 6) })
                {
                    Show(Sized(wide, high), windows, pins, files, $"{wide}-w{windows}-p{pins}-f{files}");
                    launcher.ToggleCenter(main);
                }
            foreach (var locale in new[] { Locale.RuRU, Locale.Bn, Locale.JaJP, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                Show(main, 1, 10, 1, $"{locale}-w1-p10-f1".ToLowerInvariant());
                launcher.ToggleCenter(main);
            }
            LocaleManager.Apply(Locale.EnUS);

            // A short menu grows down for the list, under a search box that stays where it is, and shrinks back.
            Show(main, 1, 3, 0, "typing-home");
            var home = Place(launcher);
            LauncherCenterScenario.Box(launcher).Text = "e";
            Views.Pump(500);
            Views.Save(LauncherCenterScenario.Root(launcher), "fit-typing-list");
            var list = Place(launcher);
            if ((list.Left, list.Top, list.Right) != (home.Left, home.Top, home.Right)) problems.Add("The search box moved while something was typed.");
            if (LauncherCenterScenario.Inside<ListBox>(launcher).Single().ActualHeight < 250) problems.Add("The list has too little height to be of use.");
            LauncherCenterScenario.Box(launcher).Text = "";
            Views.Pump(500);
            if (Place(launcher) is var back && (back.Left, back.Top, back.Right, back.Bottom) != (home.Left, home.Top, home.Right, home.Bottom)) problems.Add("The menu didn't go back to the size of its tiles.");
        }
        finally { launcher.Leave(); }
        Assert.True(problems.Count == 0, string.Join(Environment.NewLine, problems));
    }

    /// <summary>What stands empty: a gap in the first row of tiles, or under the last one.</summary>
    private static IEnumerable<string> Empty(Launcher launcher, int windows, int pins, int files)
    {
        const double most = 24;
        var pane = LauncherCenterScenario.Inside<ScrollViewer>(launcher).Single(scroller => scroller.Content is StackPanel);
        Rect In(FrameworkElement part) => part.TransformToAncestor(pane).TransformBounds(new Rect(part.RenderSize));
        var tiles = LauncherCenterScenario.Inside<Button>(pane).Cast<FrameworkElement>().ToList();
        if (tiles.Count != windows + pins + files) yield return $"it shows {tiles.Count} tiles, not {windows + pins + files}.";
        string hint = MainWindow.LocStatic("Str_Launcher_PinHint");
        tiles.AddRange(LauncherCenterScenario.Inside<TextBlock>(pane).Where(text => text.Text == hint));
        var places = tiles.Select(In).ToList();
        double top = places.Min(place => place.Top), edge = 0;
        foreach (var place in places.Where(place => place.Top < top + 12).OrderBy(place => place.Left))
        {
            if (place.Left - edge > most) yield return $"{place.Left - edge:0} of {pane.ViewportWidth:0} are empty between {edge:0} and {place.Left:0}.";
            edge = Math.Max(edge, place.Right);
        }
        if (pane.ViewportWidth - edge > most) yield return $"{pane.ViewportWidth - edge:0} of {pane.ViewportWidth:0} are empty after {edge:0}.";
        double under = pane.ViewportHeight - places.Max(place => place.Bottom);
        if (under > most) yield return $"{under:0} of {pane.ViewportHeight:0} are empty under the last row.";
        if (places.Any(place => place.Width < 96)) yield return $"a tile is only {places.Min(place => place.Width):0} wide.";
        foreach (var heading in LauncherCenterScenario.Inside<TextBlock>(pane).Where(text => text.FontWeight == FontWeights.Bold))
        {
            var whole = new TextBlock { Text = heading.Text, FontSize = heading.FontSize, FontWeight = heading.FontWeight, FontFamily = heading.FontFamily };
            whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            if (whole.DesiredSize.Width > heading.ActualWidth + 1) yield return $"the heading {heading.Text} is cut off.";
        }
    }

    private static DesktopNative.Rect Place(Launcher launcher) => DesktopNative.BoundsOf(new WindowInteropHelper(launcher).Handle);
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

    internal static void Open(Launcher launcher, DesktopNative.Rect screen)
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

    internal static TextBox Box(Launcher launcher) => Inside<TextBox>(launcher).Single(box => AutomationProperties.GetAutomationId(box) == "LauncherSearch");

    internal static FrameworkElement Root(Launcher launcher) => (FrameworkElement)launcher.Content;

    internal static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }
}
