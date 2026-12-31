using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    public sealed class KeyboardFocusRingStyleTests
    {
        // A style that sets FocusVisualStyle to null switches the family keyboard ring off for every
        // control that uses it (the rail, the folder tree, check rows, toolbar buttons and the danger
        // close button) once the style is applied again, as it is on a theme change. WPF only draws
        // FocusVisualStyle for keyboard focus, so leaving it to the family ring keeps clicks ring-free.
        [Fact]
        public void NoSharedStyleSwitchesTheKeyboardFocusRingOff()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "Controls.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var off = xaml.Descendants()
                .Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle"
                    && (string?)e.Attribute("Value") == "{x:Null}")
                .Select(e => (string?)e.Parent?.Attribute(x + "Key") ?? "(implicit)")
                .ToList();
            Assert.Empty(off);
        }

        // ThemeCheck rows are only as tall as their 16px box, so the automatic ring would be the compact one
        // drawn around the layout bounds, starting on the box and running past the hover fill. The style
        // carries its own ring on the fill's edge instead, for the theme flyout, App Settings and every other row.
        [Fact]
        public void ThemeCheckFocusRingTracesItsHoverFill()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "Controls.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement style = xaml.Descendants().Single(e => e.Name.LocalName == "Style" && (string?)e.Attribute(x + "Key") == "ThemeCheck");
            string? fill = style.Descendants().Single(e => e.Name.LocalName == "CutFace" && (string?)e.Attribute(x + "Name") == "bd")
                .Attribute("Margin")?.Value;
            XElement focus = style.Elements().Single(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "FocusVisualStyle");
            XElement ring = focus.Descendants().Single(e => e.Name.LocalName == "FocusRing");
            Assert.Equal("clr-namespace:KillerFamily.Accessibility", ring.Name.NamespaceName);
            Assert.Equal("-8,0,2,0", fill);
            Assert.Equal(fill, ring.Attribute("Margin")?.Value);
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        }
    }
}
