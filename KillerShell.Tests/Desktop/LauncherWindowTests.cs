using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class LauncherWindowTests
{
    [Fact]
    public Task TheMenuOpensBesideTheBarAndRunsFromTheKeyboard()
        => RuntimeComponentProcess.Run(nameof(LauncherScenario), 360000);

    [Fact]
    public Task OnAnUprightBarTheMenuComesFromTheBarInEitherReadingDirection()
        => RuntimeComponentProcess.Run(nameof(LauncherSlideScenario), 60000);
}

public static class LauncherSlideScenario
{
    public static void Run() => LauncherScenario.CheckSlides();
}

/// <summary>
/// The real KillerShell menu opened from a real bar, over apps the test made up. Nothing it starts exists, so nothing
/// opens. With KILLERSHELL_UI_EVIDENCE set, the menu is saved as pictures.
/// </summary>
public static class LauncherScenario
{
    private const string System32 = "{1AC14E77-02E7-4E5D-B744-2EB1AE5198B7}";
    private static readonly InstalledApp Gone = new("KillerShell.Tests.NotThere", "Zebra Finder", "");
    private static readonly InstalledApp[] Apps =
    [
        new(System32 + @"\notepad.exe", "Notepad", @"C:\Windows\System32\notepad.exe"),
        new(System32 + @"\cmd.exe", "Command Prompt", @"C:\Windows\System32\cmd.exe"),
        new(System32 + @"\mspaint.exe", "Paint", @"C:\Windows\System32\mspaint.exe"),
        new(System32 + @"\charmap.exe", "Character Map", @"C:\Windows\System32\charmap.exe"),
        new(System32 + @"\cleanmgr.exe", "Disk Cleanup", @"C:\Windows\System32\cleanmgr.exe"),
        new(System32 + @"\msinfo32.exe", "System Information", @"C:\Windows\System32\msinfo32.exe"),
        new(System32 + @"\taskmgr.exe", "Task Manager", @"C:\Windows\System32\taskmgr.exe"),
        new("Microsoft.WindowsCalculator_8wekyb3d8bbwe!App", "Calculator", ""),
        new("windows.immersivecontrolpanel_cw5n1h2txyewy!microsoft.windows.immersivecontrolpanel", "Settings", ""),
        new(@"C:\Contoso\manual.html", "Contoso Ultimate Workstation Administration Console Reference Manual", @"C:\Contoso\manual.html"),
        new(@"C:\7-Zip\7zFM.exe", "7-Zip File Manager", @"C:\7-Zip\7zFM.exe"),
        Gone,
    ];

