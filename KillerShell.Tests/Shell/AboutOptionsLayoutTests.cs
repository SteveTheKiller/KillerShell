using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // The About card used to carry the app's settings and Clear all Data. They moved to the App Settings window
    // (Steve 2026-11-27), so the card keeps the version, publisher and update check, and the theme menu no longer
    // has an Associations row. AppSettingsLayoutTests covers where they went.
    public sealed class AboutOptionsLayoutTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static XDocument Window()
        {
            var dir = new DirectoryInfo(AppContext.BaseDirectory);
            while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Shell", "MainWindow.xaml"))) dir = dir.Parent;
            return XDocument.Load(Path.Combine(dir!.FullName, "Shell", "MainWindow.xaml"));
        }

        [Fact]
        public void AboutAndTheThemeMenuNoLongerCarrySettings()
        {
            XDocument window = Window();
            string[] gone = { "AboutStartWithWindows", "AboutCloseToTray", "AboutDefaultTerminal", "AboutWhatsNewCheck",
                "AboutStartupUpdateCheck", "AboutShowShortcuts", "AboutOpenFolders", "AboutConfirmFolderDelete",
                "AboutClearDataLink", "AssocRowBtn", "AssocOverlay" };
            foreach (string name in gone)
                Assert.DoesNotContain(window.Descendants(), e => (string?)e.Attribute(X + "Name") == name);
        }
    }
}
