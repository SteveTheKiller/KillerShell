using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Safety;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PcSettingsWindowTests
{
    [Fact]
    public Task ThePowerPageShowsAndSavesThePlanInUse() => RuntimeComponentProcess.Run(nameof(PowerPageScenario), 120000);

    [ChangesWindowsFact]
    public Task AChangeOnThePageReachesWindows() => RuntimeComponentProcess.Run(nameof(RealPowerScenario), 60000);
}

public static class PowerPageScenario
{
    public static void Run()
    {
        var windows = new PowerStandIn();
        PowerPage.Store = () => windows;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        ToolSearchBox.Run(window, "pc settings");
        ShellWindowFixture.PumpUntil(() => window.Pane.Active?.PcSettings != null);
        var tab = window.Pane.Active!;
        var page = tab.PcSettings!.Page;
        ShellWindowFixture.PumpUntil(() => Box(page, "ScreenPluggedIn")?.SelectedItem != null);
        Assert.Equal(["10 min", "5 min", "Never", "1 hr 30 min"],
            new[] { "ScreenPluggedIn", "ScreenOnBattery", "SleepPluggedIn", "SleepOnBattery" }.Select(id => Chosen(Box(page, id)!)));
        Assert.Equal(MainWindow.LocStatic("Str_Status_Ready"), window.StatusText.Text);   // not the last tab's line
        Assert.Equal(0, windows.Writes);   // filling the boxes chooses nothing

        // The keyboard stays in the box the change was made in.
        var box = Box(page, "SleepPluggedIn")!;
        window.Activate();
        box.Focus();
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "30 min");
        ShellWindowFixture.PumpUntil(() => windows.Times[(PowerTime.Sleep, false)] == 1800 && windows.Writes == 1);
        Views.Pump(200);
        Assert.Same(box, Box(page, "SleepPluggedIn"));
        Assert.Equal("30 min", Chosen(box));

