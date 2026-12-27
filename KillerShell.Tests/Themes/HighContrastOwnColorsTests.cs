using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Media;
using KillerFamily.Accessibility;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Themes
{
    /// <summary>With a Windows contrast theme on, the colors only KillerShell has become the contrast theme's too: the red of
    /// an error, the bar over an admin tool, and the word in an administrator window's title.</summary>
    public sealed class HighContrastOwnColorsTests
    {
        [Fact]
        public Task TheAppsOwnColorsFollowTheContrastTheme() => RuntimeComponentProcess.Run(nameof(HighContrastOwnColorsScenario));
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class HighContrastOwnColorsScenario
    {
        public static void Run()
        {
            RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // what every KillerShell process runs first
            var app = RuntimeComponentProcess.StartApplication();
            try
            {
                var wrong = new List<string>();
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    var before = Colors(app);
                    foreach (bool white in new[] { true, false })
                    {
                        Color window = white ? System.Windows.Media.Colors.White : System.Windows.Media.Colors.Black;
                        Color text = white ? System.Windows.Media.Colors.Black : System.Windows.Media.Colors.White;
                        HighContrastResources.Refresh(true, new SolidColorBrush(window), new SolidColorBrush(text), Brushes.Navy, Brushes.Yellow);
                        string where = theme + (white ? " on white: " : " on black: ");
                        var now = Colors(app);
                        if (now["MenuDangerBrush"] != text) wrong.Add(where + "an error is " + now["MenuDangerBrush"]);
                        if (now["ToolBarBrush"] != window) wrong.Add(where + "a tool's bar is " + now["ToolBarBrush"]);
                        if (now["ElevatedTagBrush"] != text) wrong.Add(where + "the administrator word is " + now["ElevatedTagBrush"]);
                        HighContrastResources.Refresh(false, Brushes.White, Brushes.Black, Brushes.Navy, Brushes.Yellow);
                    }
                    var after = Colors(app);
                    foreach (var color in before)
                        if (after[color.Key] != color.Value) wrong.Add(theme + ": " + color.Key + " didn't come back");
                }
                Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
            }
            finally { app.Shutdown(); }
        }

        private static Dictionary<string, Color> Colors(System.Windows.Application app)
        {
            var colors = new Dictionary<string, Color>();
            foreach (string key in new[] { "MenuDangerBrush", "ToolBarBrush", "ElevatedTagBrush" })
                colors[key] = app.FindResource(key) is SolidColorBrush solid ? solid.Color : default;
            return colors;
        }
    }
}
