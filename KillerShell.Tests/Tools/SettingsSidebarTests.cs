using System;
using System.Globalization;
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
    public Task TheSearchFitsInTheTitleBar() => RuntimeComponentProcess.Run(nameof(SettingsTitleBarScenario), 240000);

    [Fact]
    public Task TheOpenFirstTabRunsStraightIntoThePagesTopEdge() => RuntimeComponentProcess.Run(nameof(SettingsFirstTabScenario), 240000);

    [Fact]
    public Task TheTabsGiveUpTwoPixelsThenScrollAndFade() => RuntimeComponentProcess.Run(nameof(SettingsTabsScrollScenario), 240000);

    [Fact]
    public Task TheTabsNamesAreReadableAndLevelWithTheirGlyphs() => RuntimeComponentProcess.Run(nameof(SettingsTabTitlesScenario), 240000);

    [Fact]
    public Task TheWindowOpensTallEnoughForEveryTab() => RuntimeComponentProcess.Run(nameof(SettingsTallScenario), 240000);

    /// <summary>The search in the title bar, for a look such as "Dark EnUS 100 760 640" with the window's size at the end.</summary>
    [EvidenceFact]
    public Task PicturesOfTheSearch() => RuntimeComponentProcess.Run(nameof(SettingsFindPictureScenario), 120000);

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

public static class SettingsTitleBarScenario
{
    public static void Run() => SettingsSidebarScenario.With(SettingsSidebarScenario.TitleBar);
}

public static class SettingsFirstTabScenario
{
    public static void Run() => SettingsSidebarScenario.With(SettingsSidebarScenario.FirstTab);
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

