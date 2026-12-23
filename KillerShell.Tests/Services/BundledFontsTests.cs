using System;
using System.Collections;
using System.Globalization;
using System.IO.Packaging;
using System.Linq;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Terminal;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>WPF keeps four font faces open and reopens the rest as they are needed. Reopening a font that is built
    /// into the app used to leave a stream behind for good, and every reopening walked all of them, so a window left on
    /// the Performance page for days had no time left for the keyboard.</summary>
    public sealed class BundledFontsTests
    {
        [Fact]
        public Task RedrawingText_LeavesNoFontStreamsBehind()
            => RuntimeComponentProcess.Run(nameof(BundledFontsScenario));
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class BundledFontsScenario
    {
        private static readonly string[] BuiltIn =
            ["killersansui-regular.ttf", "killersans-regular.ttf", "lacquer-regular.ttf", "punktype.ttf", "killerglyphs.ttf", "KillerGlyphs.ttf"];

        public static void Run()
        {
            RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // what the app itself does before any text
            var app = RuntimeComponentProcess.StartApplication();
            try
            {
                var fonts = new[]
                {
                    ThemeManager.KillerSansUiStack, ThemeManager.KillerSansTitleStack, ThemeManager.LacquerHeadingStack,
                    (FontFamily)app.Resources["WordmarkFont"], new FontFamily("Segoe UI"), new FontFamily("Consolas"),
                };
                for (int round = 0; round < 200; round++)
                    foreach (var font in fonts)
                    {
                        var text = new TextBlock { FontFamily = font, Text = round.ToString(CultureInfo.InvariantCulture) + " MB" };
                        text.Measure(new Size(400, 100));
                        Assert.True(text.DesiredSize.Width > 0);
                    }

                new TerminalControl(TerminalSkin.Default).Close();   // opens the terminal's own symbol font
                Assert.Equal("", TerminalControl.FallbackStatus);

                string held =string.Join(", ", BuiltIn.Select(name => name + ": " + StreamsHeld(name)));
                Assert.True(BuiltIn.All(name => StreamsHeld(name) == 0), held);
            }
            finally { app.Shutdown(); }
        }

        /// <summary>How many streams WPF still holds for a font built into the app, under both of the addresses the
        /// font stacks use.</summary>
        private static int StreamsHeld(string font)
        {
            var packages = typeof(FontFamily).Assembly.GetType("MS.Internal.IO.Packaging.PreloadedPackages", throwOnError: true)!;
            var package = (Package)packages.GetMethod("GetPackage", BindingFlags.Static | BindingFlags.NonPublic, null, [typeof(Uri)], null)!
                .Invoke(null, [new Uri("application:///")])!;
            var streams = typeof(PackagePart).GetField("_requestedStreams", BindingFlags.Instance | BindingFlags.NonPublic)!;
            return new[] { "/KillerShell;component/Fonts/", "/Fonts/" }
                .Select(folder => new Uri(folder + font, UriKind.Relative))
                .Where(package.PartExists)
                .Sum(uri => ((ICollection?)streams.GetValue(package.GetPart(uri)))?.Count ?? 0);
        }
    }
}
