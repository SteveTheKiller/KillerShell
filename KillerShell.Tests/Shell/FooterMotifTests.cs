using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    /// <summary>
    /// Trash Polka: the footer sits on the window's Chrome ink. A footer that only paints FooterBackgroundBrush cuts the
    /// hexagons and dots off at its top edge and reads as a flat black bar, so it joins the same Chrome piece, pinned to
    /// the window, on the same base color, and restores its own brush under every other theme.
    /// </summary>
    public sealed class FooterMotifTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
        private static readonly XNamespace Icons = "clr-namespace:KillerShell.Controls";

        [Fact]
        public void FooterCarriesTheWindowsChromeInk()
        {
            var main = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var footer = main.Descendants().Single(e => e.Name.LocalName == "Grid" && (string?)e.Attribute(X + "Name") == "FooterLayout").Parent!;
            Assert.Equal("Border", footer.Name.LocalName);

            var window = main.Descendants().First(e => (string?)e.Attribute(Icons + "ThemeMotif.BaseBrush") == "BackgroundBrush");
            Assert.Equal("Chrome", (string?)window.Attribute(Icons + "ThemeMotif.Part"));

            Assert.Equal("Chrome", (string?)footer.Attribute(Icons + "ThemeMotif.Part"));
            Assert.Equal("FooterBackgroundBrush", (string?)footer.Attribute(Icons + "ThemeMotif.BaseBrush"));
        }

        [Fact]
        public void TrashPolkaFooterBaseMatchesTheWindowBase()
        {
            var theme = XDocument.Load(Path.Combine(Root(), "Themes", "TrashPolka.xaml"));
            string Color(string key) => (string)theme.Descendants().Single(e => e.Name.LocalName == "SolidColorBrush"
                && (string?)e.Attribute(X + "Key") == key).Attribute("Color")!;
            static string Opaque(string c) => (c.Length == 9 ? "#" + c.Substring(3) : c).ToUpperInvariant();

            Assert.Equal(Opaque(Color("BackgroundBrush")), Opaque(Color("FooterBackgroundBrush")));
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        }
    }
}