    private static readonly Dictionary<string, string?> Settings = [];

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        App.ScrollLongCardTitles();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        ThemeManager.Apply(Theme.Dark);

        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                Open(screen, new BarShape(edge, 48), (bar, launcher) => CheckPlace(bar, launcher, screen, edge, locale));
            }

        LocaleManager.Apply(Locale.EnUS);
        Open(screen, new BarShape(BarEdge.Bottom, 48), CheckKeys);
        Open(screen, new BarShape(BarEdge.Bottom, 48), CheckCards);
        foreach (BarEdge edge in Enum.GetValues(typeof(BarEdge)))
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                Open(screen, new BarShape(edge, 48), (_, launcher) => CheckRail(launcher, screen, $"{edge}-{locale}".ToLowerInvariant()));
            }
        LocaleManager.Apply(Locale.EnUS);
        Open(screen, new BarShape(BarEdge.Bottom, 48), CheckPicks);

        Pin(Apps[0], Apps[7], Apps[2], Apps[9]);
        Settings[LauncherList.RecentSetting] = LauncherList.Remember(LauncherList.Remember(null, Apps[1].Id), Apps[7].Id);
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            Open(screen, new BarShape(BarEdge.Bottom, 40), (_, launcher) =>
            {
                Select(launcher, 1);
                Pump(700);   // the icons come in
                Save(Root(launcher), $"launcher-theme-{theme}".ToLowerInvariant());
            });
        }

        ThemeManager.Apply(Theme.Dark);
        foreach (Locale locale in Enum.GetValues(typeof(Locale)))
        {
            LocaleManager.Apply(locale);
            Settings.Remove(LauncherList.PinsSetting);
            Open(screen, new BarShape(BarEdge.Bottom, 40), (_, launcher) =>
            {
                Pump(200);
                Save(Root(launcher), $"launcher-language-{locale}".ToLowerInvariant());
            });
        }
    }

    internal static void CheckSlides()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var screen = DesktopNative.Screens().First(s => s.IsMain);
        ThemeManager.Apply(Theme.Dark);
        foreach (var edge in new[] { BarEdge.Left, BarEdge.Right })
            foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
            {
                LocaleManager.Apply(locale);
                var way = new List<double>();
                void Look(object? sender, EventArgs e)
                {
                    foreach (var launcher in Application.Current.Windows.OfType<Launcher>().Where(one => one.IsUp && Root(one).RenderTransform is TranslateTransform))
                        way.Add(OnScreen(Root(launcher)).Left);
                }
                CompositionTarget.Rendering += Look;
                Open(screen, new BarShape(edge, 48), (_, launcher) =>
                {
                    Still(launcher);
                    CompositionTarget.Rendering -= Look;
                    double home = OnScreen(Root(launcher)).Left;
                    string what = $"{edge} {locale}: to {home:0} by " + string.Join(" ", way.Select(at => at.ToString("0")));
                    Assert.True(way.Any(at => Math.Abs(at - home) > 2), what);
                    Assert.All(way, at => Assert.True(edge == BarEdge.Left ? at <= home + 0.5 : at >= home - 0.5, what));
                });
            }
    }

    /// <summary>Waits until the menu has slid to its place.</summary>
    private static void Still(Launcher launcher)
    {
        for (int i = 0; i < 40 && Root(launcher).RenderTransform is TranslateTransform; i++) Pump(50);
    }

    private static void CheckPlace(BarWindow bar,Launcher launcher, DesktopNative.Screen screen, BarEdge edge, Locale locale)
    {
        string name = $"launcher-{edge}-{locale}".ToLowerInvariant();
        var place = DesktopNative.BoundsOf(new WindowInteropHelper(launcher).Handle);
        var barPlace = DesktopNative.BoundsOf(new WindowInteropHelper(bar).Handle);
        Save(Root(launcher), name);
        Assert.True(launcher.IsUp, name);
        Assert.True(place.Left >= screen.Bounds.Left && place.Top >= screen.Bounds.Top && place.Right <= screen.Bounds.Right && place.Bottom <= screen.Bounds.Bottom,
            $"{name}: {place.Left},{place.Top},{place.Right},{place.Bottom} leaves the screen.");
        Assert.True(place.Right <= barPlace.Left || place.Left >= barPlace.Right || place.Bottom <= barPlace.Top || place.Top >= barPlace.Bottom, name + " covers the bar.");
        if (edge is BarEdge.Top or BarEdge.Bottom)
        {
            int middle = (place.Left + place.Right) / 2, screenMiddle = (screen.Bounds.Left + screen.Bounds.Right) / 2;
            Assert.Equal(locale == Locale.Ar, middle > screenMiddle);
        }
        Assert.DoesNotContain(Inside<Button>(launcher), button => string.IsNullOrEmpty(AutomationProperties.GetName(button)));
    }

    private static void CheckKeys(BarWindow bar, Launcher launcher)
    {
        var box = Box(launcher);
        var list = Inside<ListBox>(launcher).Single();
        Assert.True(box.IsKeyboardFocused, "The search box doesn't have the keyboard.");
        Assert.Null(list.SelectedItem);

        // The first Down lands on an app, not on the heading above it.
        Press(box, Key.Down);
        Assert.Equal("7-Zip File Manager", Chosen(list));
        Press(box, Key.Down);
        Assert.Equal("Calculator", Chosen(list));
        Press(box, Key.Up);
        Press(box, Key.Up);
        Assert.Equal("7-Zip File Manager", Chosen(list));

        box.Text = "notep";
        Assert.Equal("Notepad", Chosen(list));
        Pump(300);
        Save(Root(launcher), "launcher-found-app");
        box.Text = "taskmgr";
        Assert.Contains("Processes", Names(list));
        Pump(300);
        Save(Root(launcher), "launcher-found-tool");
        box.Text = @"C:\Windows\nothing here";
        Assert.Equal("Run...", Chosen(list));
        Save(Root(launcher), "launcher-found-nothing");

        // Esc empties the box first and closes the menu after.
        Press(box, Key.Escape);
        Assert.Equal(("", true), (box.Text, launcher.IsUp));
        Press(box, Key.Escape);
        Assert.False(launcher.IsUp);

        // The bar's button opens it and puts it away.
        Click(bar);
        Assert.True(launcher.IsUp && Box(launcher).IsKeyboardFocused);
        Click(bar);
        Assert.False(launcher.IsUp);

        // Tab leaves the box for the buttons beside it.
        Click(bar);
        box.MoveFocus(new TraversalRequest(FocusNavigationDirection.Next));
        Assert.Equal("LauncherRun", AutomationProperties.GetAutomationId((DependencyObject)Keyboard.FocusedElement));

        // Enter runs what is chosen, which closes the menu and puts the app among the recent ones.
        box.Focus();
        box.Text = "zebra";
        Press(box, Key.Enter);
        Assert.False(launcher.IsUp);
        Assert.Equal([Gone.Id], LauncherList.Recent(Settings[LauncherList.RecentSetting]));
        Click(bar);
        Assert.Equal(["Recent", Gone.Name], Names(list).Take(2));
    }

    private static void CheckCards(BarWindow bar, Launcher launcher)
    {
        var box = Box(launcher);
        Assert.Contains(Inside<TextBlock>(launcher), text => text.Text == "Right-click an app to pin it here.");
        box.Text = "zebra";
        Press(box, Key.Apps);
        Pump(350);
        var card = Card();
        Save(CardRoot(card), "launcher-card-app");
        Assert.InRange(CardRoot(card).ActualWidth, 200, KillerShell.Controls.CardMenus.TileWidth + 44);   // no wider than the file cards, with the room for their shadow
        // A made-up app with no program file can't run as administrator and has no folder to open.
        var tiles = Inside<ButtonBase>(card).Where(tile => tile.IsVisible).ToList();
        Assert.Equal(5, tiles.Count);
        Assert.Equal(3, tiles.Count(tile => tile.IsEnabled));
        Assert.Equal(["Enter", "Ctrl+Shift+Enter"], tiles.Select(AutomationProperties.GetAcceleratorKey).Where(keys => keys != ""));
        Press(card, Key.Escape);
        card.IsOpen = false;
        Pump(250);
        Assert.True(launcher.IsUp, "Closing the card closed the menu.");

        Settings[LauncherList.PinsSetting] = TaskPins.Toggle(null, new TaskApp(Gone.Id, Gone.Name, Gone.Target));
        Click(bar);
        Click(bar);
        Assert.Equal(Gone.Name, AutomationProperties.GetName(Find(launcher, "LauncherPin")));

        Find(launcher, "LauncherPower").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(350);
        card = Card();
        Save(CardRoot(card), "launcher-card-power");
        Assert.Equal(5, Inside<ButtonBase>(card).Count(tile => tile.IsVisible && tile.IsEnabled));   // looked at, never pressed
        card.IsOpen = false;
        Pump(250);
    }

    /// <summary>The windows' rail, in its order. Each button with a card opens it beside itself, all of it on the screen.</summary>
    private static void CheckRail(Launcher launcher, DesktopNative.Screen screen, string name)
    {
        Still(launcher);   // a card opens where its button is at that moment
        var rail = Inside<Button>(launcher).Where(button => AutomationProperties.GetAutomationId(button).StartsWith("LauncherRail", StringComparison.Ordinal)).ToList();
        Assert.Equal(["Bookmarks", "NewDocument", "Terminal", "SystemTools", "Clipboard", "Shortcuts", "Language", "Theme", "Settings"],
            rail.Select(button => AutomationProperties.GetAutomationId(button).Substring("LauncherRail".Length)));
        if (LocaleManager.Current == Locale.EnUS)
            Assert.Equal(["Bookmarks", "New document", "Terminal", "System tools", "Clipboard history", "Shortcuts", "Language", "Theme", "Settings"], rail.Select(AutomationProperties.GetName));

        foreach (string id in new[] { "Bookmarks", "Terminal", "SystemTools", "Language", "Theme" })
        {
            var button = Find(launcher, "LauncherRail" + id);
            if (id == "Terminal") button.RaiseEvent(new MouseButtonEventArgs(Mouse.PrimaryDevice, 0, MouseButton.Right) { RoutedEvent = UIElement.MouseUpEvent });
            else button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Pump(350);
            var card = Card();
            var root = CardRoot(card);
            Save(root, $"launcher-rail-{id}-{name}".ToLowerInvariant());
            Rect at = OnScreen(root), over = OnScreen(button);
            string places = $"{name} {id}: card {at}, button {over}, screen {screen.Bounds.Left},{screen.Bounds.Top},{screen.Bounds.Right},{screen.Bounds.Bottom}";
            Assert.True(at.Left >= screen.Bounds.Left && at.Top >= screen.Bounds.Top && at.Right <= screen.Bounds.Right && at.Bottom <= screen.Bounds.Bottom, places);
            at.Inflate(-1, -1);
            Assert.False(at.IntersectsWith(over), places);
            if (id == "Bookmarks")
                foreach (var row in Inside<MenuItem>(card))
                {
                    Rect icon = OnScreen((FrameworkElement)row.Icon), words = OnScreen((FrameworkElement)row.Header);
                    double gap = Math.Max(words.Left - icon.Right, icon.Left - words.Right);
                    Assert.True(gap >= 5, $"{places}: {gap} between a picture and its name.");
                }
            card.IsOpen = false;
            Pump(250);
            Assert.True(launcher.IsUp, places + " closed the menu.");
        }
    }

    private static Rect OnScreen(FrameworkElement part)
        => new(part.PointToScreen(new Point()), part.PointToScreen(new Point(part.ActualWidth, part.ActualHeight)));

    /// <summary>A pick is saved for the bar and the windows to follow, and its card stays open for the next one.</summary>
    private static void CheckPicks(BarWindow bar, Launcher launcher)
    {
        void Click(string id) { Find(launcher, "LauncherRail" + id).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent)); Pump(350); }

        Click("Theme");
        var card = Card();
        Assert.Equal("Dark", (string)Inside<RadioButton>(card).Single(radio => radio.IsChecked == true).Tag);
        Assert.Equal(Enum.GetValues(typeof(Theme)).Length, Inside<RadioButton>(card).Count());
        Assert.Equal(8, Inside<Button>(card).Count());
        Assert.All(Inside<Button>(card).Where(dot => dot.Tag is null), dot => Assert.True(PieceEdges.Of(dot).Raised, $"{AutomationProperties.GetName(dot)}: {PieceEdges.Of(dot)}"));
        Inside<RadioButton>(card).Single(radio => (string)radio.Tag == "Decay").IsChecked = true;
        Pump(50);
        Assert.Equal(("Decay", 0, true), (Settings["Theme"], Inside<Button>(card).Count(), card.IsOpen));

        // The name an older version saved stands for a color of Bruised, which shows here and is kept on leaving it.
        void Pick(string theme) { Inside<RadioButton>(card).Single(radio => (string)radio.Tag == theme).IsChecked = true; Pump(50); }
        string On() => AutomationProperties.GetName(Inside<Button>(card).Single(dot => dot.Tag is "on"));
        void Color(string name) => Inside<Button>(card).Single(dot => AutomationProperties.GetName(dot) == name).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        string? Kept(string name) => Settings.TryGetValue(name, out var value) ? value : null;
        Settings["Theme"] = "Greed";
        Pick("Dark");
        Assert.Equal(("Dark", "Green"), (Settings["Theme"], Kept("BruisedAccent")));
        Pick("Bruised");
        Assert.Equal(("Bruised", "Green"), (Settings["Theme"], On()));
        Settings["Theme"] = "Cyanotic";
        Color("Purple");
        Assert.Equal(("Bruised", "Purple", "Purple"), (Settings["Theme"], Kept("BruisedAccent"), On()));
        // A taskbar in its own Bruised has its own color, and the windows keep theirs.
        Settings["TaskbarTheme"] = "Cyanotic";
        Color("Yellow");
        Assert.Equal(("Bruised", "Yellow", "Purple"), (Settings["TaskbarTheme"], Kept("TaskbarBruisedAccent"), Kept("BruisedAccent")));
        Pick("Sepulchre");
        Assert.Equal("Teal", On());
        Color("Orange");
        Assert.Equal(("Orange", (string?)null), (Kept("TaskbarSepulchreAccent"), Kept("SepulchreAccent")));
        // The accent it has in the other themes is another one, and once there is one, a pick there changes it.
        Settings["TaskbarAccent"] = "Blue";
        Pick("Dark");
        Assert.Equal("Blue", On());
        Color("Red");
        Assert.Equal(("Dark", "Red", "Yellow", (string?)null), (Settings["TaskbarTheme"], Kept("TaskbarAccent"), Kept("TaskbarBruisedAccent"), Kept("DarkAccent")));
        foreach (string name in new[] { "TaskbarTheme", "TaskbarAccent", "TaskbarBruisedAccent", "TaskbarSepulchreAccent" }) Settings.Remove(name);

        Inside<RadioButton>(card).Single(radio => (string)radio.Tag == "SE98").IsChecked = true;
        Pump(50);
        var green = Inside<Button>(card).Single(dot => AutomationProperties.GetName(dot) == "Green");
        green.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Assert.Equal(("98SE", "Green", "on", true), (Settings["Theme"], Settings["98SEAccent"], green.Tag, card.IsOpen));
        card.IsOpen = false;
        Pump(250);

        Click("Language");
        card = Card();
        Assert.Equal(30, Inside<RadioButton>(card).Count());
        Inside<RadioButton>(card).Single(radio => (string)radio.Tag == "De").IsChecked = true;
        Assert.Equal(("De", true), (Settings["Locale"], card.IsOpen));
        LocaleManager.Apply(Locale.De);   // as the bar does once it is saved
        Pump(250);
        Assert.Equal(("Design", true, true), (AutomationProperties.GetName(Find(launcher, "LauncherRailTheme")), card.IsOpen, launcher.IsUp));
        LocaleManager.Apply(Locale.Ar);   // the bar turns around, and the menu with it
        Pump(250);
        Assert.Equal((false, false), (card.IsOpen, launcher.IsUp));
        LocaleManager.Apply(Locale.EnUS);
        Pump(100);

        // A saved place that isn't there says so instead of opening something else.
        Settings["Bookmarks"] = @":ThisPC:|C:\Windows|C:\KillerShell.Tests\not here";
        LauncherScenario.Click(bar);
        Click("Bookmarks");
        card = Card();
        Pump(1500);
        var rows = card.Items.OfType<MenuItem>().ToList();
        Assert.Equal([("This PC", true), ("Windows", true), ("not here", false)], rows.Select(row => (AutomationProperties.GetName(row), row.IsEnabled)));
        card.IsOpen = false;
        Pump(250);
        Settings["Bookmarks"] = "";
        LauncherScenario.Click(bar);
        LauncherScenario.Click(bar);
        Assert.Equal(Visibility.Collapsed, Find(launcher, "LauncherRailBookmarks").Visibility);
        Settings.Clear();
    }

    internal static void Open(DesktopNative.Screen screen, BarShape shape, Action<BarWindow, Launcher> check, InstalledApp[]? apps = null)
    {
        var launcher = new Launcher(new InstalledApps(apps ?? Apps), key => Settings.TryGetValue(key, out var value) ? value : null, (key, value) => Settings[key] = value);
        var bar = new BarWindow(screen, shape, new WindowIcons(), new TrayStatus(SoundState.None, new NetworkState(NetworkKind.None, false, ""), null), launcher, (_, _, _) => { });
        bar.Show();
        try
        {
            Pump(200);
            Click(bar);
            check(bar, launcher);

            // What Alt+F4 asks for: neither goes, and the menu is only put away.
            bar.Close();
            launcher.Close();
            Pump(100);
            Assert.True(bar.IsVisible, "the bar closed");
            Assert.False(launcher.IsUp);
            Click(bar);
            Assert.True(launcher.IsUp, "the menu did not open again");
        }
        finally
        {
            launcher.Leave();
            bar.Leave();
            Pump(100);
        }
    }

    private static void Click(BarWindow bar)
    {
        Inside<Button>(bar).Single(button => AutomationProperties.GetAutomationId(button) == "BarMenu").RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        Pump(250);
    }

    private static void Pin(params InstalledApp[] apps)
    {
        Settings.Remove(LauncherList.PinsSetting);
        foreach (var app in apps)
            Settings[LauncherList.PinsSetting] = TaskPins.Toggle(Settings.TryGetValue(LauncherList.PinsSetting, out var now) ? now : null, new TaskApp(app.Id, app.Name, app.Target));
    }

    private static void Select(Launcher launcher, int downs)
    {
        for (int i = 0; i < downs; i++) Press(Box(launcher), Key.Down);
    }

    private static void Press(UIElement on, Key key)
        => on.RaiseEvent(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), 0, key) { RoutedEvent = Keyboard.PreviewKeyDownEvent });

    private static string? Chosen(ListBox list) => (list.SelectedItem as Launcher.Line)?.Name;

    private static IEnumerable<string> Names(ListBox list) => list.Items.Cast<Launcher.Line>().Select(line => line.Name);

    private static TextBox Box(Launcher launcher) => Inside<TextBox>(launcher).Single(box => AutomationProperties.GetAutomationId(box) == "LauncherSearch");

    private static Button Find(Launcher launcher, string id) => Inside<Button>(launcher).Single(button => AutomationProperties.GetAutomationId(button) == id);

    private static FrameworkElement Root(Launcher launcher) => (FrameworkElement)launcher.Content;

    private static FrameworkElement CardRoot(ContextMenu card) => (FrameworkElement)card.Template.FindName("MenuRoot", card);

    private static ContextMenu Card() => PresentationSource.CurrentSources.OfType<PresentationSource>().Select(source => source.RootVisual).OfType<DependencyObject>()
        .SelectMany(Inside<ContextMenu>).Single(menu => menu.IsOpen);

    private static IEnumerable<T> Inside<T>(DependencyObject from) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(from); i++)
        {
            var child = VisualTreeHelper.GetChild(from, i);
            if (child is T found) yield return found;
            foreach (var deeper in Inside<T>(child)) yield return deeper;
        }
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer(TimeSpan.FromMilliseconds(milliseconds), DispatcherPriority.Background, (_, _) => frame.Continue = false, Dispatcher.CurrentDispatcher);
        Dispatcher.PushFrame(frame);
        timer.Stop();
    }

    private static void Save(FrameworkElement part, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        part.UpdateLayout();
        var size = part.RenderSize;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            // A right-to-left part draws itself mirrored, which the window then turns back, so the picture does too.
            if (part.FlowDirection == FlowDirection.RightToLeft) context.PushTransform(new ScaleTransform(-1, 1, size.Width / 2, 0));
            context.DrawRectangle(new VisualBrush(part) { Stretch = Stretch.Fill, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = new Rect((Point)VisualTreeHelper.GetOffset(part), size) }, null, new Rect(size));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width), (int)Math.Ceiling(size.Height), 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }
}
