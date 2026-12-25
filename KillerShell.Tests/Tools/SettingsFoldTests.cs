using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

// A heading on a Settings page folds what is under it, as the sections of KillerPDF's Print and Transform windows do.
public sealed class SettingsFoldTests
{
    [Fact]
    public Task AHeadingFoldsItsSectionAndTheWindowRemembersIt() => RuntimeComponentProcess.Run(nameof(SettingsFoldScenario), 240000);
}

public static class SettingsFoldScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var (get, set) = (ThemeManager.GetSetting, ThemeManager.SetSetting);
        try
        {
            var kept = new Dictionary<string, string>();
            ThemeManager.GetSetting = name => kept.TryGetValue(name, out var value) ? value : null;
            ThemeManager.SetSetting = (name, value) => kept[name] = value;
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            using var pc = new PretendPc();

            // Every heading is there, and starts open.
            foreach (var (page, names) in new[]
            {
                ("general", "Str_Settings_Behavior Str_Settings_Startup"),
                ("network", "Str_Pc_Wifi Str_Pc_Addresses"),
                ("bluetooth", "Str_Pc_Nearby"),
                ("background", "Str_Pc_Background Str_Pc_Slideshow Str_Pc_Colors Str_Settings_Animations"),
                ("taskbar", "Str_Settings_Taskbar Str_Settings_TaskbarLook Str_Clip_Title"),
                ("time", "Str_Pc_Time Str_Taskbar_PartClock"),
                ("display", "Str_Pc_DisplayPage Str_Pc_NightLight"),
                ("sound", "Str_Pc_Output Str_Pc_Input Str_Pc_Programs"),
                ("mouse", "Str_Pc_Mouse Str_Pc_Touchpad"),
                ("power", "Str_Pc_ScreenOff Str_Pc_SleepAfter Str_Pc_HibernateAfter Str_Pc_PowerButton Str_Pc_SleepButton Str_Pc_Lid"),
                ("apps", "Str_Pc_DefaultApps Str_Settings_Associations"),
                ("access", "Str_Pc_Seeing Str_Pc_Typing Str_Pc_Pointing"),
                ("update", "Str_Pc_Available Str_Pc_UpdateHistory"),
            })
            {
                var look = Page(page);
                foreach (string name in names.Split(' '))
                {
                    var heading = Heading(look, name);
                    Assert.True(heading != null, $"{page} has no heading that folds for {name}");
                    Assert.Equal(ExpandCollapseState.Expanded, State(heading!).ExpandCollapseState);
                    Assert.Equal((string)app.FindResource(name), AutomationProperties.GetName(heading!));
                }
                look.Close();
            }

            // Folded, it keeps its heading and gives up the room of its rows.
            var taskbar = Page("taskbar");
            double full = taskbar.Dialog.Settings.View.ExtentHeight;
            State(Heading(taskbar, "Str_Settings_Taskbar")!).Collapse();
            taskbar.Lay();
            Assert.True(taskbar.Dialog.Settings.View.ExtentHeight < full - 200, "the page is as long as before");
            Assert.True(Heading(taskbar, "Str_Settings_Taskbar")!.ActualHeight > 0);

            // The tab in the sidebar opens the page as it was left, and so does the next window.
            Tab(taskbar, "Settings:about").IsChecked = true;
            Tab(taskbar, "Settings:taskbar").IsChecked = true;
            Assert.Equal(ExpandCollapseState.Collapsed, State(Heading(taskbar, "Str_Settings_Taskbar")!).ExpandCollapseState);
            taskbar.Close();
            var again = Page("general");
            Tab(again, "Settings:taskbar").IsChecked = true;
            again.Settle(100);
            Assert.Equal(ExpandCollapseState.Collapsed, State(Heading(again, "Str_Settings_Taskbar")!).ExpandCollapseState);
            Assert.Equal(ExpandCollapseState.Expanded, State(Heading(again, "Str_Settings_TaskbarLook")!).ExpandCollapseState);

            // The search still finds a setting in there, and going to it opens the section.
            var hit = again.Dialog.Settings.Spots(key => app.TryFindResource(key) as string ?? "", _ => "").First(one => one.Part.Id == "taskbar" && one.Spot != null && one.Name != (string)app.FindResource("Str_Settings_Taskbar"));
            again.Dialog.Settings.KeepUp(hit.Spot);
            again.Lay();
            Assert.Equal(ExpandCollapseState.Expanded, State(Heading(again, "Str_Settings_Taskbar")!).ExpandCollapseState);

            // Asking for a part by its name opens it too.
            State(Heading(again, "Str_Settings_TaskbarLook")!).Collapse();
            again.Dialog.Open("taskbarlook");
            again.Lay();
            Assert.Equal(ExpandCollapseState.Expanded, State(Heading(again, "Str_Settings_TaskbarLook")!).ExpandCollapseState);
            again.Close();
        }
        finally
        {
            (ThemeManager.GetSetting, ThemeManager.SetSetting) = (get, set);
            app.Shutdown();
        }
    }

    private static SettingsLook Page(string id)
    {
        var look = new SettingsLook(id);
        PretendPc.FillOwn(look.Dialog);
        look.Dialog.Settings.Refresh();
        look.Settle(350);
        return look;
    }

    private static RadioButton Tab(SettingsLook look, string id) => look.Dialog.SettingsTabs.Children.OfType<RadioButton>().Single(tab => AutomationProperties.GetAutomationId(tab) == id);

    private static ToggleButton? Heading(SettingsLook look, string key)
        => look.Parts<ToggleButton>().SingleOrDefault(button => AutomationProperties.GetAutomationId(button) == "Fold:" + key);

    private static IExpandCollapseProvider State(ToggleButton heading)
        => (IExpandCollapseProvider)UIElementAutomationPeer.CreatePeerForElement(heading).GetPattern(PatternInterface.ExpandCollapse);
}