        // A magnifier in the title bar, until it is pressed. Then the box has its place, and the list comes once something is typed.
        (Visibility, Visibility, bool) State() => (dialog.FindButton.Visibility, dialog.FindBox.Visibility, dialog.IsListing);
        Assert.Equal((Visibility.Visible, Visibility.Collapsed, false), State());
        Views.Click(dialog.FindButton);
        look.Lay();
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, false), State());
        Assert.Equal(280, dialog.FindBox.ActualWidth);
        double hint = dialog.FindHint.TranslatePoint(new Point(), dialog.FindBox).X;
        dialog.FindInput.Text = "clock";
        look.Lay();
        double word = dialog.FindInput.TranslatePoint(dialog.FindInput.GetRectFromCharacterIndex(0).TopLeft, dialog.FindBox).X;
        Assert.True(Math.Abs(word - hint) <= 1, $"The hint starts at {hint:0.0}, and what is typed over it at {word:0.0}.");
        Assert.Equal((Visibility.Collapsed, Visibility.Visible, true), State());
        Assert.Equal(Visibility.Visible, dialog.TabsScroll.Visibility);
        Assert.Equal("Clock, Date and time", Found()[0]);
        Assert.True(dialog.FindKey(Key.Enter));
        look.Settle(100);
        Assert.Equal(("Date and time", "clock"), (Open(dialog), dialog.Settings.Part));
        Assert.Equal((Visibility.Visible, Visibility.Collapsed, false), State());

        // A single setting, by a word on it. It is brought into view and framed for a moment.
        dialog.OpenFind();
        Assert.Equal("", dialog.FindInput.Text);
        dialog.FindInput.Text = "repeat speed";
        look.Lay();
        Assert.Equal("Repeat speed, Keyboard", Found()[0]);
        dialog.FindInput.Text = "killer icons";
        Assert.Equal("Killer icons, General", Found()[0]);
        dialog.FindInput.Text = "until the pointer";
        look.Lay();
        Assert.True(dialog.FindKey(Key.Enter));
        look.Settle(100);
        Assert.Equal(("Taskbar", "taskbarlook"), (Open(dialog), dialog.Settings.Part));
        Assert.Same(dialog.TaskbarAutoHide, SpotMark.Around);
        double at = Under(dialog, dialog.TaskbarAutoHide);
        Assert.True(at >= 0 && at + dialog.TaskbarAutoHide.ActualHeight <= dialog.Settings.View.ViewportHeight + 1, $"The setting is {at:0} under the top.");

        // Escape and Tab put the box away, with whatever is in it. After that the keys are the window's.
        foreach (var key in new[] { Key.Escape, Key.Tab })
        {
            dialog.OpenFind();
            dialog.FindInput.Text = "clock";
            Assert.True(dialog.FindKey(key));
            look.Lay();
            Assert.Equal((Visibility.Visible, Visibility.Collapsed, false), State());
            Assert.False(dialog.FindKey(key));
            Assert.False(dialog.FindKey(Key.Enter));
        }

        // The arrows and the page keys go through what was found, and stop at both ends.
        dialog.OpenFind();
        Assert.True(dialog.FindKey(Key.Enter));   // with nothing typed it doesn't close the window
        Assert.Equal(Visibility.Visible, dialog.FindBox.Visibility);
        dialog.FindInput.Text = "a";
        int Chosen() => dialog.FoundList.Children.OfType<Button>().ToList().FindIndex(row => true.Equals(row.Tag));
        Assert.True(Found().Length > 6, "Too little is found for this.");
        foreach (var (key, row) in new[] { (Key.Up, 0), (Key.Down, 1), (Key.PageDown, 6), (Key.Up, 5), (Key.PageUp, 0) })
        {
            Assert.True(dialog.FindKey(key));
            Assert.Equal((key, row), (key, Chosen()));
            // The page under a result is fainter than its name, but not in the chosen row, whose color is only just readable on it.
            Assert.All(dialog.FoundList.Children.OfType<Button>(), one =>
                Assert.All(MenuBarTabBlendScenario.Descendants<TextBlock>((DependencyObject)one.Content).Where(text => text.FontSize == 11), page => Assert.Equal(true.Equals(one.Tag), page.Opacity == 1)));
        }
        dialog.FindInput.Text = "";
        Assert.False(dialog.IsListing);

        dialog.FindInput.Text = "qqqqq";
        Assert.Empty(Found());
        Assert.Equal((true, "No matching settings"), (dialog.IsListing, dialog.FoundList.Children.OfType<TextBlock>().Single().Text));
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

    // The box stands in the title bar between the window's name and its Close button, in every language at the least width too,
    // and the list under it ends inside the window. The tabs start where their page does, with nothing left over them.
    internal static void TitleBar()
    {
        foreach (var theme in new[] { Theme.Dark, Theme.SE98, Theme.TrashPolka })
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            foreach (double width in new[] { 640.0, 760 })
                foreach (Locale locale in Enum.GetValues(typeof(Locale)))
                {
                    LocaleManager.Apply(locale);
                    dialog.Width = width;
                    look.Lay();
                    string where = $"{theme}, {locale}, {width:0}";
                    Rect button = Place(dialog.FindButton), close = Place(dialog.FindClose), bar = Place(dialog.TitleBand);
                    Assert.True(button.Right <= close.Left && button.Top >= bar.Top && button.Bottom <= bar.Bottom, $"{where}: the magnifier is at {button}, the X at {close}, the bar {bar}.");
                    Assert.True(Math.Abs(Middle(button) - Middle(close)) <= 0.5, $"{where}: the magnifier isn't level with the X.");
                    dialog.OpenFind();
                    dialog.FindInput.Text = "a";
                    look.Lay();
                    Rect box = Place(dialog.FindBox), name = Place(dialog.TitleParts);
                    Assert.True(box.Left >= name.Right + 8 && box.Right <= Place(dialog.FindClose).Left - 6, $"{where}: the box is at {box}, the name ends at {name.Right:0}, the X starts at {close.Left:0}.");
                    Assert.True(box.Width is >= 150 and <= 280 && box.Top >= bar.Top && box.Bottom <= bar.Bottom, $"{where}: the box is at {box} in {bar}.");
                    // The list is as wide as the box it hangs from, and a name too long for it goes on in a second line.
                    look.LayList();
                    Assert.Equal((where, box.Width), (where, dialog.FindCard.ActualWidth));
                    Assert.All(MenuBarTabBlendScenario.Descendants<TextBlock>(dialog.FoundList).Where(text => text.FontFamily.Source.IndexOf("MDL2", StringComparison.Ordinal) < 0), text =>
                        Assert.True(text.TextTrimming == TextTrimming.None && text.TextWrapping == TextWrapping.Wrap, $"{where}: {text.Text} may be cut off."));
                    dialog.CloseFind(goBack: false);
                    look.Lay();
                    Assert.Equal((where, close), (where, Place(dialog.FindClose)));
                    Assert.Equal((where, Place(dialog.SettingsPane).Top), (where, Place(dialog.TabsScroll).Top));
                }
            LocaleManager.Apply(Locale.EnUS);
            look.Close();

            Rect Place(FrameworkElement part) => part.TransformToAncestor((Visual)dialog.Content).TransformBounds(new Rect(part.RenderSize));
            static double Middle(Rect place) => (place.Top + place.Bottom) / 2;
        }
    }

    // While the first tab is open, one straight line is the top edge of the tab and of its page, with no step and no corner
    // between them. Otherwise, and once the tabs are scrolled, the page has its corner.
    internal static void FirstTab()
    {
        foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            var dialog = Dialog(out var look);
            dialog.Resources["GrainOpacity"] = 0.0;
            var root = (FrameworkElement)dialog.Content;
            var tab = dialog.SettingsTabs.Children.OfType<RadioButton>().First();
            look.Settle(50);
            look.Settle(50);   // the first layout asks for the open tab to come into view
            Point at = tab.TransformToAncestor(root).Transform(new Point()), page = dialog.SettingsPane.TransformToAncestor(root).Transform(new Point());
            Assert.Equal((theme, page.Y), (theme, at.Y));

            const int Across = 60;   // from the middle of the tab to well inside the page
            var pixels = new byte[Across * 3 * 4];
            Views.Picture(root).CopyPixels(new Int32Rect((int)page.X - Across / 2, (int)page.Y, Across, 3), pixels, Across * 4, 0);
            foreach (int row in new[] { 0, 1, 2 })
                Assert.True(Enumerable.Range(0, Across).All(x => Enumerable.Range(0, 3).All(part => Math.Abs(pixels[(row * Across + x) * 4 + part] - pixels[row * Across * 4 + part]) <= 2)),
                    $"{theme}: row {row} of the top edge is {string.Join(" ", Enumerable.Range(0, Across).Select(x => pixels[(row * Across + x) * 4 + 1]))}.");

            double corner = theme == Theme.SE98 ? 0 : 8;
            Assert.Equal((theme, 0.0), (theme, dialog.SettingsPane.CornerRadius.TopLeft));
            // The corner is read while it scrolls. Once it has changed, WPF lays out the window too, and one that was never shown
            // gives the tabs all the room they want, so there is nothing left to scroll.
            double? scrolled = null;
            dialog.TabsScroll.ScrollChanged += (_, e) => { if (e.VerticalOffset == 20) scrolled = dialog.SettingsPane.CornerRadius.TopLeft; };
            dialog.TabsScroll.ScrollToVerticalOffset(20);
            dialog.TabsScroll.UpdateLayout();
            Assert.Equal((theme, corner), (theme, scrolled));
            look.Settle(50);
            Assert.Equal((theme, 0.0, 0.0), (theme, dialog.TabsScroll.VerticalOffset, dialog.SettingsPane.CornerRadius.TopLeft));
            dialog.Open("network");
            look.Settle(50);
            Assert.Equal((theme, "network", corner), (theme, dialog.Settings.Part, dialog.SettingsPane.CornerRadius.TopLeft));
            look.Close();
        }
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
            dialog.OpenFind();
            dialog.FindInput.Text = "hours";
            look.Settle(100);
            look.SaveWithList($"sidebar-find-{theme}".ToLowerInvariant());
            Assert.True(dialog.FindKey(Key.Enter));
            look.Settle(100);
            look.Save($"sidebar-found-{theme}".ToLowerInvariant());
            look.Close();
        }
    }
}

