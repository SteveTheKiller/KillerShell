using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What moves in KillerShell follows its own Animations setting and nothing else: on, it moves whatever Windows' own
/// animation effects are set to, and off, it is at its end at once. The window is built and never shown.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class AnimationSettingTests
{
    [Fact, Trait("Category", "Window")]   // it has a native window behind it
    public Task HeadingsTabsAndTheFontsCardFollowTheSetting() => RuntimeComponentProcess.Run(nameof(AnimationSettingScenario), 240000);

    [Fact]
    public void NothingAsksForWindowsOwnAnimationSetting()
    {
        // The Accessibility page is where that setting itself is changed.
        var asks = Sources().Where(file => Path.GetFileName(file) != "AccessSettings.cs" && Regex.IsMatch(File.ReadAllText(file), "ClientAreaAnimation|DesktopMotion|WindowsMotion|0x1042")).Select(Path.GetFileName);
        Assert.Empty(asks);
    }

    // The kit names how long each kind of motion takes, so the apps move alike. A mark on a found place is no motion of its kind.
    [Fact]
    public void NothingMovesAtATimeOfItsOwn()
    {
        var own = from file in Sources()
                  where Path.GetFileName(file) is not ("Anim.cs" or "SpotMark.cs")
                  from line in File.ReadLines(file)
                  where Regex.IsMatch(line, @"Anim\.Length\(\s*\d|\bGlide\(.*,\s*\d+(, \w+)?\);|\b(\w*(Slide|Fade|Glide)(Ms|Time))\s*=\s*\d")
                  select Path.GetFileName(file) + ": " + line.Trim();
        Assert.Empty(own);
    }

    [Fact]
    public void EveryDialogFadesInAndOut()
    {
        string controls = Path.Combine(Root, "Controls");
        var dialogs = Directory.GetFiles(controls, "*Dialog.xaml.cs").Where(file => Regex.IsMatch(File.ReadAllText(file), @"class \w+Dialog : Window")).ToList();
        Assert.True(dialogs.Count >= 12, "Only " + dialogs.Count + " dialogs were found.");
        // The kit's own two do it themselves.
        var without = dialogs.Where(file => !Path.GetFileName(file).StartsWith("ConfirmDialog", StringComparison.Ordinal) && !Path.GetFileName(file).StartsWith("FileDialog", StringComparison.Ordinal))
            .Where(file => !File.ReadAllText(file).Contains("DialogFade.Follow(this")).Select(Path.GetFileName);
        Assert.Empty(without);
    }

    private static IEnumerable<string> Sources() => new[] { "Controls", "Desktop", "Services", "Shell", "Tools" }
        .SelectMany(folder => Directory.GetFiles(Path.Combine(Root, folder), "*.cs", SearchOption.AllDirectories));

    private static string Root
    {
        get
        {
            var at = new DirectoryInfo(AppDomain.CurrentDomain.BaseDirectory);
            while (at != null && !File.Exists(Path.Combine(at.FullName, "KillerShell.csproj"))) at = at.Parent;
            return at?.FullName ?? throw new DirectoryNotFoundException("The repository wasn't found.");
        }
    }
}

public static class AnimationSettingScenario
{
    public static void Run()
    {
        using var it = new RailWindow(new() { ["TreePanelOpen"] = "0" });
        using var screen = new HwndSource(new HwndSourceParameters("AnimationSettingTests") { Width = 1000, Height = 700, WindowStyle = 0 });
        screen.RootVisual = it.Content;
        it.Window.NewTab_Click(it.Window, new RoutedEventArgs());
        it.Settle(400);
        Motion.FollowMenus();

        foreach (string level in new[] { Motion.Full, Motion.Subtle, Motion.Off })
        {
            // What Motion.Apply sets for each choice. The choice itself is in the registry of the PC the test runs on.
            Anim.Enabled = level != Motion.Off;
            Anim.Travel = level == Motion.Subtle ? 0 : 1;
            Anim.Speed = Motion.SlowestSpeed;
            it.Settings.Remove(FoldSection.Setting);
            Menus(level);
            NewTab(it, level);
            Headings(level);
            FontsCard(it, level);
        }
    }

    /// <summary>A value at every frame of the next second. Between two pumps a busy window can miss a whole fade.</summary>
    private static List<double> Frames(Func<double> value)
    {
        var seen = new List<double> { value() };
        void Frame(object? sender, EventArgs e) => seen.Add(value());
        CompositionTarget.Rendering += Frame;
        Views.Pump(1000);
        CompositionTarget.Rendering -= Frame;
        seen.Add(value());
        return seen;
    }

