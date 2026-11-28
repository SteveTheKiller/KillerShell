using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // The app's settings live in a normal App Settings window, opened from the gear under Theme on the rail and with
    // Ctrl+, (Steve 2026-11-27). AboutOptionsLayoutTests checks that About and the theme menu let them go.
    public sealed class AppSettingsLayoutTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string Root()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "MainWindow.xaml"))) dir = dir.Parent;
            return dir!.FullName;
        }

        private static XDocument Load(string relative) => XDocument.Load(Path.Combine(Root(), relative));

        private static XElement Named(XDocument xaml, string name) =>
            xaml.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

        [Fact]
        public void TheGearSitsDirectlyUnderTheme()
        {
            XDocument window = Load(Path.Combine("Shell", "MainWindow.xaml"));
            XElement theme = Named(window, "ThemeButton");
            XElement gear = Named(window, "SettingsButton");
            Assert.Same(theme.ElementsAfterSelf().First(), gear);
            Assert.Equal("SettingsButton_Click", (string?)gear.Attribute("Click"));
            Assert.Equal("", (string?)gear.Attribute("Content"));
        }

        // Behavior on the left and Startup on the right sit side by side under their headings, and every
        // option is a SettingsCheck row that lights up under the pointer. File associations follows at full
        // width, and Clear all Data sits in the footer's left corner with Close on the right.
        [Fact]
        public void BoxesFollowTheFamilyDialogSpacing()
        {
            XDocument dialog = Load(Path.Combine("Controls", "AppSettingsDialog.xaml"));
            string[] left = { "DefaultTerminalBox", "DefaultTerminalNote", "OpenFoldersBox", "OpenFoldersNote",
                "ConfirmFolderDeleteBox", "ShowShortcutsBox" };
            string[] right = { "StartWithWindowsBox", "CloseToTrayBox", "StartupUpdateCheckBox", "WhatsNewBox" };
            XElement check = Assert.Single(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsCheck"));
            Assert.Equal("{StaticResource ThemeCheck}", (string?)check.Attribute("BasedOn"));
            Assert.All(dialog.Descendants().Where(e => e.Name.LocalName == "CheckBox"),
                box => Assert.Equal("{StaticResource SettingsCheck}", (string?)box.Attribute("Style")));
            XElement leftStack = Stack(dialog, left);
            XElement rightStack = Stack(dialog, right);

            // A plain window: the stacks sit straight in the grid, with no box around them.
            Assert.Equal("1", (string?)leftStack.Attribute("Grid.Row"));
            Assert.Equal("1", (string?)rightStack.Attribute("Grid.Row"));
            Assert.Equal("2", (string?)rightStack.Attribute("Grid.Column"));
            XElement grid = leftStack.Parent!;
            Assert.Equal("Grid", grid.Name.LocalName);
            Assert.Same(grid, rightStack.Parent);
            var columns = grid.Descendants().Where(e => e.Name.LocalName == "ColumnDefinition").ToList();
            Assert.Equal(new[] { "*", "16", "*" }, columns.Select(c => (string?)c.Attribute("Width")));
            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsBox"));

            XElement body = grid.Parent!;
            Assert.Equal("8,8,8,8", (string?)body.Attribute("Margin"));
            XElement footer = Named(dialog, "ClearDataButton").Parent!;
            Assert.Same(body, footer.Parent);
            Assert.Equal("Left", (string?)Named(dialog, "ClearDataButton").Attribute("HorizontalAlignment"));
            Assert.Contains(footer.Elements(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("IsCancel") == "True"
                && (string?)e.Attribute("HorizontalAlignment") == "Right");

            XElement assoc = Named(dialog, "AssocStatus").Parent!;
            Assert.Equal("StackPanel", assoc.Name.LocalName);
            Assert.Same(body, assoc.Parent);
        }

        // Every name sits in the same StackPanel, in the order given, one per child.
        private static XElement Stack(XDocument xaml, string[] names)
        {
            XElement stack = Named(xaml, names[0]).Ancestors().First(e => e.Name.LocalName == "StackPanel");
            var children = stack.Elements().ToList();
            Assert.Equal(names.Length, children.Count);
            for (int i = 0; i < names.Length; i++)
                Assert.Equal(names[i], (string?)children[i].Attribute(X + "Name"));
            return stack;
        }
    }
}
