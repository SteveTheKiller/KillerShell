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

        // Laid out like KillerScan's App Settings (Steve 2026-11-28): 520 wide, the window's name in the title bar,
        // and two columns 4px apart with the body 8px in from the sides. Behavior and File associations stack on the
        // left, Startup and Taskbar on the right, and every option is a SettingsCheck row that lights up under the
        // pointer. Clear all Data sits at the foot of the left column and Close at the foot of the right.
        [Fact]
        public void BoxesFollowTheFamilyDialogSpacing()
        {
            XDocument dialog = Load(Path.Combine("Controls", "AppSettingsDialog.xaml"));
            Assert.Equal("520", (string?)dialog.Root!.Attribute("Width"));
            Assert.Equal("Height", (string?)dialog.Root!.Attribute("SizeToContent"));

            XElement check = Assert.Single(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsCheck"));
            Assert.Equal("{StaticResource ThemeCheck}", (string?)check.Attribute("BasedOn"));
            Assert.All(dialog.Descendants().Where(e => e.Name.LocalName == "CheckBox"),
                box => Assert.Equal("{StaticResource SettingsCheck}", (string?)box.Attribute("Style")));
            Stack(dialog, new[] { "DefaultTerminalBox", "DefaultTerminalNote", "OpenFoldersBox", "OpenFoldersNote",
                "ConfirmFolderDeleteBox", "ShowShortcutsBox" });
            Stack(dialog, new[] { "StartWithWindowsBox", "CloseToTrayBox", "StartupUpdateCheckBox", "WhatsNewBox" });
            Assert.Same(Named(dialog, "SettingsRight"), Stack(dialog, new[] { "TaskbarBox", "TaskbarNote", "TaskbarOptions" }).Parent);
            Stack(dialog, new[] { "TaskbarScreens", "TaskbarAllWindows", "TaskbarSameEverywhere", "TaskbarWhich",
                "TaskbarLook", "TaskbarAutoHide", "TaskbarSameAccent", "TaskbarAccents", "TaskbarGroup" });

            // The name sits in the title bar beside the wordmark, not as a heading in the body.
            XElement caption = Named(dialog, "SettingsCaption");
            Assert.Equal("{DynamicResource Str_Settings_Title}", (string?)caption.Attribute("Text"));
            Assert.Contains(caption.Ancestors(), e => (string?)e.Attribute("MouseLeftButtonDown") == "TitleBar_MouseLeftButtonDown");

            XElement body = Named(dialog, "SettingsBody");
            Assert.Equal("8,6,8,8", (string?)body.Attribute("Margin"));
            var columns = body.Elements().Where(e => e.Name.LocalName == "Grid.ColumnDefinitions")
                .Elements().Select(c => (string?)c.Attribute("Width"));
            Assert.Equal(new[] { "*", "4", "*" }, columns);

            XElement left = Named(dialog, "SettingsLeft");
            Assert.Same(body, left.Parent);
            Assert.Same(left, Named(dialog, "BehaviorRows").Parent);
            XElement right = Named(dialog, "SettingsRight");
            Assert.Same(body, right.Parent);
            Assert.Equal("2", (string?)right.Attribute("Grid.Column"));
            Assert.Same(right, Named(dialog, "StartupRows").Parent);
            XElement assoc = Named(dialog, "AssocRows");
            Assert.Same(left, assoc.Parent);
            Assert.Same(assoc, Named(dialog, "AssocStatus").Parent);

            XElement clear = Named(dialog, "ClearDataButton");
            Assert.Same(body, clear.Parent);
            Assert.Equal("1", (string?)clear.Attribute("Grid.Row"));
            Assert.Equal("0", (string?)clear.Attribute("Grid.Column"));
            Assert.Equal("Left", (string?)clear.Attribute("HorizontalAlignment"));
            Assert.Contains(body.Elements(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("IsCancel") == "True"
                && (string?)e.Attribute("Grid.Row") == "1" && (string?)e.Attribute("Grid.Column") == "2"
                && (string?)e.Attribute("HorizontalAlignment") == "Right");
            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsBox"));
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
