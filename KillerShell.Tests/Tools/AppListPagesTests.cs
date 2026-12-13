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
        DefaultAppsPage.Source = () => [new("http", "Browser (Beta)"), new("mailto", ""), new(".pdf", "KillerPDF"), new(".jpg", "Photos"), new(".mp3", "Media Player"), new(".mp4", "Media Player"), new(".txt", "Notepad")];
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("startup");
        var settings = window.Pane.Active!.PcSettings!;
        ShellWindowFixture.PumpUntil(() => Says("Str_About_None"));
        Assert.Empty(Values());
        Assert.False(Says("Str_Pc_ThisAccount"));
        startup =
        [
            new("Chat (Beta)", "\"C:\\Users\\me\\AppData\\Local\\Chat\\chat.exe\" --background --a-long-switch-that-goes-on --and-on --until-it-wraps", false),
            new("Notes", "C:\\Program Files\\Notes\\notes.exe", false),
            new("Windows Security notification icon", "%windir%\\system32\\SecurityHealthSystray.exe", true),
        ];
        settings.Page.Refresh();
        ShellWindowFixture.PumpUntil(() => Values().Count() == 3);
        Assert.True(Says("Str_Pc_ThisAccount"));
        Assert.True(Says("Str_Pc_AllUsers"));
        Assert.True(Says("Str_Pc_StartupNote"));
        Assert.Equal(startup.Select(app => (app.Name, app.Command)), Values().Select(NameAndText));
        Look("startup");

        window.OpenPcSettings("apps");
        ShellWindowFixture.PumpUntil(() => Values().Count() == 7);
        Assert.Equal([("Web links", "Browser (Beta)"), ("Email links", "No app chosen"), ("PDF", "KillerPDF"), ("Pictures", "Photos"), ("Music", "Media Player"), ("Videos", "Media Player"), ("Text files", "Notepad")],
            Values().Select(NameAndText));
        Assert.All(Values(), value => Assert.True(value.IsReadOnly));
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
                Views.Save((FrameworkElement)window.Content, $"{name}-{locale}-{theme}".ToLowerInvariant());
            }
            LocaleManager.Apply(Locale.EnUS);
            ThemeManager.Apply(Theme.Dark);
            window.RelocalizeDynamicUi();
            window.Width = window.MinWidth;
            Views.Pump(400);
            Views.Save((FrameworkElement)window.Content, name + "-narrow");
            window.Width = 1000;
            Views.Pump(200);
        }

        IEnumerable<TextBox> Values() => MenuBarTabBlendScenario.Descendants<TextBox>(settings.Page).Where(value => value.IsVisible);
        bool Says(string key) => MenuBarTabBlendScenario.Descendants<TextBlock>(settings.Page).Any(text => text.IsVisible && text.Text == MainWindow.LocStatic(key));
        (string, string) NameAndText(TextBox value) => (UIElementAutomationPeer.CreatePeerForElement(value).GetName(), value.Text);
    }
}