    // A menu that is told it has opened, without a popup on the screen. It fades where it is and never glides.
    private static void Menus(string level)
    {
        var menu = new ContextMenu { ItemsSource = new[] { "Open", "Copy", "Rename" }, Style = (Style)Application.Current.FindResource(typeof(ContextMenu)) };
        menu.ApplyTemplate();
        var root = (UIElement)menu.Template.FindName("MenuRoot", menu);
        double away = 0;
        menu.RaiseEvent(new RoutedEventArgs(FrameworkElement.LoadedEvent));
        var seen = Frames(() =>
        {
            var at = root.RenderTransform?.Value ?? Matrix.Identity;
            away = Math.Max(away, Math.Abs(at.OffsetX) + Math.Abs(at.OffsetY));
            return root.Opacity;
        });
        Assert.True(away < 0.01, level + ": a menu glides " + away + " units.");
        Assert.Equal(1, seen[seen.Count - 1]);
        // The template's own fade is there until the app's takes over, before the first frame.
        bool between = seen.Skip(1).Any(opacity => opacity is > 0.05 and < 0.95);
        Assert.True(between == (level != Motion.Off), level + ": a menu " + (between ? "fades in." : "is there at once."));
    }

    private static void Headings(string level)
    {
        var body = new Border { Height = 200 };
        var section = new FoldSection("Str_Settings_Behavior", body) { VerticalAlignment = VerticalAlignment.Top };
        using var screen = new HwndSource(new HwndSourceParameters("Heading") { Width = 400, Height = 400, WindowStyle = 0 });
        screen.RootVisual = section;
        section.UpdateLayout();
        double open = section.ActualHeight;
        var heading = (IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Heading(section)).GetPattern(PatternInterface.Toggle);

        heading.Toggle();
        double shut = Look(section, out bool between);
        Assert.True(open - shut > 199, level + ": a folded section still takes " + (shut - (open - 200)) + " units.");
        Assert.Equal(level == Motion.Full, between);

        heading.Toggle();
        Assert.Equal(open, Look(section, out between), 1);
        Assert.Equal(level == Motion.Full, between);

        // Something in it was asked for while it was closing: it is open at once, to be gone to.
        heading.Toggle();
        Views.Pump(60);
        section.Reveal();
        section.UpdateLayout();
        Assert.Equal(open, section.ActualHeight, 1);
        Assert.Equal(open, Look(section, out _), 1);
    }

    // Its height at the end, and whether it was seen part way.
    private static double Look(FoldSection section, out bool between)
    {
        var seen = Frames(() => { section.UpdateLayout(); return section.ActualHeight; });
        double low = seen.Min(), high = seen.Max();
        between = seen.Any(height => height > low + 5 && height < high - 5);
        return seen[seen.Count - 1];
    }

    private static ToggleButton Heading(FoldSection section) => ((Panel)section.Children[0]).Children.OfType<ToggleButton>().Single();

    private static void FontsCard(RailWindow it, string level)
    {
        var card = (FrameworkElement)it.Window.FindName("FontsOverlay");
        void Press(string button) => ((Button)it.Window.FindName(button)).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
        void Close() => card.RaiseEvent(new System.Windows.Input.MouseButtonEventArgs(System.Windows.Input.Mouse.PrimaryDevice, 0, System.Windows.Input.MouseButton.Left)
            { RoutedEvent = UIElement.MouseLeftButtonDownEvent });
        Press("FontsRowBtn");
        it.Settle(700);
        Assert.Equal((Visibility.Visible, 1d), (card.Visibility, card.Opacity));

        Close();
        if (level != Motion.Off) Assert.Equal(Visibility.Visible, card.Visibility);
        // Opened again while it fades: the old fade doesn't take it away.
        Press("FontsRowBtn");
        it.Settle(700);
        Assert.Equal((Visibility.Visible, 1d), (card.Visibility, card.Opacity));

        Close();
        it.Settle(700);
        Assert.Equal(Visibility.Collapsed, card.Visibility);
    }

    private static void NewTab(RailWindow it, string level)
    {
        it.Window.NewTab_Click(it.Window, new RoutedEventArgs());
        it.Content.UpdateLayout();
        var pane = it.Window.Pane;
        var tab = (UIElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Active);
        bool between = Frames(() => tab.Opacity).Any(opacity => opacity is > 0.05 and < 0.95);
        Assert.True(between == (level != Motion.Off), level + ": a new tab " + (between ? "fades in." : "is there at once."));
        var old = (UIElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Tabs[0]);
        Assert.Equal(1, old.Opacity);
        it.Settle(700);
        Assert.Equal(1, tab.Opacity);
        tab.Opacity = 0.5;   // the fade has let go of it
        Assert.Equal(0.5, tab.Opacity);
        tab.Opacity = 1;
    }
}
