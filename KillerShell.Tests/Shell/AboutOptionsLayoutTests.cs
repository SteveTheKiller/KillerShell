using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // Clear all Data sits in the About card's bottom-right corner, outside the rows, as in KillerPDF: it drops into
    // the card's foot instead of sharing the Recycle Bin question's line (Steve 2026-11-23). The two columns stack on
    // their own rather than sharing rows.
    public sealed class AboutOptionsLayoutTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static XDocument Window()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "MainWindow.xaml"))) dir = dir.Parent;
            return XDocument.Load(Path.Combine(dir!.FullName, "Shell", "MainWindow.xaml"));
        }

        private static XElement Named(XDocument xaml, string name) =>
            xaml.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

        [Fact]
        public void ClearAllDataSitsInTheBottomRightCornerOutsideTheRows()
        {
            XDocument xaml = Window();
            XElement link = Named(xaml, "AboutClearDataLink");
            Assert.Contains(link.Descendants(), e => e.Name.LocalName == "Hyperlink" && (string?)e.Attribute("Click") == "AboutClearData_Click");
            Assert.Equal("Right", (string?)link.Attribute("HorizontalAlignment"));
            Assert.Equal("Bottom", (string?)link.Attribute("VerticalAlignment"));
            Assert.Equal("0,0,0,-8", (string?)link.Attribute("Margin"));
            // It sits in the settings grid over the right column, not in a row of its own.
            XElement right = Named(xaml, "AboutOpenFolders").Parent!.Parent!;
            Assert.Same(right.Parent, link.Parent);
            Assert.Equal("2", (string?)link.Attribute("Grid.Column"));
            // The right column ends with the Recycle Bin question, which wraps; its 8px foot keeps the link off it.
            Assert.Equal("0,0,0,8", (string?)right.Attribute("Margin"));
        }

        // The two columns stack on their own instead of sharing rows (Steve 2026-11-23): a note or a wrapped label in
        // one column no longer leaves a gap in the other. The What's new box ends the left column and the Recycle Bin
        // question ends the right (Steve 2026-11-23).
        [Fact]
        public void EachColumnStacksOnItsOwn()
        {
            XDocument xaml = Window();
            string[] left = { "AboutStartWithWindows", "AboutCloseToTray", "AboutDefaultTerminal", "AboutWhatsNewCheck" };
            string[] right = { "AboutStartupUpdateCheck", "AboutShowShortcuts", "AboutOpenFolders", "AboutConfirmFolderDelete" };
            XElement leftStack = Column(xaml, left);
            XElement rightStack = Column(xaml, right);
            Assert.Equal("0", (string?)leftStack.Attribute("Grid.Column"));
            Assert.Equal("2", (string?)rightStack.Attribute("Grid.Column"));
            Assert.Same(leftStack.Parent, rightStack.Parent);
            Assert.DoesNotContain(leftStack.Parent!.Elements(), e => e.Name.LocalName == "Grid.RowDefinitions");
            Assert.DoesNotContain(leftStack.Parent!.Descendants(), e => e.Attribute("Grid.Row") is not null);
        }

        // Every name sits in the same StackPanel, in the order given, one per child.
        private static XElement Column(XDocument xaml, string[] names)
        {
            XElement stack = Named(xaml, names[0]).Ancestors().First(e => e.Name.LocalName == "StackPanel" && e.Attribute("Grid.Column") is not null);
            var children = stack.Elements().ToList();
            Assert.Equal(names.Length, children.Count);
            for (int i = 0; i < names.Length; i++)
                Assert.True((string?)children[i].Attribute(X + "Name") == names[i]
                            || children[i].Descendants().Any(d => (string?)d.Attribute(X + "Name") == names[i]), names[i]);
            return stack;
        }
    }
}