        // A refusal says so, and the box goes back to what Windows has.
        windows.Refuses = true;
        box.SelectedIndex = 0;
        ShellWindowFixture.PumpUntil(() => tab.StatusMessage == MainWindow.LocStatic("Str_Assoc_Failed") && Chosen(box) == "30 min");
        // The message goes once a change is accepted.
        windows.Refuses = false;
        box.SelectedIndex = 0;
        ShellWindowFixture.PumpUntil(() => window.StatusText.Text == MainWindow.LocStatic("Str_Status_Ready"));
        box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => (string)item.Content == "30 min");
        ShellWindowFixture.PumpUntil(() => windows.Times[(PowerTime.Sleep, false)] == 1800);

        // Asking for it again goes back to the same tab, and a torn-out tab comes back on its page.
        window.OpenPcSettings("power");
        Assert.Same(tab, window.Pane.Active);
        Assert.Single(window.Pane.Tabs, open => open.PcSettings != null);
        Assert.Equal("power", MainWindow.PcSettingsPage(["KillerShell.exe", MainWindow.PcSettingsFlag + ":" + page.Id]));

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.EnUS, Theme.Delirium), (Locale.EnUS, Theme.Sepulchre), (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Assert.Equal(MainWindow.LocStatic("Str_TabTitle_PcSettings"), tab.Title);
            Assert.Equal(PowerSettings.Words(1800, MainWindow.LocStatic), Chosen(box));
            // The settings start beside the list of pages, not adrift in the middle of a wide window.
            Assert.Equal(190, page.TranslatePoint(new Point(), tab.PcSettings).X, 0);
            foreach (var combo in Boxes(page)) Assert.True(combo.ActualWidth >= 199, combo.ActualWidth.ToString());
            Views.Save((FrameworkElement)window.Content, $"pcsettings-{locale}-{theme}".ToLowerInvariant());
        }

        // The open tab and the page's bar are one surface in every theme, with the tabs on either end.
        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();
        var seams = new List<string>();
        foreach (bool bottom in new[] { false, true })
        {
            window.SetTabPlacement(bottom, persist: false);
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
            {
                ThemeManager.Apply(theme);
                Views.Pump(200);
                if (TrashPolkaTabSeamScenario.Check(window, window.Pane, tab, bottom, $"pcsettings-join-{theme}-{(bottom ? "bottom" : "top")}") is { } seam) seams.Add(seam);
            }
        }
        Assert.True(seams.Count == 0, string.Join(Environment.NewLine, seams));
        window.SetTabPlacement(bottom: false, persist: false);

        ThemeManager.Apply(Theme.Dark);
        var tools = (ContextMenu)window.SystemToolsRailBtn.Resources["SystemToolsMenu"];
        window.FillSystemToolsCard(tools, admin: false);
        Views.Show(tools, window, "pcsettings-tools-card");

        // A policy grays its own time and says why. A computer with no battery has no battery rows.
        windows.HasBattery = false;
        windows.Locked = PowerTime.Screen;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => Boxes(page).Count() == 3);
        Assert.Equal((false, true), (Box(page, "ScreenPluggedIn")!.IsEnabled, Box(page, "SleepPluggedIn")!.IsEnabled));
        Assert.Contains(MenuBarTabBlendScenario.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == MainWindow.LocStatic("Str_Pc_Policy"));
        Views.Save((FrameworkElement)window.Content, "pcsettings-desktop-policy");
        window.Width = window.MinWidth;
        Views.Pump(300);
        Views.Save((FrameworkElement)window.Content, "pcsettings-narrow");

        window.CloseTab_Click(new Button { Tag = tab }, new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        ShellWindowFixture.PumpUntil(() => tab.PcSettings == null);
    }

    internal static IEnumerable<ComboBox> Boxes(PcPage page) => MenuBarTabBlendScenario.Descendants<ComboBox>(page);

    internal static ComboBox? Box(PcPage page, string id) => Boxes(page).FirstOrDefault(box => AutomationProperties.GetAutomationId(box) == id);

    internal static string Chosen(ComboBox box) => (string)((ComboBoxItem)box.SelectedItem).Content;

    private sealed class PowerStandIn : IPowerStore
    {
        private static readonly Guid Balanced = new("381b4222-f694-41f0-9685-ff5bb260df2e");
        internal readonly Dictionary<(PowerTime, bool), uint> Times = new()
        {
            [(PowerTime.Screen, false)] = 600, [(PowerTime.Screen, true)] = 300, [(PowerTime.Sleep, false)] = 0, [(PowerTime.Sleep, true)] = 5400,
        };
        internal int Writes;
        internal volatile bool Refuses;
        internal PowerTime? Locked;

        public bool HasBattery { get; set; } = true;
        public bool CanSleep => true;
        public bool Allowed(PowerTime time, bool onBattery) => Locked != time;
        public IReadOnlyList<PowerPlan> Plans() => [new(Balanced, "Balanced"), new(new Guid("a1841308-3541-4fab-bc81-f71556f20b4a"), "Power saver")];
        public Guid? Active() => Balanced;
        public bool Activate(Guid plan) => !Refuses;
        public uint? Read(Guid plan, PowerTime time, bool onBattery) => Times[(time, onBattery)];

        public bool Write(Guid plan, PowerTime time, bool onBattery, uint seconds)
        {
            if (Refuses) return false;
            Times[(time, onBattery)] = seconds;
            Writes++;
            return true;
        }
    }
}

public static class RealPowerScenario
{
    public static void Run()
    {
        Assert.True(ChangesWindows.Allowed);
        var windows = new WindowsPower();
        var plan = windows.Active()!.Value;
        uint before = windows.Read(plan, PowerTime.Screen, onBattery: false)!.Value;
        try
        {
            using var fixture = new ShellWindowFixture();
            fixture.Window.OpenPcSettings("power");
            var page = fixture.Window.Pane.Active!.PcSettings!.Page;
            ShellWindowFixture.PumpUntil(() => PowerPageScenario.Box(page, "ScreenPluggedIn")?.SelectedItem != null);
            var box = PowerPageScenario.Box(page, "ScreenPluggedIn")!;
            Assert.Equal(before, ((ComboBoxItem)box.SelectedItem).Tag);

            uint other = before == 18000 ? 14400u : 18000u;
            box.SelectedItem = box.Items.Cast<ComboBoxItem>().Single(item => other.Equals(item.Tag));
            ShellWindowFixture.PumpUntil(() => windows.Read(plan, PowerTime.Screen, onBattery: false) == other);
            Views.Save((FrameworkElement)fixture.Window.Content, "pcsettings-real");
        }
        finally
        {
            Assert.True(windows.Write(plan, PowerTime.Screen, onBattery: false, before) && windows.Activate(plan));
        }
        Assert.Equal((before, plan), (windows.Read(plan, PowerTime.Screen, onBattery: false)!.Value, windows.Active()!.Value));
    }
}
