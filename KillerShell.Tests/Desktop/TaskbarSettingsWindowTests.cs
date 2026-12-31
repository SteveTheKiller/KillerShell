using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerFamily.Deployment;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TaskbarSettingsWindowTests
{
    [Fact]
    public Task TheTaskbarSectionFitsAndSavesWhatIsChosen()
        => RuntimeComponentProcess.Run(nameof(TaskbarSettingsScenario));

    [Fact]
    public Task TheTabsStandOnTheirPaneInEveryThemeAndLanguage()
        => RuntimeComponentProcess.Run(nameof(SettingsTabsScenario), 300000);
}

public static class SettingsTabsScenario
{
    public static void Run() => TaskbarSettingsScenario.CheckTabs();
}

/// <summary>
/// Settings with the taskbar on and three monitors connected, which is as tall as its Taskbar section gets. With
/// KILLERSHELL_UI_EVIDENCE set, each state is saved as a picture.
/// </summary>
public static class TaskbarSettingsScenario
{
    private const string Scratch = @"Software\KillerShellTests\TaskbarSettings";

    public static void Run()
    {
        // The taskbar counts as on, in a scratch Run key, and no taskbar starts.
        StartupRegistration.RunKeyPath = Scratch;
        string[] changed = [Desks.Setting, TrayLook.Setting, WindowsTaskbar.Setting, BarScreens.Setting, BarShortcut.Taskbar.Setting, BarShape.SizeSetting, BarShape.EdgeSetting, BarAccent.Setting, TaskGroups.Setting, BarShape.HidesSetting,
                BarShape.EachSetting, BarScreens.AllWindowsSetting, BarShape.NameOn(BarShape.EdgeSetting, "one"), BarShape.NameOn(BarShape.SizeSetting, "one"), BarShape.NameOn(BarShape.HidesSetting, "one"), BarShape.NameOn(BarShape.NamesSetting, "one"),
                BarShape.DateSetting, BarShape.TimeSetting, BarShape.ClockStyleSetting, BarShape.ClockFontSetting, BarShape.ClockColorSetting, BarShape.ClockSecondsSetting, BarShape.ClockSizeSetting,
                Motion.LevelSetting, Motion.SpeedSetting, BarShape.NamesSetting, .. UntilAsked,
                BarShape.OrderSetting, BarShape.DockSetting, BarShape.NameOn(BarShape.OrderSetting, "one"), BarShape.NameOn(BarShape.DockSetting, "one")];
        var before = changed.Select(name => (Name: name, Value: App.GetSetting(name))).ToArray();
        try
        {
            Assert.True(StartupRegistration.Set(DesktopSession.RunEntry, true, DesktopSession.KeeperArgument));
            BarScreens.Connected = () =>
            [
                Screen(1, 0, 3840, 2160, main: true), Screen(2, -2560, 2560, 1440), Screen(3, 3840, 2560, 1440),
            ];
            App.SetSetting(WindowsTaskbar.Setting, "0");
            App.SetSetting(Desks.Setting, "0");
            App.SetSetting(TrayLook.Setting, "0");
            App.SetSetting(BarScreens.Setting, "two|three");
            App.SetSetting(BarShortcut.Taskbar.Setting, "1");
            App.SetSetting(BarShape.SizeSetting, "48");
            App.SetSetting(BarShape.EdgeSetting, "Left");
            App.SetSetting(BarAccent.Setting, "Teal");
            App.SetSetting(TaskGroups.Setting, "1");
            App.SetSetting(BarShape.HidesSetting, "0");
            App.SetSetting(BarShape.EachSetting, "0");
            App.SetSetting(BarScreens.AllWindowsSetting, "0");
            foreach (string clock in new[] { BarShape.DateSetting, BarShape.TimeSetting, BarShape.ClockStyleSetting, BarShape.ClockFontSetting, BarShape.ClockColorSetting, BarShape.ClockSecondsSetting, BarShape.ClockSizeSetting })
                App.SetSetting(clock, "");
            foreach (string setting in UntilAsked) App.SetSetting(setting, "");
            App.SetSetting(Motion.LevelSetting, "");
            App.SetSetting(Motion.SpeedSetting, "");
            App.SetSetting(BarShape.OrderSetting, "");
            App.SetSetting(BarShape.DockSetting, "");
            App.SetSetting(BarShape.NamesSetting, "");   // the shapes below are read whole, names included

            using var fixture = new ShellWindowFixture();
            LayoutDirection.Install();
            foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.De, Theme.Light), (Locale.Ar, Theme.Dark), (Locale.RuRU, Theme.SE98),
                (Locale.HuHU, Theme.TrashPolka), (Locale.ItIT, Theme.Decay) })
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(theme);
                Open(fixture.Window, dialog => Check(dialog, $"settings-{locale}-{theme}".ToLowerInvariant()));
            }

            // A theme of one color has no accent to choose.
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Blood);
            Open(fixture.Window, dialog => Assert.Equal((Visibility.Collapsed, Visibility.Collapsed), (dialog.TaskbarSameAccent.Visibility, dialog.TaskbarAccents.Visibility)));

            ThemeManager.Apply(Theme.Dark);
            Open(fixture.Window, dialog =>
            {
                // Opening it chooses nothing.
                Assert.Equal(("48", "Left", "Teal"), (App.GetSetting(BarShape.SizeSetting), App.GetSetting(BarShape.EdgeSetting), App.GetSetting(BarAccent.Setting)));
                Assert.Equal(("", "", "", ""), (App.GetSetting(BarShape.ClockStyleSetting) ?? "", App.GetSetting(BarShape.ClockFontSetting) ?? "",
                    App.GetSetting(BarShape.ClockColorSetting) ?? "", App.GetSetting(BarShape.ClockSecondsSetting) ?? ""));

                // A clock face is saved as it is picked, and the preview shows it.
                dialog.TaskbarClockStyle.SelectedIndex = 2;
                dialog.TaskbarClockColor.SelectedIndex = 4;
                Assert.Equal((ClockFace.Led, "Yellow"), (App.GetSetting(BarShape.ClockStyleSetting), App.GetSetting(BarShape.ClockColorSetting)));
                LedDigits Digits() => Assert.IsType<LedDigits>(((Viewbox)dialog.TaskbarClockPreview.Child).Child);
                Digits();
                Assert.False(dialog.TaskbarClockFont.IsEnabled);   // LED draws its own digits
                // Medium is chosen until another size is, and the preview grows with the clock.
                Assert.Equal("", ((ComboBoxItem)dialog.TaskbarClockSize.SelectedItem).Tag);
                double medium = Digits().DigitHeight;
                dialog.TaskbarClockSize.SelectedIndex = 2;
                Assert.Equal("Large", App.GetSetting(BarShape.ClockSizeSetting));
                Assert.True(Digits().DigitHeight > medium, "The preview didn't grow with the clock.");
                dialog.TaskbarClockSize.SelectedIndex = 1;
                Assert.Equal("", App.GetSetting(BarShape.ClockSizeSetting));
                dialog.TaskbarClockStyle.SelectedIndex = 0;
                dialog.TaskbarClockColor.SelectedIndex = 0;

                // Animations: full motion at the usual speed until something else is picked, and a pick takes hold here
                // at once, without waiting for the saved setting to come back around.
                Assert.Equal((Motion.Full, 1d, MainWindow.SpeedText(1)), (((ComboBoxItem)dialog.MotionLevel.SelectedItem).Tag, dialog.MotionSpeed.Value, dialog.MotionSpeedValue.Text));
                dialog.MotionLevel.SelectedIndex = 1;
                Assert.Equal((Motion.Subtle, 0d), (App.GetSetting(Motion.LevelSetting), Anim.Travel));
                dialog.MotionSpeed.Value = 1.5;
                Assert.Equal(("1.5", 1.5, MainWindow.SpeedText(1.5)), (App.GetSetting(Motion.SpeedSetting), Anim.Speed, dialog.MotionSpeedValue.Text));
                dialog.MotionLevel.SelectedIndex = 2;
                Assert.Equal((Motion.Off, false, false), (App.GetSetting(Motion.LevelSetting), Anim.Enabled, dialog.MotionSpeed.IsEnabled));
                dialog.MotionLevel.SelectedIndex = 0;
                Assert.Equal((Motion.Full, 1d, true), (App.GetSetting(Motion.LevelSetting), Anim.Travel, dialog.MotionSpeed.IsEnabled));

                dialog.TaskbarSize.Value = 64;
                dialog.TaskbarEdge.SelectedIndex = 1;
                Assert.Equal(("64", "Top"), (App.GetSetting(BarShape.SizeSetting), App.GetSetting(BarShape.EdgeSetting)));

                // The style, and the order with the buttons beside it: Start goes to the far end and back, and they gray there.
                static void Click(Button button) => button.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal((0, "", ""), (dialog.TaskbarDock.SelectedIndex, App.GetSetting(BarShape.DockSetting), App.GetSetting(BarShape.OrderSetting)));
                dialog.TaskbarDock.SelectedIndex = 1;
                Assert.Equal("1", App.GetSetting(BarShape.DockSetting));
                Assert.Equal((false, true), (dialog.TaskbarPartBack.IsEnabled, dialog.TaskbarPartOn.IsEnabled));
                for (int i = 0; i < 3; i++) Click(dialog.TaskbarPartOn);
                Assert.Equal(("Apps,Tray,Clock,Start", true, false), (App.GetSetting(BarShape.OrderSetting), dialog.TaskbarPartBack.IsEnabled, dialog.TaskbarPartOn.IsEnabled));
                dialog.Open("taskbarlook");
                dialog.UpdateLayout();
                Save(dialog, "settings-layout");
                for (int i = 0; i < 3; i++) Click(dialog.TaskbarPartBack);
                dialog.TaskbarDock.SelectedIndex = 0;
                Assert.Equal((BarShape.UsualOrder, "0"), (App.GetSetting(BarShape.OrderSetting), App.GetSetting(BarShape.DockSetting)));

                var dots = dialog.TaskbarAccents.Children.OfType<Button>().ToArray();
                Assert.Equal(["Teal"], dots.Where(IsOn).Select(AutomationProperties.GetName));
                dots[0].RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal((App.GetSetting(BarAccent.Setting), 1), (AutomationProperties.GetName(dots.Single(IsOn)), dots.Count(IsOn)));
                dialog.TaskbarSameAccent.IsChecked = true;
                Assert.Equal(("", Visibility.Collapsed), (App.GetSetting(BarAccent.Setting), dialog.TaskbarAccents.Visibility));
                dialog.TaskbarSameAccent.IsChecked = false;
                Assert.Equal((ThemeManager.AccentChoiceFor(Theme.Dark).ToString(), Visibility.Visible), (App.GetSetting(BarAccent.Setting), dialog.TaskbarAccents.Visibility));

                // Ticked without a click, as Narrator does it.
                var boxes = dialog.TaskbarScreens.Children.OfType<CheckBox>().ToArray();
                Assert.Equal([false, true, true], boxes.Select(b => b.IsChecked));
                // No bar on the main monitor yet, and the note says that's why the box is gray.
                Assert.Equal((false, Visibility.Visible), (dialog.TaskbarHideWindows.IsEnabled, dialog.TaskbarHideNote.Visibility));
                boxes[0].SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                Assert.Equal("two|three|one", App.GetSetting(BarScreens.Setting));

                Assert.Equal((true, Visibility.Collapsed), (dialog.TaskbarHideWindows.IsEnabled, dialog.TaskbarHideNote.Visibility));
                Saves(dialog.TaskbarHideWindows, () => App.GetSetting(WindowsTaskbar.Setting) == "1");
                dialog.TaskbarHideWindows.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                dialog.TaskbarEdge.SelectedIndex = 1;
                boxes[1].SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                Assert.Equal("three|one", App.GetSetting(BarScreens.Setting));

                Assert.Equal((true, false), (dialog.TaskbarGroup.IsChecked, dialog.TaskbarAutoHide.IsChecked));
                dialog.TaskbarGroup.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                dialog.TaskbarAutoHide.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                Assert.Equal(("0", "1"), (App.GetSetting(TaskGroups.Setting), App.GetSetting(BarShape.HidesSetting)));
                Saves(dialog.DesktopBox, () => App.GetSetting(Desks.Setting) == "1");
                Saves(dialog.TaskbarTray, () => App.GetSetting(TrayLook.Setting) == "1");
                Assert.Equal((false, false), (dialog.TaskbarWinKey.IsChecked, dialog.TaskbarWinR.IsChecked));   // Windows keeps its keys until asked
                Saves(dialog.TaskbarWinKey, () => App.GetSetting(WinKeys.MenuSetting) == "1");
                Saves(dialog.TaskbarWinR, () => App.GetSetting(WinKeys.RunSetting) == "1");
                Assert.Equal((0, 2), (dialog.TaskbarMenuPlace.SelectedIndex, dialog.TaskbarMenuPlace.Items.Count));   // beside the taskbar until asked
                dialog.TaskbarMenuPlace.SelectedIndex = 1;
                Assert.Equal(KillerSearch.Center, App.GetSetting(KillerSearch.PlaceSetting));
                Saves(dialog.TaskbarWinApps, () => App.GetSetting(WinKeys.AppsSetting) == "1");
                foreach (var (box, setting) in new[] { (dialog.TaskbarAltTab, SwitchKeys.AltTabSetting), (dialog.TaskbarWinTab, SwitchKeys.WinTabSetting) })
                {
                    Assert.Equal((0, 3), (box.SelectedIndex, box.Items.Count));   // Windows' own until asked
                    box.SelectedIndex = 1;
                    Assert.Equal(Switcher.Flow, App.GetSetting(setting));
                    box.SelectedIndex = 2;
                    Assert.Equal(Switcher.InGrid, App.GetSetting(setting));
                }
                Saves(dialog.TaskbarAllWindows,() => App.GetSetting(BarScreens.AllWindowsSetting) == "1");

                // A shape for each monitor. The bars on "three" and "one" are ticked now, and the first of those is picked.
                Assert.Equal((true, Visibility.Collapsed), (dialog.TaskbarSameEverywhere.IsChecked, dialog.TaskbarWhich.Visibility));
                dialog.TaskbarSameEverywhere.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                Assert.Equal((Visibility.Visible, 3), (dialog.TaskbarWhich.Visibility, dialog.TaskbarWhich.Items.Count));
                dialog.TaskbarWhich.SelectedIndex = 0;
                Assert.Equal((64d, 1), (dialog.TaskbarSize.Value, dialog.TaskbarEdge.SelectedIndex));   // still the shared ones
                dialog.TaskbarEdge.SelectedIndex = 3;
                dialog.TaskbarSize.Value = 40;
                dialog.TaskbarAutoHide.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                dialog.TaskbarNames.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, false);
                Assert.Equal((new BarShape(BarEdge.Right, 40) { Names = false }, new BarShape(BarEdge.Top, 64, Hides: true)),
                    (BarShape.Read(App.GetSetting, "one"), BarShape.Read(App.GetSetting, "two")));
                dialog.Open("taskbarlook");
                dialog.UpdateLayout();
                Save(dialog, "settings-each");
                dialog.TaskbarWhich.SelectedIndex = 1;
                Assert.Equal((64d, 1, true), (dialog.TaskbarSize.Value, dialog.TaskbarEdge.SelectedIndex, dialog.TaskbarAutoHide.IsChecked));
                dialog.TaskbarSameEverywhere.SetCurrentValue(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, true);
                Assert.Equal(("Top", Visibility.Collapsed), (App.GetSetting(BarShape.EdgeSetting), dialog.TaskbarWhich.Visibility));
            });

            // Every other box saves without a click too, both ways. App.OnStartup is what normally connects these two.
            var saved = new System.Collections.Generic.Dictionary<string, string>();
            string? Saved(string name) => saved.TryGetValue(name, out string value) ? value : null;
            var (get, set) = (ThemeManager.GetSetting, ThemeManager.SetSetting);
            ThemeManager.GetSetting = Saved;
            ThemeManager.SetSetting = (name, value) => saved[name] = value;
            try
            {
                Open(fixture.Window, dialog =>
                {
                    Assert.Empty(saved);   // opening it chooses nothing
                    Saves(dialog.ConfirmFolderDeleteBox, () => Saved("ConfirmFolderDelete") != "0");
                    Saves(dialog.StartupUpdateCheckBox, () => Saved("CheckForUpdatesOnStartup") != "0");
                    Saves(dialog.WhatsNewBox, () => Saved("ShowWhatsNew") != "0");
                    Saves(dialog.StartWithWindowsBox, () => StartupRegistration.IsEnabled("KillerShell"));
                });
            }
            finally { (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set); }

            // Another program has the shortcut, so nothing names it.
            App.SetSetting(BarShortcut.Taskbar.Setting, "0");
            Open(fixture.Window, dialog =>
            {
                Assert.Equal(Visibility.Collapsed, dialog.TaskbarNote.Visibility);
                Assert.Equal("", AutomationProperties.GetHelpText(dialog.TaskbarBox));
            });

            // Off, its options stay where they were, gray.
            Assert.True(StartupRegistration.Set(DesktopSession.RunEntry, false, DesktopSession.KeeperArgument));
            Open(fixture.Window, dialog =>
            {
                dialog.Open("taskbar");
                dialog.UpdateLayout();
                Save(dialog, "settings-off");
                Assert.Equal((false, false, Visibility.Visible), (dialog.TaskbarBox.IsChecked, dialog.TaskbarEdge.IsEnabled, dialog.TaskbarLook.Visibility));
                Assert.Equal(3, dialog.TaskbarScreens.Children.Count);
            });
        }
        finally
        {
            foreach (var (name, value) in before) Put(name, value);
            Registry.CurrentUser.DeleteSubKeyTree(Scratch, throwOnMissingSubKey: false);
        }
    }

    internal static void CheckTabs()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        // The open tab and its pane are one surface in every theme.
        foreach (Theme theme in Enum.GetValues(typeof(Theme)))
        {
            LocaleManager.Apply(theme == Theme.Cyanotic ? Locale.Ar : Locale.EnUS);
            ThemeManager.Apply(theme);
            Open(fixture.Window, dialog => CheckJoins(dialog, "join-" + theme.ToString().ToLowerInvariant()));
        }

        // The tabs leave the pane its room in every language, in the family's font and in 98SE's, and none gets lower than 24.
        LocaleManager.Apply(Locale.EnUS);
        foreach (Theme theme in new[] { Theme.Dark, Theme.SE98 })
        {
            ThemeManager.Apply(theme);
            Open(fixture.Window, dialog =>
            {
                foreach (Locale locale in Enum.GetValues(typeof(Locale)))
                {
                    LocaleManager.Apply(locale);
                    dialog.UpdateLayout();
                    // The tabs stand down the left and widen for long names; the page beside them keeps room for its rows.
                    Assert.True(dialog.SettingsPane.ActualWidth >= 400,
                        $"{locale}, {theme}: the tabs are {dialog.SettingsTabs.ActualWidth:0} wide, leaving a page of {dialog.SettingsPane.ActualWidth:0}.");
                    Assert.All(dialog.SettingsTabs.Children.OfType<RadioButton>(), tab => Assert.InRange(tab.ActualHeight, AppSettingsDialog.LowTabHeight, AppSettingsDialog.TabHeight));
                }
            });
        }
    }

    /// <summary>
    /// The tabs stand down the pane's left side: its left line runs beside the closed tabs and breaks beside the open one.
    /// It is looked at without grain, which is noise on purpose, and at the display scales in use.
    /// </summary>
    private static void CheckJoins(AppSettingsDialog dialog, string name)
    {
        // Measured inside the content and moved by its margin: right to left, the window mirrors it and the picture doesn't.
        var root = (FrameworkElement)dialog.Content;
        Point offset = new(root.Margin.Left, root.Margin.Top);
        var tabs = dialog.SettingsTabs.Children.OfType<RadioButton>().ToArray();
        Assert.Equal(SettingsMap.Entries.Count(), tabs.Length);
        bool inked = ThemeManager.Current == Theme.TrashPolka;   // its picture changes from row to row by itself
        // The first and the last tab, some between them, and ones right under a heading.
        foreach (int at in new[] { 0, 1, 3, 4, 8, 14, 17, 20 })
        {
            var open = tabs[at];
            open.IsChecked = true;
            Settle(dialog);
            Save(dialog, name + "-" + at);
            dialog.Resources["GrainOpacity"] = 0.0;
            dialog.Resources["TabMarkerBrush"] = Brushes.Transparent;   // the paper under the open tab's stroke, which ends close to the pane
            dialog.UpdateLayout();
            foreach (double scale in new[] { 1, 1.1, 1.25 })
            {
                var picture = Picture(dialog, scale);
                if (scale > 1) Write(picture, $"{name}-{at}-{scale * 100:0}");
                int line = (int)Math.Round((Left(dialog.SettingsPane, root) + offset.X) * scale), face = line + (int)(5 * scale);
                double above = dialog.TabsScroll.VerticalOffset, below = dialog.TabsScroll.ScrollableHeight - above;
                foreach (var tab in tabs)
                {
                    // One that is scrolled away or fading has no edge to look at. The open one never is.
                    double from = Top(tab, dialog.TabsScroll);
                    if (tab != open && (from < (above > 0.5 ? SidebarEdgeFade.Reach : 0) || from + tab.ActualHeight > dialog.TabsScroll.ViewportHeight - (below > 0.5 ? SidebarEdgeFade.Reach : 0))) continue;
                    Rect box = tab.TransformToAncestor(root).TransformBounds(new Rect(tab.RenderSize));
                    // Rows clear of the tab's own top and bottom outline.
                    int middle = (int)((offset.Y + box.Top + box.Height / 2) * scale);
                    // Beside a closed tab the edge may round over a column, so the look starts on the background left of it.
                    int first = tab == open ? line : line - 2;
                    int step = Enumerable.Range(middle - 7, 14).Max(y => Enumerable.Range(first, face - first)
                        .Max(x => Distance(Pixel(picture, x, y), Pixel(picture, face, y))));
                    string state = $"{name}, {open.Content} open, {scale:P0}";
                    // Off 100% a picture drawn off screen blends edges that a window snaps to whole pixels, and the pane's is a light one.
                    int seam = scale > 1 ? 12 : 3;
                    if (inked && tab == open)
                    {
                        // The artwork crosses the join and may draw its own line along it, so the tab is held against the
                        // page's own artwork in the tab's last columns, clear of its title. Both are pinned to the window.
                        seam = 12;
                        var page = PageUnderTabs(dialog, scale);
                        step = Enumerable.Range(middle - 6, 12).Max(y => Enumerable.Range(line - 3, 3)
                            .Max(x => Distance(Pixel(picture, x, y), Pixel(page, x, y))));
                    }
                    if (tab == open) Assert.True(step <= seam, $"{state}: a step of {step} where the open tab meets the pane.");
                    else if (!inked && scale == 1) Assert.True(step > 5, $"{state}: only a step of {step} beside {tab.Content}, so the pane has no edge there.");
                }
            }
            dialog.Resources.Remove("GrainOpacity");
            dialog.Resources.Remove("TabMarkerBrush");
        }
    }

    /// <summary>Laid out, with Trash Polka's artwork, which is put together on another thread, painted.</summary>
    private static void Settle(Window dialog)
    {
        dialog.UpdateLayout();
        do
        {
            dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
            ThemeMotif.FinishComposes();
            dialog.Dispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
        } while (ThemeMotif.ComposesPending > 0);
    }

    /// <summary>The page drawn bare, stretched under the hidden tabs, so its own artwork shows where the open tab stands.</summary>
    private static BitmapSource PageUnderTabs(AppSettingsDialog dialog, double scale)
    {
        var tabs = (UIElement)dialog.TabsScroll.Parent;
        var pages = new FrameworkElement[] { dialog.Body };
        var shown = pages.Select(page => page.Visibility).ToArray();
        tabs.Visibility = Visibility.Hidden;
        foreach (var page in pages) page.Visibility = Visibility.Hidden;
        Grid.SetColumn(dialog.SettingsPane, 0);
        Grid.SetColumnSpan(dialog.SettingsPane, 2);
        try
        {
            Settle(dialog);
            return Picture(dialog, scale);
        }
        finally
        {
            Grid.SetColumn(dialog.SettingsPane, 1);
            Grid.SetColumnSpan(dialog.SettingsPane, 1);
            for (int i = 0; i < pages.Length; i++) pages[i].Visibility = shown[i];
            tabs.Visibility = Visibility.Visible;
            Settle(dialog);
        }
    }

    private static int Distance(Color a, Color b) => Math.Max(Math.Abs(a.R - b.R), Math.Max(Math.Abs(a.G - b.G), Math.Abs(a.B - b.B)));

    private static Color Pixel(BitmapSource picture, int x, int y)
    {
        var bytes = new byte[4];
        picture.CopyPixels(new Int32Rect(x, y, 1, 1), bytes, 4, 0);
        return Color.FromRgb(bytes[2], bytes[1], bytes[0]);
    }

    private static void Check(AppSettingsDialog dialog, string name)
    {
        // Every page keeps the window's size, shows its own parts alone and fits across the window.
        var size = new Size(dialog.ActualWidth, dialog.ActualHeight);
        var body = dialog.SettingsBody;
        var parts = new (string Id, FrameworkElement Page)[] { ("associations", dialog.AssociationsPage), ("taskbar", dialog.TaskbarPage), ("taskbarlook", dialog.BarLookPage),
            ("clock", dialog.ClockPage), ("animations", dialog.MotionPage), ("general", dialog.GeneralPage) };
        Assert.True(dialog.GeneralPage.IsVisible, name + ": it opens on General.");
        foreach (var (id, page) in parts)
        {
            dialog.Open(id);
            dialog.UpdateLayout();
            Save(dialog, name + "-" + id);
            Assert.Equal((name, id, size), (name, id, new Size(dialog.ActualWidth, dialog.ActualHeight)));
            // A folded part isn't visible, and the one asked for never is folded.
            Assert.All(parts.Where(part => part.Page.IsVisible), part => Assert.Contains(part.Id, dialog.Settings.Entry!.Parts));
            Assert.True(page.IsVisible && page.ActualWidth <= dialog.Settings.View.ViewportWidth, name + ": the page runs off the window.");
            Assert.True(Bottom(dialog.SettingsPane, body) <= Top(dialog.SettingsFoot, body), name + ": the pane reaches the buttons.");
            if (page == dialog.BarLookPage) Assert.True(dialog.TaskbarSize.ActualWidth >= 60, name + ": no room left to drag the size.");
            if (page == dialog.TaskbarPage)
                foreach (CheckBox box in dialog.TaskbarScreens.Children)
                    Assert.True(box.ActualHeight >= box.DesiredSize.Height - 0.5 && box.ActualWidth > 0, name + ": a monitor's row is cut off.");
        }
        // It fits a small laptop's screen, whatever the pages hold.
        Assert.True(size.Height <= SystemParameters.WorkArea.Height, $"{name}: the window is {size.Height:0} tall.");
        bool accents = ThemeManager.SupportsAccents(ThemeManager.Current);
        Assert.Equal((name, 3, accents ? 8 : 0), (name, dialog.TaskbarScreens.Children.Count, dialog.TaskbarAccents.Children.Count));
        Assert.True(Bottom(dialog.ClearDataButton, body) <= body.ActualHeight + 0.5, name + ": the window cuts off its foot.");
    }

    /// <summary>Toggled the way a screen reader does it, which raises no Click.</summary>
    private static void Saves(CheckBox box, Func<bool> saved)
    {
        var toggle = (System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(box)
            .GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle);
        bool start = saved();
        Assert.Equal((box.Name, (bool?)start), (box.Name, box.IsChecked));
        foreach (bool expected in new[] { !start, start })
        {
            toggle.Toggle();
            Assert.Equal((box.Name, expected, (bool?)expected), (box.Name, saved(), box.IsChecked));
        }
    }

    /// <summary>As a screen reader is told.</summary>
    internal static bool IsOn(Button dot)
        => ((System.Windows.Automation.Provider.IToggleProvider)System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(dot)
            .GetPattern(System.Windows.Automation.Peers.PatternInterface.Toggle)).ToggleState == ToggleState.On;

    private static double Top(FrameworkElement part, Visual within) => part.TransformToAncestor(within).Transform(new Point()).Y;
    private static double Left(FrameworkElement part, Visual within) => part.TransformToAncestor(within).TransformBounds(new Rect(part.RenderSize)).Left;
    private static double Bottom(FrameworkElement part, Visual within) => Top(part, within) + part.ActualHeight;

    private static DesktopNative.Screen Screen(int number, int left, int width, int height, bool main = false)
    {
        var bounds = new DesktopNative.Rect { Left = left, Top = 0, Right = left + width, Bottom = height };
        return new DesktopNative.Screen(new IntPtr(number), @"\\.\DISPLAY9" + number, new[] { "one", "two", "three" }[number - 1], bounds, bounds, main);
    }

    /// <summary>Opens Settings as the gear does, looks at it and closes it.</summary>
    internal static void Open(MainWindow window, Action<AppSettingsDialog> look)
    {
        window.ShowAppSettings();
        var dialog = MainWindow.PcSettingsWindow!;
        try
        {
            ShellWindowFixture.PumpUntil(() => dialog.IsLoaded);
            dialog.UpdateLayout();
            look(dialog);
        }
        finally { dialog.Close(); }
        ShellWindowFixture.PumpUntil(() => MainWindow.PcSettingsWindow == null);   // it fades out first
    }

    internal static void Save(Window dialog, string name)
    {
        var picture = Picture(dialog, 1);
        Write(dialog.FlowDirection == FlowDirection.RightToLeft ? new TransformedBitmap(picture, new ScaleTransform(-1, 1)) : picture, name);
    }

    private static BitmapSource Picture(Window dialog, double scale)
    {
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(dialog.ActualWidth * scale), (int)Math.Ceiling(dialog.ActualHeight * scale),
            96 * scale, 96 * scale, PixelFormats.Pbgra32);
        bitmap.Render((FrameworkElement)dialog.Content);
        return bitmap;
    }

    private static void Write(BitmapSource picture, string name)
    {
        string? directory = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
        if (string.IsNullOrEmpty(directory)) return;
        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(picture));
        Directory.CreateDirectory(directory);
        using var file = File.Create(Path.Combine(directory, name + ".png"));
        encoder.Save(file);
    }

    /// <summary>What Windows keeps until it is asked for. This writes to the settings of whoever runs it, so all of them
    /// are put back.</summary>
    private static readonly string[] UntilAsked = [KillerSearch.PlaceSetting, SwitchKeys.AltTabSetting, SwitchKeys.WinTabSetting, WinKeys.MenuSetting, WinKeys.RunSetting, WinKeys.AppsSetting];

    private static void Put(string name, string? value)
    {
        if (value != null) { App.SetSetting(name, value); return; }
        using var key = Registry.CurrentUser.OpenSubKey(App.RegKey, writable: true);
        key?.DeleteValue(name, throwOnMissingValue: false);
    }
}
