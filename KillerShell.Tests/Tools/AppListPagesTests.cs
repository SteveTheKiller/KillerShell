using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class AppListPagesTests
{
    [Fact]
    public Task TheStartupAndDefaultAppsPagesListWhatWindowsHas() => RuntimeComponentProcess.Run(nameof(AppListPagesScenario), 120000);
}

public static class AppListPagesScenario
{
    public static void Run()
    {
        IReadOnlyList<StartupApp> startup = [];
        StartupPage.Source = () => startup;
        DefaultAppsPage.Source = () => [new("http", "Browser (Beta)"), new("mailto", ""), new(".pdf", "KillerPDF", "", [new("Other reader", "Other.pdf", "ms-settings:defaultapps?registeredAppMachine=Other")]),
            new(".jpg", "Photos"), new(".mp3", "Media Player", AppId: "Microsoft.Windows.Explorer"), new(".mp4", "Media Player"), new(".txt", "Notepad", System.Environment.SystemDirectory + "\\notepad.exe"), new(".zip", "Explorer")];
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("startup");
        var dialog = MainWindow.PcSettingsWindow!;
        var settings = dialog.Settings;
        ShellWindowFixture.PumpUntil(() => Says("Str_About_None"));
        string system = Environment.SystemDirectory;
        startup =
        [
            new("Chat (Beta)", "\"C:\\Users\\me\\AppData\\Local\\Chat\\chat.exe\" --background --a-long-switch-that-goes-on", StartupPlace.UserRun, "Chat"),
            new("Notes", system + "\\notepad.exe", StartupPlace.UserFolder, "Notes.lnk", true, system + "\\notepad.exe"),
            new("Windows Security notification icon", "%windir%\\system32\\SecurityHealthSystray.exe", StartupPlace.MachineRun, "SecurityHealth", false, system + "\\charmap.exe"),
        ];
        var switched = new System.Collections.Concurrent.ConcurrentQueue<(string, bool)>();
        bool accepts = true;
        StartupPage.Switch = (app, on) =>
        {
            switched.Enqueue((app.Entry, on));
            if (accepts) startup = [.. startup.Select(one => one.Entry == app.Entry ? one with { On = on } : one)];
            return accepts;
        };
        settings.Page.Refresh();
        var table = MenuBarTabBlendScenario.Descendants<DataGrid>(settings.Page).Single();
        ShellWindowFixture.PumpUntil(() => Checks().Length == 3);
        Assert.Equal([("Chat (Beta)", true), ("Notes", true), ("Windows Security notification icon", false)],
            Checks().Select(check => (UIElementAutomationPeer.CreatePeerForElement(check).GetName(), check.IsChecked == true)));
        Assert.True(Says("Str_Pc_ThisAccount") && Says("Str_Pc_AllUsers") && Says("Str_Pc_StartupNote") && !Says("Str_About_None"));

        // A program is turned off in place. One Windows refuses stays as it was and says so.
        Views.Pump(200);
        Press(Checks()[1]);
        ShellWindowFixture.PumpUntil(() => Checks()[1].IsChecked == false);
        accepts = false;
        Press(Checks()[2]);
        ShellWindowFixture.PumpUntil(() => dialog.Message == MainWindow.LocStatic("Str_Assoc_Failed"));
        Assert.Equal([("Notes.lnk", false), ("SecurityHealth", true)], switched);
        Assert.False(Checks()[2].IsChecked);
        accepts = true;

        // Two quick presses turn a program off and back on, not off twice.
        Press(Checks()[0]);
        Press(Checks()[0]);
        ShellWindowFixture.PumpUntil(() => switched.Count == 4);
        Assert.Equal([("Chat", false), ("Chat", true)], switched.Skip(2));
        ShellWindowFixture.PumpUntil(() => Checks()[0].IsChecked == true && dialog.Message == MainWindow.LocStatic("Str_Status_Ready"));

        // A service that throws is shown as a refusal and leaves the window running.
        var answers = StartupPage.Switch;
        StartupPage.Switch = (_, _) => throw new InvalidOperationException("The service is gone.");
        Press(Checks()[1]);
        ShellWindowFixture.PumpUntil(() => dialog.Message == MainWindow.LocStatic("Str_Assoc_Failed"));
        Views.Pump(300);
        StartupPage.Switch = answers;

        // The card has the same actions, and no folder to open for a program that isn't there.
        var page = (StartupPage)settings.Page;
        var card = page.CardFor((StartupPage.Row)table.Items[1]);
        Assert.Equal(["on", "location", "copy"], Views.Commands(card));
        Views.Show(card, window, "startup-card");
        var gone = page.CardFor((StartupPage.Row)table.Items[0]);
        Assert.Equal((true, false, false), (Views.Tile(gone, "on").IsEnabled, Views.Tile(gone, "location").IsEnabled, Views.Tile(gone, "copy").IsEnabled));
        Look("startup");

        // The folder opens beside the settings, which stay open.
        var before = window.Pane.Active;
        var link = MenuBarTabBlendScenario.Descendants<TextBlock>(table).SelectMany(text => text.Inlines.OfType<System.Windows.Documents.Hyperlink>()).ElementAt(1);
        link.DoClick();
        ShellWindowFixture.PumpUntil(() => window.Pane.Active != before && string.Equals(window.Pane.Active!.CurrentFolder, system, StringComparison.OrdinalIgnoreCase));
        Assert.NotNull(MainWindow.PcSettingsWindow);

        var opened = new List<string>();
        DefaultAppsPage.OpenPage = opened.Add;
        window.OpenPcSettings("apps");
        ShellWindowFixture.PumpUntil(() => PowerPageScenario.Boxes(settings.Page).Count() == 8);
        Assert.Equal([("Web links", "Browser (Beta)"), ("Email links", "No app chosen"), ("PDF", "KillerPDF"), ("Pictures", "Photos"), ("Music", "Media Player"), ("Videos", "Media Player"), ("Text files", "Notepad"), ("ZIP", "Explorer")],
            PowerPageScenario.Boxes(settings.Page).Select(box => (UIElementAutomationPeer.CreatePeerForElement(box).GetName(), Plain(PowerPageScenario.Chosen(box)))));

        // An app with only an ID, as a Store app has, shows the icon the Start menu has for it.
        Assert.Equal(["Music", "Text files"], PowerPageScenario.Boxes(settings.Page).Where(box => ((Grid)box.Parent).Children.OfType<Image>().Single().Source != null)
            .Select(box => UIElementAutomationPeer.CreatePeerForElement(box).GetName()));

        // A choice opens that app's page in Windows Settings, and the box keeps showing what Windows uses.
        var pdf = PowerPageScenario.Box(settings.Page, "Default.pdf")!;
        pdf.SelectedIndex = 1;
        Assert.Equal(["ms-settings:defaultapps?registeredAppMachine=Other"], opened);
        Assert.Equal(0, pdf.SelectedIndex);
        Look("apps");

        void Look(string name)
        {
            foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
                (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
            {
                LocaleManager.Apply(locale);
                ThemeManager.Apply(theme);
                window.RelocalizeDynamicUi();
                Views.Pump(400);
                Views.Save((FrameworkElement)dialog.Content, $"{name}-{locale}-{theme}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Dark);
            window.RelocalizeDynamicUi();
            dialog.Width = dialog.MinWidth;
            Views.Pump(400);
            Views.Save((FrameworkElement)dialog.Content, name + "-narrow");
            // Every column fits the narrowest window, the boxes in the first one whole.
            if (name == "startup")
                Assert.True(table.Columns.Where(column => column.Visibility == Visibility.Visible).Sum(column => column.ActualWidth) <= table.ActualWidth && table.Columns[0].ActualWidth >= 64,
                    $"{string.Join(", ", table.Columns.Select(column => column.ActualWidth))} in {table.ActualWidth}");
            dialog.Width = 1000;
            Views.Pump(200);
        }

        CheckBox[] Checks() => [.. MenuBarTabBlendScenario.Descendants<CheckBox>(settings.Page).OrderBy(check => check.TranslatePoint(new Point(), settings.Page).Y)];
        void Press(CheckBox check) => ((System.Windows.Automation.Provider.IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(check).GetPattern(PatternInterface.Toggle)).Toggle();
        string Plain(string text) => new([.. text.Where(c => c < 0x2000 || c > 0x206F)]);
        bool Says(string key) => MenuBarTabBlendScenario.Descendants<TextBlock>(settings.Page).Any(text => text.IsVisible && text.Text == MainWindow.LocStatic(key));    }
}
