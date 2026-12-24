using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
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
}

public static class SettingsSidebarScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            Names();
            Wifi();
            LatePage();
            Search();
            Fits();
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
        Assert.Equal(("General", Visibility.Visible, Visibility.Collapsed), (Open(dialog), dialog.ClearDataButton.Visibility, dialog.WindowsButton.Visibility));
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

    // With its usual size the window shows every tab, in every language and in 98SE's font too.
    private static void Fits()
    {
        foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
        {
            ThemeManager.Apply(theme);   // a new language loads the current theme again
            var dialog = Dialog(out var look);
            foreach (Locale locale in Enum.GetValues(typeof(Locale)))
            {
                LocaleManager.Apply(locale);
                look.Lay();
                look.Lay();
                Assert.True(dialog.TabsScroll.ScrollableHeight < 1, $"{theme}, {locale}: {dialog.TabsScroll.ScrollableHeight:0} of the tabs are out of view, in {dialog.TabsScroll.ViewportHeight:0} with headings of "
                    + string.Join(", ", dialog.SettingsTabs.Children.OfType<FrameworkElement>().Select(one => one.ActualHeight).Distinct()));
            }
            LocaleManager.Apply(Locale.EnUS);
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE")))
            {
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
            }
            look.Close();
        }
    }
}
