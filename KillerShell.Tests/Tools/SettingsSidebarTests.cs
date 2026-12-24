using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The Settings window's sidebar and pages, laid out without a window.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class SettingsSidebarTests
{
    [Fact]
    public Task EveryNameOpensItsPlaceAndTheSearchFindsIt() => RuntimeComponentProcess.Run(nameof(SettingsSidebarScenario), 240000);

    [Fact]
    public Task TheTabsGiveUpTwoPixelsThenScrollAndFade() => RuntimeComponentProcess.Run(nameof(SettingsTabsScrollScenario), 240000);

    [Fact]
    public Task TheTabsNamesAreReadableAndLevelWithTheirGlyphs() => RuntimeComponentProcess.Run(nameof(SettingsTabTitlesScenario), 240000);

    [Fact]
    public Task TheWindowOpensTallEnoughForEveryTab() => RuntimeComponentProcess.Run(nameof(SettingsTallScenario), 240000);

    // 760 shows every tab, and 718 does with two pixels less for each. The usual height is 640.
    [Theory]
    [InlineData(1032, 760, false)]   // a screen of 1080
    [InlineData(845, 760, false)]    // the least that also leaves the margin
    [InlineData(844, 759, false)]
    [InlineData(800, 720, false)]
    [InlineData(797, 718, true)]     // it takes from the margin what the tabs need
    [InlineData(718, 718, true)]
    [InlineData(717, 640, false)]    // they don't fit, so it is as high as before
    [InlineData(500, 640, false)]
    [InlineData(double.NaN, 640, false)]
    public void ItsHeightFollowsTheRoomOnTheScreen(double room, double height, bool tight)
        => Assert.Equal((height, tight), AppSettingsDialog.OpeningHeight(760, 718, room, 640));
}

public static class SettingsTallScenario
{
    public static void Run() => SettingsSidebarScenario.With(SettingsSidebarScenario.Tall);
}

public static class SettingsTabsScrollScenario
{
    public static void Run() => SettingsSidebarScenario.With(SettingsSidebarScenario.Scrolls);
}

public static class SettingsTabTitlesScenario
{
    public static void Run() => SettingsSidebarScenario.With(SettingsSidebarScenario.Titles);
}

public static class SettingsSidebarScenario
{
    public static void Run() => With(() =>
    {
        Names();
        Wifi();
        LatePage();
        Search();
        Pictures();
    });

