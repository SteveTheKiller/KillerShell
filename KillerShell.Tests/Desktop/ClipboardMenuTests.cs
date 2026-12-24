using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Desktop
{
    /// <summary>The ways to the clipboard history: its shortcut, and the KillerShell menu.</summary>
    public sealed class ClipboardMenuTests
    {
        private sealed class Keys : IHotKeys
        {
            internal readonly List<string> Calls = [];
            internal readonly Dictionary<string, string> Settings = [];
            internal bool Free { get; set; } = true;

            public bool Take(int id, char key)
            {
                Calls.Add("take " + id + key);
                return Free;
            }

            public void Give(int id) => Calls.Add("give " + id);
            public string? Read(string setting) => Settings.TryGetValue(setting, out string value) ? value : null;

            public void Save(string setting, string value)
            {
                Calls.Add("save " + value);
                Settings[setting] = value;
            }
        }

        private static MSG Pressed(int id) => new() { message = 0x312, wParam = new IntPtr(id) };

        // The bar asks again at every change of a setting. Windows refuses a shortcut to the program that has it already, and
        // Settings would say that another one has it.
        [Fact]
        public void AShortcutIsTakenOnceAndSaidOnce()
        {
            var keys = new Keys();
            var shortcut = new BarShortcut('V', 3, "ClipboardShortcut", keys);
            shortcut.Claim();
            shortcut.Claim();
            Assert.Equal(["take 3V", "save 1"], keys.Calls);
            Assert.True(shortcut.Works(held: true));

            shortcut.Release();
            shortcut.Release();
            shortcut.Claim();
            Assert.Equal(["give 3", "take 3V"], keys.Calls.Skip(2));
        }

        [Fact]
        public void OneThatIsTakenIsTriedAgainAndSaysSoOnce()
        {
            var keys = new Keys { Free = false };
            var shortcut = new BarShortcut('V', 3, "ClipboardShortcut", keys);
            shortcut.Claim();
            shortcut.Claim();
            Assert.Equal(["take 3V", "save 0", "take 3V"], keys.Calls);
            Assert.False(shortcut.Works(held: true));
            keys.Free = true;
            shortcut.Claim();
            Assert.True(shortcut.Works(held: true));
        }

        [Fact]
        public void WithoutTheBarATrySaysWhetherItWouldWork()
        {
            var keys = new Keys();
            var shortcut = new BarShortcut('V', 3, "ClipboardShortcut", keys);
            Assert.True(shortcut.Works(held: false));
            Assert.Equal(["take 4V", "give 4"], keys.Calls);
            keys.Free = false;
            Assert.False(shortcut.Works(held: false));
        }

        [Fact]
        public void EachShortcutHearsOnlyItsOwnKey()
        {
            Assert.Equal((true, false), (BarShortcut.Taskbar.IsPressed(Pressed(1)), BarShortcut.Taskbar.IsPressed(Pressed(3))));
            Assert.Equal((false, true), (BarShortcut.Clipboard.IsPressed(Pressed(1)), BarShortcut.Clipboard.IsPressed(Pressed(3))));
            Assert.False(BarShortcut.Clipboard.IsPressed(new MSG { message = 0x100, wParam = new IntPtr(3) }));
        }

        // Opened over the menu, the history would otherwise paste into the menu's search box.
        [Fact]
        public void ThePopupInFrontPassesOnTheWindowBehindIt()
        {
            (IntPtr Popup, IntPtr Before)[] popups = [(new(10), new(20)), (new(20), new(30))];
            Assert.Equal(new IntPtr(5), SearchPopup.Behind(new(5), popups));
            Assert.Equal(new IntPtr(30), SearchPopup.Behind(new(20), popups));
            Assert.Equal(new IntPtr(30), SearchPopup.Behind(new(10), popups));
            Assert.Equal(new IntPtr(10), SearchPopup.Behind(new(10), [(new(10), new(20)), (new(20), new(10))]));   // and always ends
        }

        [Fact]
        public async System.Threading.Tasks.Task TheMenuOpensTheHistoryWhileItIsOn() => await RuntimeComponentProcess.Run(nameof(ClipboardMenuScenario), 60000);
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class ClipboardMenuScenario
    {
        public static void Run()
        {
            System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
            var app = RuntimeComponentProcess.StartApplication();
            try
            {
                ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
                bool on = false;
                var opened = new List<DesktopNative.Rect>();
                var sources = new LauncherSources(Clipboard: () => on ? (screen, _) => opened.Add(screen) : null);
                foreach (bool center in new[] { true, false })
                {
                    on = false;
                    var menu = new MenuConnectionsScenario.Menu(center, sources: sources);
                    Assert.Equal(Visibility.Collapsed, menu.Tiles("LauncherRailClipboard").Single().Visibility);
                    Assert.Empty(menu.Tiles("Launcher_clipboard"));
                    Assert.DoesNotContain(menu.Find("clipboard"), line => line.Row.Tool?.Id == "clipboard");

                    on = true;
                    menu.Find("");
                    menu.Fill();
                    var button = menu.Tiles("LauncherRailClipboard").Single();
                    Assert.Equal((Visibility.Visible, "Clipboard history"), (button.Visibility, AutomationProperties.GetName(button)));
                    button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Equal((1, 1920), (opened.Count, opened[0].Right));
                    Assert.Equal(center ? 0 : 1, menu.Tiles("Launcher_clipboard").Count);
                    Assert.Equal("clipboard", menu.Find("clipboard").First().Row.Tool?.Id);
                    Assert.Equal("clipboard", menu.Find("copied").First().Row.Tool?.Id);
                    opened.Clear();

                    // Its tooltip says which keys open it too: the ones Windows gave, or Win+V once that was asked for.
                    foreach (var (given, winV, keys) in new[] { ("1", "0", " (Win+Alt+V)"), ("0", "0", ""), ("0", "1", " (Win+V)"), ("1", "1", " (Win+V)") })
                    {
                        MenuConnectionsScenario.Set(BarShortcut.Clipboard.Setting, given);
                        MenuConnectionsScenario.Set(ClipSettings.WinVSetting, winV);
                        menu.Fill();
                        Assert.Equal(("Clipboard history" + keys, "Clipboard history"), (button.ToolTip, AutomationProperties.GetName(button)));
                    }
                    menu.Leave();
                }

                // Where nothing offers it, as in the tests of the menu, there is none.
                var without = new MenuConnectionsScenario.Menu(center: false);
                Assert.Equal(Visibility.Collapsed, without.Tiles("LauncherRailClipboard").Single().Visibility);
                without.Leave();

                // Beside the bar the tools stand three across, or two where a word is too long for that, as in German.
                on = true;
                foreach (var (theme, locale, across) in new[] { (Theme.Dark, Locale.EnUS, 3), (Theme.SE98, Locale.EnUS, 3), (Theme.Dark, Locale.De, 2), (Theme.SE98, Locale.De, 2), (Theme.SE98, Locale.HuHU, 2) })
                {
                    ThemeManager.LoadDict(theme, Accent.Blue);
                    LocaleManager.Apply(locale);
                    var menu = new MenuConnectionsScenario.Menu(center: false, sources: sources);
                    menu.Lay();
                    var clipboard = menu.Tiles("Launcher_clipboard").Single();
                    var tools = (UniformGrid)clipboard.Parent;
                    Assert.True(across == tools.Columns, $"{theme}, {locale}: {tools.Columns} across");
                    foreach (var tile in tools.Children.OfType<Button>())
                        foreach (string word in AutomationProperties.GetName(tile).Split(' '))
                        {
                            var alone = new TextBlock { Text = word, FontFamily = tile.FontFamily, FontSize = tile.FontSize };
                            alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                            Assert.True(alone.DesiredSize.Width <= tile.ActualWidth - 10 || word.Contains("-"), $"{theme}, {locale}: {word} is {alone.DesiredSize.Width:0} wide on a tile of {tile.ActualWidth:0}");
                        }
                    menu.Leave();
                }
            }
            finally { app.Shutdown(); }
        }
    }
}
