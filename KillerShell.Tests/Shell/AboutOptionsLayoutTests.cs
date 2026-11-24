using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // Clear all Data sits in the About card's bottom-right corner, outside the rows, as in KillerPDF: it drops into
    // the card's foot instead of sharing the Recycle Bin question's line (Steve 2026-11-23).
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
            // It shares the settings grid with the check boxes rather than a row of its own.
            Assert.Same(Named(xaml, "AboutConfirmFolderDelete").Parent, link.Parent);
        }

        // The Recycle Bin question and the What's new box share the last row instead of the question taking a row of
        // its own (Steve 2026-11-23), so the grid has four rows. The What's new box takes the right because its label
        // is short: a wrapped Recycle Bin label there ran into Clear all Data in Spanish and German.
        [Fact]
        public void TheRecycleBinQuestionSitsBesideTheWhatsNewBox()
        {
            XDocument xaml = Window();
            XElement check = Named(xaml, "AboutConfirmFolderDelete");
            XElement whatsNew = Named(xaml, "AboutWhatsNewCheck");
            Assert.Equal((string?)whatsNew.Attribute("Grid.Row"), (string?)check.Attribute("Grid.Row"));
            Assert.Equal("0", (string?)check.Attribute("Grid.Column"));
            Assert.Equal("2", (string?)whatsNew.Attribute("Grid.Column"));
            Assert.Null(check.Attribute("Grid.ColumnSpan"));
            // Children run left to right, which is also the Tab order.
            Assert.True(check.IsBefore(whatsNew));
            XElement rows = check.Parent!.Elements().Single(e => e.Name.LocalName == "Grid.RowDefinitions");
            Assert.Equal(4, rows.Elements().Count());
        }
    }
}
