using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace KillerShell.Tests.Shell
{
    // The app's settings live in a normal Settings window, above the Windows ones, opened from the gear under Theme on the rail and with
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

        // Laid out like KillerScan's App Settings, with the window's name in the title bar,
        // with the body 8px in from the sides and columns 4px apart. Every option is a SettingsCheck row that lights
        // up under the pointer. Clear all Data sits at the foot on the left and Close at the foot on the right.
        [Fact]
        public void BoxesFollowTheFamilyDialogSpacing()
        {
            XDocument dialog = Load(Path.Combine("Controls", "AppSettingsDialog.xaml"));
            // The Windows pages hold long tables, so it resizes.
            Assert.Equal("CanResize", (string?)dialog.Root!.Attribute("ResizeMode"));
            Assert.Null(dialog.Root!.Attribute("SizeToContent"));

            XElement check = Assert.Single(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsCheck"));
            Assert.Equal("{StaticResource ThemeCheck}", (string?)check.Attribute("BasedOn"));
            Assert.All(dialog.Descendants().Where(e => e.Name.LocalName == "CheckBox"),
                box => Assert.Equal("{StaticResource SettingsCheck}", (string?)box.Attribute("Style")));
            Stack(dialog, new[] { "DefaultTerminalBox", "DefaultTerminalNote", "OpenFoldersBox", "OpenFoldersNote",
                "ConfirmFolderDeleteBox", "ShowShortcutsBox" });
            Assert.Same(Named(dialog, "BehaviorRows").ElementsAfterSelf().First(), Named(dialog, "FolderColorRows"));
            Stack(dialog, new[] { "StartWithWindowsBox", "StartupUpdateCheckBox", "WhatsNewBox" });
            Stack(dialog, new[] { "TaskbarBox", "TaskbarNote", "TaskbarOptions" });
            // A SettingsRule line (the null entries) splits each column into its groups.
            Stack(dialog, new[] { "TaskbarScreens", "TaskbarHideWindows", "TaskbarHideNote", null, "DesktopBox", "TaskbarAllWindows",
                null, "TaskbarMenuRow", "TaskbarWinKey", "TaskbarWinR", "TaskbarWinApps", null, "TaskbarSwitchRows" });
            // What each monitor can have of its own sits together, under the monitor it is for. The rows above it are every bar's.
            Stack(dialog, new[] { "TaskbarTray", "TaskbarGroup", "TaskbarNames", "TaskbarStyle", "TaskbarSameAccent", "TaskbarAccents",
                null, "TaskbarSameEverywhere", "TaskbarWhich", "TaskbarLook", "TaskbarAutoHide" });
            // The clock has a tab of its own (Steve 2026-12-16): the choices, then the clock as the bar will show it.
            Stack(dialog, new[] { "ClockRows", "TaskbarClockSeconds" });
            Assert.Equal("ClockPage", (string?)Named(dialog, "TaskbarClockPreview").Parent!.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")));
            foreach (string clock in new[] { "TaskbarDate", "TaskbarTime", "TaskbarClockStyle", "TaskbarClockFont", "TaskbarClockColor" })
                Assert.Same(Named(dialog, "ClockRows"), Named(dialog, clock).Parent);

            // The name sits in the title bar beside the wordmark, not as a heading in the body.
            XElement caption = Named(dialog, "SettingsCaption");
            Assert.Equal("{DynamicResource Str_Sys_Settings}", (string?)caption.Attribute("Text"));
            Assert.Contains(caption.Ancestors(), e => (string?)e.Attribute("MouseLeftButtonDown") == "TitleBar_MouseLeftButtonDown");

            XElement body = Named(dialog, "SettingsBody");
            Assert.Equal("8,6,8,8", (string?)body.Attribute("Margin"));
            // One column of settings per page beside the tabs down the left (Steve 2026-12-16), never two side by side.
            foreach (string page in new[] { "GeneralPage", "TaskbarPage", "BarLookPage", "ClockPage" })
                Assert.DoesNotContain(Named(dialog, page).Elements(), e => e.Name.LocalName == "Grid.ColumnDefinitions");

            // Under the pane, Close stays at the right and what belongs to the open half sits at the left.
            XElement foot = Named(dialog, "SettingsFoot");
            Assert.Same(body, foot.Parent);
            Assert.Equal("2", (string?)foot.Attribute("Grid.Row"));
            foreach (string name in new[] { "ClearDataButton", "WindowsButton" })
            {
                Assert.Same(foot, Named(dialog, name).Parent);
                Assert.Equal("Left", (string?)Named(dialog, name).Attribute("DockPanel.Dock"));
            }
            Assert.Contains(foot.Elements(), e => e.Name.LocalName == "Button" && (string?)e.Attribute("IsCancel") == "True"
                && (string?)e.Attribute("DockPanel.Dock") == "Right");
            Assert.DoesNotContain(dialog.Descendants(), e => e.Name.LocalName == "Style"
                && e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == "SettingsBox"));
        }

        // The tabs beside a content pane, with the window's background around both, one page each. A page that is not open
        // is collapsed, so the open one scrolls only for its own height.
        [Theory]
        [InlineData("GeneralTab", "GeneralPage", "Str_Settings_General", "BehaviorRows StartupRows")]
        [InlineData("TaskbarTab", "TaskbarPage", "Str_Settings_Taskbar", "TaskbarBox TaskbarOptions")]
        [InlineData("BarLookTab", "BarLookPage", "Str_Settings_TaskbarLook", "TaskbarTray TaskbarStyle TaskbarLook TaskbarAutoHide")]
        [InlineData("ClockTab", "ClockPage", "Str_Taskbar_PartClock", "ClockRows TaskbarClockSeconds TaskbarClockPreview")]
        [InlineData("MotionTab", "MotionPage", "Str_Settings_Animations", "MotionRows MotionNote")]
        [InlineData("AssociationsTab", "AssociationsPage", "Str_Settings_Associations", "AssocExtList AssocStatus AssocRegisterBtn")]
        public void EachTabOpensItsOwnPage(string tabName, string pageName, string label, string holds)
        {
            XDocument dialog = Load(Path.Combine("Controls", "AppSettingsDialog.xaml"));
            XElement tab = Named(dialog, tabName);
            Assert.Equal("{StaticResource SettingsSideTab}", (string?)tab.Attribute("Style"));
            Assert.Equal("1", (string?)Named(dialog, "SettingsPane").Attribute("Grid.Column"));
            Assert.Same(Named(dialog, "SettingsTabs"), tab.Parent);
            Assert.Equal("SettingsTabs", (string?)tab.Attribute("GroupName"));
            Assert.Equal("{DynamicResource " + label + "}", (string?)tab.Attribute("Content"));
            Assert.Equal(tabName == "GeneralTab" ? "True" : null, (string?)tab.Attribute("IsChecked"));
            Assert.Equal(6, dialog.Descendants().Count(e => (string?)e.Attribute("GroupName") == "SettingsTabs"));

            XElement page = Named(dialog, pageName);
            XElement pane = Named(dialog, "SettingsPane");
            Assert.Same(Named(dialog, "SettingsBody"), pane.Parent);
            Assert.Equal("1", (string?)pane.Attribute("Grid.Row"));
            Assert.Equal("{DynamicResource ContentPaneBrush}", (string?)pane.Attribute("Background"));
            Assert.Same(Named(dialog, "SettingsPages"), page.Parent);
            Assert.Contains(pane, page.Ancestors());
            var setters = page.Descendants().Where(e => e.Name.LocalName == "Setter" && (string?)e.Attribute("Property") == "Visibility");
            Assert.Equal(new[] { "Collapsed", "Visible" }, setters.Select(s => (string?)s.Attribute("Value")));
            Assert.Equal("{Binding IsChecked, ElementName=" + tabName + "}",
                (string?)page.Descendants().Single(e => e.Name.LocalName == "DataTrigger").Attribute("Binding"));
            Assert.All(holds.Split(' '), name => Assert.Contains(page, Named(dialog, name).Ancestors()));
        }

        // Every name sits in the same StackPanel, in the order given, one per child. A null is a SettingsRule line.
        private static XElement Stack(XDocument xaml, string?[] names)
        {
            XElement stack = Named(xaml, names[0]!).Ancestors().First(e => e.Name.LocalName == "StackPanel");
            var children = stack.Elements().ToList();
            Assert.Equal(names.Length, children.Count);
            for (int i = 0; i < names.Length; i++)
            {
                Assert.Equal(names[i], (string?)children[i].Attribute(X + "Name"));
                if (names[i] == null)
                    Assert.Equal("{StaticResource SettingsRule}", (string?)children[i].Attribute("Style"));
            }
            return stack;
        }
    }
}
