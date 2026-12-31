using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests
{
    // A file pane tab that isn't open shows the kit's hover line (KillerUI TabHoverLineBrush) under the
    // pointer: the accent line's place and fade, drawn in the accent drained to gray, never on the open tab.
    public sealed class FileTabHoverLineTests
    {
        [Fact]
        public void ATabThatIsNotOpenShowsTheKitHoverLineInTheAccentLinesPlace()
        {
            string root = Root();
            var document = XDocument.Load(Path.Combine(root, "Controls", "FilePane.xaml"));
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            XElement Named(string name) => document.Descendants().Single(element => (string?)element.Attribute(x + "Name") == name);

            XElement accent = Named("tabAccentLine"), hover = Named("tabHoverLine");
            Assert.Equal("{DynamicResource TabHoverLineBrush}", (string?)hover.Attribute("Background"));
            Assert.Equal("Collapsed", (string?)hover.Attribute("Visibility"));
            foreach (string attribute in new[] { "Height", "VerticalAlignment", "Margin" })
                Assert.Equal((string?)accent.Attribute(attribute), (string?)hover.Attribute(attribute));

            XElement trigger = document.Descendants().Single(element => element.Name.LocalName == "MultiDataTrigger"
                && element.Descendants().Any(setter => (string?)setter.Attribute("TargetName") == "tabHoverLine"));
            var conditions = trigger.Descendants().Where(element => element.Name.LocalName == "Condition")
                .Select(condition => $"{(string?)condition.Attribute("Binding")}={(string?)condition.Attribute("Value")}").ToArray();
            Assert.Equal(new[] { "{Binding IsMouseOver, ElementName=tabBd}=True", "{Binding IsActive}=False" }, conditions);

            string theme = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
            // The whole tab changes under the pointer now, so the line is clear unless a theme or a contrast theme colors it.
            Assert.Contains("combined[\"TabHoverLineBrush\"] = Brushes.Transparent;", theme, StringComparison.Ordinal);
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "KillerShell.csproj"))) return dir.FullName;
            throw new InvalidOperationException("KillerShell.csproj was not found above the test output.");
        }
    }
}