    internal static void With(Action test)
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            test();
        }
        finally { app.Shutdown(); }
    }

    private static AppSettingsDialog Dialog(out SettingsLook look)
    {
        WifiPage.Store = () => new WifiStandIn(true);
        NetworkPage.Source = () => SettingsLook.Cable;
        look = new SettingsLook(null);
        return look.Dialog;
    }

    private static string Open(AppSettingsDialog dialog) => (string)dialog.SettingsTabs.Children.OfType<RadioButton>().Single(tab => tab.IsChecked == true).Content;

    /// <summary>How far under the page's top something is.</summary>
    private static double Under(AppSettingsDialog dialog, FrameworkElement spot) => spot.TransformToAncestor(dialog.Settings.View).Transform(new Point()).Y;

    private static void Names()
    {
        var dialog = Dialog(out var look);
        Assert.Equal(("General", Visibility.Visible, Visibility.Hidden),(Open(dialog), dialog.ClearDataButton.Visibility, dialog.WindowsButton.Visibility));
        foreach (var part in SettingsMap.Parts)
        {
            // From another page, and from the same page scrolled elsewhere.
            dialog.Open(part.Id == "about" ? "general" : "about");
            for (int time = 0; time < 2; time++)
            {
                dialog.Open(part.Id);
                look.Settle(50);
                Assert.Equal((part.Id, (string)app(SettingsMap.EntryOf(part.Id).NameKey), part.Id), (part.Id, Open(dialog), dialog.Settings.Part));
                if (dialog.Settings.TitleOf(part.Id) == null || !Shown(dialog, part.Id)) { Assert.True(dialog.Settings.View.VerticalOffset == 0, part.Id); continue; }
                double top = Under(dialog, dialog.Settings.TitleOf(part.Id)!);
                bool end = dialog.Settings.View.VerticalOffset > dialog.Settings.View.ScrollableHeight - 1;   // the last part may be too short to come to the top
                Assert.True(end ? top < dialog.Settings.View.ViewportHeight : top is >= 0 and < 16, $"{part.Id} is {top:0} under the top.");
                dialog.Settings.View.ScrollToBottom();
            }
        }
        look.Close();
        static object app(string key) => Application.Current.FindResource(key);
    }

    // Wi-Fi comes first while the PC is on it, after the cable otherwise, and not at all without an adapter.
    private static void Wifi()
    {
        foreach (var (store, order) in new (Func<IWifiStore>, string)[] { (() => new WifiStandIn(null), "network"), (() => new WifiStandIn(true), "network wifi"),
            (() => new WifiStandIn(true, Home), "wifi network") })
        {
            var dialog = Dialog(out var look);
            WifiPage.Store = store;
            dialog.Open("network");
            dialog.Settings.Refresh();
            look.Settle(400);
            Assert.Equal(order, string.Join(" ", new[] { "network", "wifi" }.Where(id => Shown(dialog, id)).OrderBy(id => Under(dialog, dialog.Settings.TitleOf(id)!))));
            look.Close();
        }
    }

    // Without a window nothing counts as visible, so a part's own setting is asked.
    private static bool Shown(AppSettingsDialog dialog, string id) => ((StackPanel)dialog.Settings.TitleOf(id)!.Parent).Visibility == Visibility.Visible;

    private static readonly WifiNetwork Home = new("Home", [1], 90, true, true, true, true, "Home", WifiSecurity.Wpa2);

    // What a part shows arrives a moment later, over the one that was asked for, which stays at the top.
    private static void LatePage()
    {
        var dialog = Dialog(out var look);
        dialog.Open("wifi");
        look.Settle(50);
        dialog.Height = 400;
        look.Lay();
        dialog.Settings.Refresh();
        look.Settle(400);
        double top = Under(dialog, dialog.Settings.TitleOf("wifi")!), left = dialog.Settings.View.ScrollableHeight - dialog.Settings.View.VerticalOffset;
        Assert.True(top is >= 0 and < 16 || left < 1, $"Wi-Fi is {top:0} under the top.");
        look.Close();
    }

    private static void Search()
    {
        var dialog = Dialog(out var look);
        string[] Found() => [.. dialog.FoundList.Children.OfType<Button>().Select(row => System.Windows.Automation.AutomationProperties.GetName(row))];

        dialog.FindInput.Text = "clock";
        look.Lay();
        Assert.Equal((Visibility.Hidden, Visibility.Visible), (dialog.TabsScroll.Visibility, dialog.FoundScroll.Visibility));
        Assert.Equal("Clock, Date and time", Found()[0]);
        Assert.True(dialog.FindKey(Key.Enter));
        look.Settle(100);
        Assert.Equal(("Date and time", "clock"), (Open(dialog), dialog.Settings.Part));

        // A single setting, by a word on it. It is brought into view and framed for a moment.
        dialog.FindInput.Text = "repeat speed";
        look.Lay();
        Assert.Equal("Repeat speed, Keyboard", Found()[0]);
        dialog.FindInput.Text = "until the pointer";
        look.Lay();
        Assert.True(dialog.FindKey(Key.Enter));
        look.Settle(100);
        Assert.Equal(("Taskbar", "taskbarlook"), (Open(dialog), dialog.Settings.Part));
        Assert.Same(dialog.TaskbarAutoHide, SpotMark.Around);
        double at = Under(dialog, dialog.TaskbarAutoHide);
        Assert.True(at >= 0 && at + dialog.TaskbarAutoHide.ActualHeight <= dialog.Settings.View.ViewportHeight + 1, $"The setting is {at:0} under the top.");

        // Escape empties the box and brings the tabs back. After that it is the window's.
        Assert.True(dialog.FindKey(Key.Escape));
        look.Lay();
        Assert.Equal(("", Visibility.Visible, Visibility.Collapsed), (dialog.FindInput.Text, dialog.TabsScroll.Visibility, dialog.FoundScroll.Visibility));
        Assert.False(dialog.FindKey(Key.Escape));
        Assert.False(dialog.FindKey(Key.Enter));

        dialog.FindInput.Text = "qqqqq";
        Assert.Empty(Found());
        Assert.Equal("No matching settings", dialog.FoundList.Children.OfType<TextBlock>().Single().Text);
        Assert.True(dialog.FindKey(Key.Enter));   // and doesn't close the window

        // In another language, which its own words are found in and the English page names too.
        LocaleManager.Apply(Locale.De);
        dialog.FindInput.Text = "Tastatur";
        Assert.StartsWith(Text("Str_Pc_Keyboard"), Found()[0]);
        dialog.FindInput.Text = "keyboard";
        Assert.StartsWith(Text("Str_Pc_Keyboard"), Found()[0]);
        foreach (string typed in new[] { "Wiederholrate", "repeat speed" })
        {
            dialog.FindInput.Text = typed;
            Assert.Equal("Wiederholrate, Tastatur", Found()[0]);
        }
        LocaleManager.Apply(Locale.EnUS);
        look.Close();
        static string Text(string key) => (string)Application.Current.FindResource(key);
    }

    private const double Fade = 28;   // Controls/SidebarEdgeFade.cs

    // A row gives up two pixels in a low window and no more, in every language and in 98SE's font too. From there the tabs scroll,
    // and fade where more of them follow. Whatever page opens, its tab is in view and clear of the fade.
    internal static void Scrolls()
    {
        foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            var tabs = dialog.SettingsTabs.Children.OfType<RadioButton>().ToArray();
            string Heights() => string.Join(", ", tabs.Select(tab => tab.ActualHeight).Distinct());
            foreach (Locale locale in Enum.GetValues(typeof(Locale)))
            {
                LocaleManager.Apply(locale);
                look.Lay();
                look.Lay();
                Assert.True(Heights() == "24", $"{theme}, {locale}: rows of {Heights()} in a window of {dialog.Height:0}.");
            }
            LocaleManager.Apply(Locale.EnUS);
            foreach (double height in new[] { dialog.MinHeight, dialog.Height })
            {
                dialog.Height = height;
                look.Lay();
                Assert.True(dialog.TabsScroll.ScrollableHeight > 1, $"{theme}, {height:0}: nothing to scroll.");
                foreach (var entry in SettingsMap.Entries.Concat(SettingsMap.Entries.Reverse()))
                {
                    dialog.Open(entry.Parts[0]);
                    look.Settle(10);
                    InView(dialog, $"{theme}, {height:0}: {entry.Parts[0]}");
                }
            }
            // The mouse button going down gives a tab the keyboard, which asks for it to be in view. The list waits for the
            // button to come up, or the tab would slide out from under the pointer and the click be lost.
            dialog.Open("general");
            look.Settle(10);
            var held = tabs.Single(tab => (string)tab.Content == "Accessibility");
            dialog.MouseHeld = () => true;
            held.BringIntoView();
            look.Settle(10);
            Assert.Equal((theme, 0.0), (theme, dialog.TabsScroll.VerticalOffset));
            dialog.MouseHeld = () => false;
            held.BringIntoView();
            look.Settle(10);
            Assert.True(dialog.TabsScroll.VerticalOffset > 0, $"{theme}: the keyboard on Accessibility doesn't bring it out of the fade.");
            // Opened straight on a page, and made lower under it.
            foreach (string page in new[] { "startup", "about" })
            {
                var straight = new SettingsLook(page);
                straight.Settle(50);
                InView(straight.Dialog, $"{theme}: straight to {page}");
                straight.Close();
            }
            dialog.Height = 900;
            dialog.Open("about");
            look.Settle(50);
            dialog.Height = dialog.MinHeight;
            look.Lay();
            look.Settle(50);
            InView(dialog, $"{theme}: made lower");
            // With room for all of them they are as high as the main window's tabs, and nothing scrolls or fades.
            dialog.Height = 900;
            look.Lay();
            look.Lay();
            Assert.Equal((theme, "26", true, null), (theme, Heights(), dialog.TabsScroll.ScrollableHeight < 1, Mask(dialog)));
            look.Close();
        }
    }

    // With room on the screen the window opens just tall enough for every tab, in every language and theme. With a little less
    // each tab gives up its two pixels, and with less than that it opens as it did before and the tabs scroll.
    internal static void Tall()
    {
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            Assert.Equal(640, dialog.Height);
            foreach (Locale locale in theme is Theme.Dark or Theme.SE98 ? [.. Enum.GetValues(typeof(Locale)).Cast<Locale>()] : new[] { Locale.EnUS })
            {
                LocaleManager.Apply(locale);
                double full = Opened(3000, "26", scrolls: false);
                Assert.True(full is > 640 and < 800, $"{theme}, {locale}: {full:0} high.");
                if (locale == Locale.EnUS)
                {
                    foreach (var entry in SettingsMap.Entries)   // whichever page it opens on, some of which have another foot
                    {
                        dialog.Open(entry.Parts[0]);
                        Assert.Equal((theme, entry.Parts[0], full), (theme, entry.Parts[0], Opened(3000, "26", scrolls: false)));
                    }
                    var early = new AppSettingsDialog();   // measured before any page is open, as in the program
                    early.OpenTall(3000);
                    Assert.Equal((theme, full), (theme, early.Height));
                    early.Settings.Shutdown();
                }
                Assert.Equal(full - 42, Opened(full - 42, "24", scrolls: false));
                Assert.Equal(640, Opened(full - 43, "24", scrolls: true));

                double Opened(double room, string rows, bool scrolls)
                {
                    dialog.Height = 640;   // as a new one has it
                    dialog.OpenTall(room);
                    look.Lay();
                    look.Lay();
                    string heights = string.Join(", ", dialog.SettingsTabs.Children.OfType<RadioButton>().Select(tab => tab.ActualHeight).Distinct());
                    Assert.True(heights == rows, $"{theme}, {locale}: rows of {heights} in a window of {dialog.Height:0} on a screen with {room:0}.");
                    Assert.Equal((theme, locale, scrolls, scrolls), (theme, locale, dialog.TabsScroll.ScrollableHeight >= 1, Mask(dialog) != null));
                    return dialog.Height;
                }
            }
            look.Close();
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    /// <summary>The open page's tab is whole, and the tabs fade at an edge exactly when there are more past it.</summary>
    private static void InView(AppSettingsDialog dialog, string state)
    {
        double above = dialog.TabsScroll.VerticalOffset, below = dialog.TabsScroll.ScrollableHeight - above, room = dialog.TabsScroll.ViewportHeight;
        var tab = dialog.SettingsTabs.Children.OfType<RadioButton>().Single(one => one.IsChecked == true);
        double top = tab.TransformToAncestor(dialog.TabsScroll).Transform(new Point()).Y, bottom = top + tab.ActualHeight;
        Assert.True(top >= (above > 0.5 ? Fade : 0) - 0.5 && bottom <= room - (below > 0.5 ? Fade : 0) + 0.5,
            $"{state} is at {top:0} to {bottom:0} of {room:0}, with {above:0} above and {below:0} below.");
        Assert.Equal((state, above > 0.5, below > 0.5), (state, Fades(dialog, 0), Fades(dialog, 3)));
    }

    private static LinearGradientBrush? Mask(AppSettingsDialog dialog) =>
        (LinearGradientBrush?)((UIElement)dialog.TabsScroll.Template.FindName("PART_ScrollContentPresenter", dialog.TabsScroll)).OpacityMask;

    /// <summary>Whether the tabs are gone at an edge: 0 for the top, 3 for the foot.</summary>
    private static bool Fades(AppSettingsDialog dialog, int stop) => Mask(dialog)?.GradientStops[stop].Color.A == 0;

    // On 98SE's gray a closed tab's name is as readable as Windows 98's own, and in every theme its glyph stands level with it.
    internal static void Titles()
    {
        foreach (var theme in new[] { Theme.SE98, Theme.Dark, Theme.Light })
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            dialog.Height = 900;
            look.Settle(50);
            dialog.Resources["GrainOpacity"] = 0.0;
            look.Lay();
            var closed = dialog.SettingsTabs.Children.OfType<RadioButton>().Where(tab => tab.IsChecked != true).ToArray();
            if (theme == Theme.SE98)
            {
                var face = ((SolidColorBrush)dialog.FindResource("TabInactiveBrush")).Color;
                Assert.All(closed, tab => Assert.True(ColorContrast.Contrast(((SolidColorBrush)tab.Foreground).Color, face) >= 4.5, $"{tab.Content} is {tab.Foreground} on {face}."));
            }
            var root = (FrameworkElement)dialog.Content;
            var picture = Views.Picture(root);
            double off = closed.Average(tab =>
            {
                var words = MenuBarTabBlendScenario.Descendants<TextBlock>(tab).ToArray();
                return Middle(words[1], 8) - Middle(words[0], words[0].ActualWidth);   // the name's capital, and the glyph
            });
            Assert.True(Math.Abs(off) <= 0.75, $"{theme}: the names stand {off:0.0} lower than their glyphs.");
            look.Close();

            // The middle of what is drawn in a text's first pixels.
            double Middle(TextBlock text, double width)
            {
                Point at = text.TransformToAncestor(root).Transform(new Point());
                int left = (int)Math.Round(at.X), top = (int)Math.Round(at.Y), across = (int)width, down = (int)text.ActualHeight;
                var pixels = new byte[across * down * 4];
                picture.CopyPixels(new Int32Rect(left, top, across, down), pixels, across * 4, 0);
                int Gray(int x, int y) => pixels[(y * across + x) * 4 + 1];
                int paper = Gray(0, 0);
                var rows = Enumerable.Range(0, down).Where(y => Enumerable.Range(0, across).Any(x => Math.Abs(Gray(x, y) - paper) > 40)).ToArray();
                Assert.True(rows.Length > 0, $"{theme}: nothing is drawn for {text.Text}.");
                return top + (rows.First() + rows.Last() + 1) / 2.0;
            }
        }
    }

    // Pictures only, when they are asked for.
    private static void Pictures()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) return;
        foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            foreach (string page in new[] { "general", "network", "background", "taskbar", "time", "apps" })
            {
                dialog.Open(page);
                dialog.Settings.Refresh();
                look.Settle(600);
                look.Save($"sidebar-{page}-{theme}".ToLowerInvariant());
            }
            using var windows = new UpdatesStandIn();
            UpdatePage.Store = () => windows;
            dialog.Open("update");
            dialog.Settings.Refresh();
            look.Settle(600);
            dialog.Open("network");
            dialog.FindInput.Text = "hours";
            look.Settle(100);
            look.Save($"sidebar-find-{theme}".ToLowerInvariant());
            Assert.True(dialog.FindKey(Key.Enter));
            look.Settle(100);
            look.Save($"sidebar-found-{theme}".ToLowerInvariant());
            look.Close();
        }
    }
}