public static class SettingsFindPictureScenario
{
    public static void Run()
    {
        string[] wanted = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS 100 760 640").Split(' ');
        var theme = (Theme)Enum.Parse(typeof(Theme), wanted[0]);
        double Number(int at) => double.Parse(wanted[at], CultureInfo.InvariantCulture);
        double scale = Number(2) / 100;
        SettingsSidebarScenario.With(() =>
        {
            LayoutDirection.Install();
            LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), wanted[1]));
            ThemeManager.LoadDict(theme, Accent.Blue);
            using var pc = new PretendPc();
            var look = new SettingsLook("general");
            var dialog = look.Dialog;
            dialog.FlowDirection = LayoutDirection.Current;   // a window takes it as it opens, and this one never does
            PretendPc.FillOwn(dialog);
            if (scale != 1) VisualTreeHelper.SetRootDpi((FrameworkElement)dialog.Content, new DpiScale(scale, scale));
            (dialog.Width, dialog.Height) = (Number(3), Number(4));
            dialog.Settings.Refresh();
            look.Settle(350);
            foreach (string? typed in new[] { null, "", "a", (string)Application.Current.FindResource("Str_Taskbar_PartClock"), "qqqq" })
            {
                if (typed != null) dialog.OpenFind();
                dialog.FindInput.Text = typed ?? "";
                look.Settle(100);
                string state = typed switch { null => "closed", "" => "open", "a" => "many", "qqqq" => "none", _ => "few" };
                look.SaveWithList($"{state}-{string.Join("-", wanted)}".ToLowerInvariant(), scale);
            }
            look.Close();
        });
    }
}
