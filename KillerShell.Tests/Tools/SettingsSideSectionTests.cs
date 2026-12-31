using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The headings down the side of Settings, which fold the tabs under them.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class SettingsSideSectionTests
{
    [Fact]
    public Task ASectionFoldsAndIsRememberedAndOpensForAPageInIt() => RuntimeComponentProcess.Run(nameof(SideSectionScenario), 240000);
}

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SettingsSideKeyTests
{
    [Fact]
    public Task TheKeyboardReachesTheHeadingsAndFoldsThem() => RuntimeComponentProcess.Run(nameof(SideKeyScenario), 240000);
}

public static class SideSectionScenario
{
    private static readonly Dictionary<string, string> Kept = [];

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        ThemeManager.GetSetting = key => Kept.TryGetValue(key, out var value) ? value : null;
        ThemeManager.SetSetting = (key, value) => Kept[key] = value;
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            Folds();
            Words();
            Pictures();
        }
        finally { app.Shutdown(); }
    }

    private static void Folds()
    {
        var look = Tall("general", out double high);
        Assert.Equal(["Connections", "Desktop", "Hardware", "Apps", "This PC"], look.Dialog.Sides.Select(side => side.Heading.Words.Text));
        Assert.All(look.Dialog.Sides, side => Assert.Equal(ExpandCollapseState.Expanded, State(side)));
        Assert.Equal(21, look.Dialog.Tabs.Count(tab => tab.ActualHeight == 30));
        Assert.True(look.Dialog.TabsScroll.ScrollableHeight < 1);

        // Folded: its tabs are gone, the window is as high as it was, and it stays so in the next window.
        Fold(look, "Hardware", false);
        Assert.Equal((ExpandCollapseState.Collapsed, high, 14), (State(Side(look, "Hardware")), look.Dialog.Height, look.Dialog.Tabs.Count(Seen)));
        look.Close();
        look = Tall("general", out double again);
        Assert.Equal((ExpandCollapseState.Collapsed, ExpandCollapseState.Expanded, high), (State(Side(look, "Hardware")), State(Side(look, "Desktop")), again));

        // The open page stays, and so does its tab, alone under the heading, until a page in another section opens.
        look.Dialog.Open("taskbar");
        look.Lay();
        Fold(look, "Desktop", false);
        string Left(string name) => string.Join(", ", MenuBarTabBlendScenario.Descendants<RadioButton>(Side(look, name)).Where(Seen).Select(tab => tab.Content));
        Assert.Equal(("taskbar", "Taskbar", "", 11), (look.Dialog.Settings.Part, Left("Desktop"), Left("Hardware"), look.Dialog.Tabs.Count(Seen)));
        look.Dialog.Tabs.Single(tab => (string)tab.Content == "About this PC").IsChecked = true;
        look.Lay();
        Assert.Equal(("about", "", 10), (look.Dialog.Settings.Part, Left("Desktop"), look.Dialog.Tabs.Count(Seen)));

        // A link or the search opens the section again, for now.
        string before = Kept[FoldSection.Setting];
        look.Dialog.Open("taskbar");
        look.Lay();
        Assert.Equal((ExpandCollapseState.Expanded, before), (State(Side(look, "Desktop")), Kept[FoldSection.Setting]));
        look.Dialog.OpenFind();
        look.Dialog.FindInput.Text = "repeat speed";
        look.Lay();
        Assert.True(look.Dialog.FindKey(Key.Enter));
        look.Settle(100);
        Assert.Equal(("keyboard", ExpandCollapseState.Expanded), (look.Dialog.Settings.Part, State(Side(look, "Hardware"))));
        // From the same page too, whose tab was folded away meanwhile.
        Fold(look, "Hardware", false);
        look.Dialog.Open("keyboard");
        look.Lay();
        Assert.Equal(ExpandCollapseState.Expanded, State(Side(look, "Hardware")));
        look.Close();
    }

    // A heading is larger than the tabs and begins left of them, with its triangle at the middle of its letters. None is cut in any language.
    private static void Words()
    {
        Kept.Clear();
        foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
        {
            bool classic = theme == Theme.SE98;
            ThemeManager.Apply(theme);
            var look = Tall("general", out _);
            foreach (Locale locale in Enum.GetValues(typeof(Locale)))
            {
                LocaleManager.Apply(locale);
                look.Lay();
                look.Lay();
                foreach (var side in look.Dialog.Sides)
                {
                    var heading = side.Heading;
                    string where = $"{theme}, {locale}, {heading.Words.Text}";
                    Rect words = heading.Words.TransformToAncestor(heading).TransformBounds(new Rect(heading.Words.RenderSize));
                    Assert.True(words.Left >= 0 && words.Right <= heading.ActualWidth && words.Bottom <= heading.ActualHeight, $"{where}: {words} in {heading.RenderSize}.");
                    Assert.True(Math.Abs((words.Top + words.Bottom) / 2 - heading.ActualHeight / 2) <= 1, $"{where}: {words} isn't in the middle of {heading.ActualHeight}.");
                    Assert.Equal((where, classic ? (16.0, 28.0) : (18.0, 34.0)), (where, (heading.Words.FontSize, heading.ActualHeight)));
                    Assert.True(heading.Words.ToolTip == null, $"{where} is cut at {heading.Words.ActualWidth}.");
                    Assert.Contains(classic ? "Microsoft Sans Serif" : "Killer Sans", heading.Words.FontFamily.Source);

                    // The triangle, the heading's words and the tabs' words begin further in one after the other.
                    Rect mark = heading.Mark.TransformToAncestor(side).TransformBounds(new Rect(heading.Mark.RenderSize));
                    double word = heading.Words.TransformToAncestor(side).Transform(new Point()).X;
                    var tab = MenuBarTabBlendScenario.Descendants<RadioButton>(side).First();
                    var name = MenuBarTabBlendScenario.Descendants<TextBlock>(tab).Last(text => text.Text == (string)tab.Content);
                    double under = name.TransformToAncestor(side).Transform(new Point()).X;
                    Assert.True(mark.Left is >= 0 and <= 6 && word - mark.Left is >= 16 and <= 22 && under - word is >= 8 and <= 16, $"{where}: {mark.Left}, {word}, {under}.");

                    // The middle of a capital, from the font's own outline.
                    var capital = new FormattedText("H", System.Globalization.CultureInfo.InvariantCulture, FlowDirection.LeftToRight,
                        new Typeface(heading.Words.FontFamily, FontStyles.Normal, heading.Words.FontWeight, FontStretches.Normal), heading.Words.FontSize, Brushes.Black, 1).BuildGeometry(new Point()).Bounds;
                    double middle = heading.Words.TransformToAncestor(side).Transform(new Point()).Y + heading.Words.BaselineOffset - capital.Height / 2;
                    Assert.True(Math.Abs((mark.Top + mark.Bottom) / 2 - middle) <= 0.6, $"{where}: {mark}, {middle}, {words}, {capital}, {heading.Words.BaselineOffset}.");
                }
                Assert.All(look.Dialog.Tabs, tab => Assert.Equal((theme, locale, classic ? 26.0 : 30), (theme, locale, tab.ActualHeight)));
            }
            LocaleManager.Apply(Locale.EnUS);
            look.Lay();

            // One that is far too long ends in dots and has its words in a tooltip.
            var first = look.Dialog.Sides.First().Heading;
            double line = first.Words.ActualHeight;
            first.Words.Text = "Connections to everything else in this house";
            look.Lay();
            look.Lay();
            Assert.Equal((first.Words.Text, line, true), (first.Words.ToolTip, first.Words.ActualHeight, first.Words.ActualWidth <= 240));
            first.Words.Text = "Connections";
            look.Lay();
            look.Lay();
            Assert.Null(first.Words.ToolTip);
            look.Close();
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void Pictures()
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) return;
        foreach (var (theme, locale) in new[] { (Theme.Dark, Locale.EnUS), (Theme.Light, Locale.EnUS), (Theme.SE98, Locale.EnUS), (Theme.Dark, Locale.Ar) })
        {
            ThemeManager.Apply(theme);
            LocaleManager.Apply(locale);
            Kept.Clear();
            string name = $"side-{theme}-{locale}-".ToLowerInvariant();
            var look = Tall("taskbar", out _);
            look.Dialog.FlowDirection = LayoutDirection.Current;
            PretendPc.FillOwn(look.Dialog);
            look.Settle(400);
            look.Save(name + "open");
            look.Dialog.Sides.ElementAt(0).Heading.Choose(false);
            look.Dialog.Sides.ElementAt(2).Heading.Choose(false);
            look.Settle(400);
            look.Save(name + "two");
            look.Dialog.Sides.ElementAt(1).Heading.Choose(false);
            look.Settle(400);
            look.Save(name + "in");
            // No pointer is over a window that isn't shown, so the first heading gets the hover's face by hand.
            var over = look.Dialog.Sides.First().Heading;
            ((Border)over.Template.FindName("Face", over)).SetResourceReference(Border.BackgroundProperty, "RowHoverBrush");
            look.Save(name + "hover");
            look.Close();
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    private static SettingsLook Tall(string page, out double high)
    {
        var look = new SettingsLook(page);
        look.Dialog.OpenTall(1032);   // on a screen of 1920x1080
        look.Settle(100);
        high = look.Dialog.Height;
        return look;
    }

    private static SideSection Side(SettingsLook look, string name) => look.Dialog.Sides.Single(side => side.Heading.Words.Text == name);

    private static IExpandCollapseProvider Provider(SideSection side)
        => (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(side.Heading).GetPattern(PatternInterface.ExpandCollapse);

    private static ExpandCollapseState State(SideSection side) => Provider(side).ExpandCollapseState;

    private static void Fold(SettingsLook look, string name, bool open)
    {
        if (open) Provider(Side(look, name)).Expand();
        else Provider(Side(look, name)).Collapse();
        look.Settle(50);
    }

    // Without a window nothing counts as visible, so what folds it is asked.
    private static bool Seen(RadioButton tab)
    {
        for (DependencyObject? at = tab; at != null; at = VisualTreeHelper.GetParent(at)) if (at is FoldBody { Visibility: Visibility.Collapsed }) return false;
        return true;
    }
}

/// <summary>A window with the keyboard in the sidebar.</summary>
public static class SideKeyScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        ThemeManager.Apply(Theme.Dark);
        foreach (var locale in new[] { Locale.EnUS, Locale.Ar })
        {
            LocaleManager.Apply(locale);
            var dialog = new AppSettingsDialog();
            dialog.Open("general");
            dialog.OpenTall(1032);
            dialog.Show();
            try
            {
                Views.Pump(400);
                var side = dialog.Sides.First();
                bool Open() => side.Heading.IsChecked == true;
                Assert.True(dialog.Tabs.First().Focus());

                // The arrows go from General to the first heading and on to the tab under it, and from a folded one to the next heading.
                Press(Key.Down);
                On("Connections", "down from General");
                Press(Key.Down);
                On("Network", "down from the heading");
                Press(Key.Up);
                On("Connections", "up from Network");

                // Down from the top to the bottom and up again, every heading and tab gets its turn, with the open tab in the middle too.
                foreach (int open in new[] { 0, 3, 20 })
                {
                    dialog.Tabs.ElementAt(open).IsChecked = true;
                    Views.Pump(100);
                    dialog.Tabs.First().Focus();
                    List<object> down = [Keyboard.FocusedElement], up = [];
                    for (int k = 1; k < 26; k++) { Press(Key.Down); down.Add(Keyboard.FocusedElement); }
                    for (int k = 0; k < 26; k++) { up.Insert(0, Keyboard.FocusedElement); Press(Key.Up); }
                    string Names(IEnumerable<object> all) => string.Join(" ", all.Select(one => AutomationProperties.GetAutomationId((DependencyObject)one)));
                    Assert.Equal(26, down.Distinct().Count());
                    Assert.Equal(Names(down), Names(up));
                }
                dialog.Tabs.First().IsChecked = true;
                side.Heading.Focus();
                Views.Pump(100);
                void On(string automation, string step)
                {
                    var on = (DependencyObject)Keyboard.FocusedElement;
                    var expected = automation == "Network" ? (DependencyObject)dialog.Tabs.ElementAt(1) : side.Heading;
                    Assert.True(on == expected, $"{locale}, {step}: the keyboard is on {AutomationProperties.GetAutomationId(on)}.");
                }

                Key fold = locale == Locale.Ar ? Key.Right : Key.Left, unfold = locale == Locale.Ar ? Key.Left : Key.Right;
                foreach (var (key, open) in new[] { (fold, false), (fold, false), (unfold, true), (unfold, true), (Key.Enter, false), (Key.Enter, true), (Key.Space, false) })
                {
                    Press(key);
                    Assert.Equal((locale, key, open, true), (locale, key, Open(), dialog.IsVisible));
                    Assert.Same(side.Heading, Keyboard.FocusedElement);
                }
                Views.Pump(500);
                Press(Key.Down);
                Assert.Same(dialog.Sides.ElementAt(1).Heading, Keyboard.FocusedElement);
                Press(Key.Up);
                Press(Key.Tab);
                Assert.Same(dialog.Sides.ElementAt(1).Heading, Keyboard.FocusedElement);
                side.Heading.Choose(true);

                // With the open page's tab left in a folded section, the arrows go to it and past it, and not to the hidden ones.
                var desktop = dialog.Sides.ElementAt(1);
                var taskbar = dialog.Tabs.ElementAt(4);
                taskbar.IsChecked = true;
                desktop.Heading.Choose(false);
                Views.Pump(500);
                desktop.Heading.Focus();
                foreach (var next in new DependencyObject[] { taskbar, dialog.Sides.ElementAt(2).Heading })
                {
                    Press(Key.Down);
                    Assert.Equal(AutomationProperties.GetAutomationId(next), AutomationProperties.GetAutomationId((DependencyObject)Keyboard.FocusedElement));
                }
                Views.Save((FrameworkElement)dialog.Content, "side-window-" + locale);
                desktop.Heading.Choose(true);
            }
            finally { dialog.Close(); }
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void Press(Key key)
    {
        var on = (UIElement)Keyboard.FocusedElement;
        // WPF makes KeyDown and KeyUp out of these itself.
        foreach (var what in new[] { Keyboard.PreviewKeyDownEvent, Keyboard.PreviewKeyUpEvent })
            InputManager.Current.ProcessInput(new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(on), Environment.TickCount, key) { RoutedEvent = what });
        Views.Pump(60);
    }
}
