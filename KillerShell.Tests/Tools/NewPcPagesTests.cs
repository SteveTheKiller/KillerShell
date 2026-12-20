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
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class NewPcPagesTests
{
    [Fact]
    public Task WifiBluetoothInputAndAccessibilityPagesReachTheirStores() => RuntimeComponentProcess.Run(nameof(NewPcPagesScenario), 180000);
}

/// <summary>The Wi-Fi, Bluetooth, Mouse and keyboard, and Accessibility pages, each over a stand-in for Windows.
/// With KILLERSHELL_UI_EVIDENCE set, each page is saved as a picture.</summary>
public static class NewPcPagesScenario
{
    public static void Run()
    {
        var wifi = new WifiStandIn();
        var bluetooth = new BluetoothStandIn();
        var input = new InputStandIn();
        var access = new AccessStandIn();
        WifiPage.Store = () => wifi;
        BluetoothPage.Store = () => bluetooth;
        InputPage.Store = () => input;
        AccessPage.Store = () => access;
        var night = new Dictionary<string, string> { [NightLightPlan.OnSetting] = "1" };
        int shown = 0;
        NightPage.Saved = name => night.TryGetValue(name, out var value) ? value : null;
        NightPage.Save = (name, value) => night[name] = value;
        NightPage.Apply = () => shown++;
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.OpenPcSettings("wifi");
        var dialog = MainWindow.PcSettingsWindow!;
        dialog.Width = 900;
        dialog.Height = 640;

        // Wi-Fi: the list is read, a new secured network asks for its password, and the password reaches Windows.
        var page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "Join:Cafe") != null);
        Assert.NotNull(Find<Button>(page, "Leave:Home"));
        Assert.NotNull(Find<Button>(page, "Forget:Home"));
        Assert.Null(Find<Button>(page, "Join:Office"));   // a company login is left to Windows
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-wifi");
        // A mouse click leaves the keyboard on the button, which sits in the list being rebuilt.
        window.Activate();
        Find<Button>(page, "Join:Cafe")!.Focus();
        Click(Find<Button>(page, "Join:Cafe")!);
        ShellWindowFixture.PumpUntil(() => Find<PasswordBox>(page, "WifiPassword") != null);
        BarTrayScenario.Save(dialog.Settings, "pc-wifi-password");
        Find<PasswordBox>(page, "WifiPassword")!.Password = "s3cret & <more>";
        Click(Find<Button>(page, "WifiJoin")!);
        ShellWindowFixture.PumpUntil(() => wifi.Joined.Count == 1);
        Assert.Equal(("Cafe", "s3cret & <more>"), wifi.Joined[0]);
        Toggle(Find<CheckBox>(page, "WifiOn")!);
        ShellWindowFixture.PumpUntil(() => wifi.On == false && Find<Button>(page, "Join:Cafe") is not { IsVisible: true });
        // A PC without Wi-Fi says so, and no empty card is left where the switch was.
        wifi.On = null;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => Find<CheckBox>(page, "WifiOn") == null);
        Assert.False(Card(page, "WifiOn").IsVisible);

        // Bluetooth: paired devices can be forgotten, and looking finds ones to pair.
        dialog.Settings.Open("bluetooth");
        page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "Forget:Headphones") != null);
        Assert.Null(Find<Button>(page, "Pair:Speaker"));   // not looked for yet
        Click(Find<Button>(page, "BluetoothLook")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "Pair:Speaker") != null);
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-bluetooth");
        Click(Find<Button>(page, "Pair:Speaker")!);
        ShellWindowFixture.PumpUntil(() => Find<Button>(page, "Forget:Speaker") != null);
        Assert.Equal(["pair speaker"], bluetooth.Changes);
        bluetooth.On = null;
        page.Refresh();
        ShellWindowFixture.PumpUntil(() => Find<CheckBox>(page, "BluetoothOn") == null);
        Assert.False(Card(page, "BluetoothOn").IsVisible);

        // Mouse and touchpad, then the keyboard: showing chooses nothing, and a switch and a slider reach Windows.
        dialog.Settings.Open("input");   // the name the two had as one page
        page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<Slider>(page, "PointerSpeed")?.Value == 12);
        Assert.Empty(input.Changes);
        Assert.True(Find<CheckBox>(page, "TapToClick")!.IsVisible);
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-input");
        Toggle(Find<CheckBox>(page, "NaturalScrolling")!);
        ShellWindowFixture.PumpUntil(() => input.Changes.Count == 1);
        Assert.DoesNotContain(MenuBarTabBlendScenario.Descendants<Slider>(page), unnamed => UIElementAutomationPeer.CreatePeerForElement(unnamed).GetName().Length == 0);
        dialog.Settings.Open("keyboard");
        page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<Slider>(page, "RepeatRate")?.Value == 31);
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-keyboard");
        Find<Slider>(page, "RepeatRate")!.Value = 20;
        ShellWindowFixture.PumpUntil(() => input.Changes.Count == 2);
        Assert.Equal(["touchpad natural False", "rate 20"], input.Changes);
        Assert.DoesNotContain(MenuBarTabBlendScenario.Descendants<Slider>(page), unnamed => UIElementAutomationPeer.CreatePeerForElement(unnamed).GetName().Length == 0);

        // Accessibility: each switch goes to its own setting.
        dialog.Settings.Open("access");
        page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<CheckBox>(page, "AccessSonar")?.IsChecked == true);
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-access");
        Toggle(Find<CheckBox>(page, "AccessStill")!);
        ShellWindowFixture.PumpUntil(() => access.Changes.Count == 1);
        Assert.Equal(["Still True"], access.Changes);
        ShellWindowFixture.PumpUntil(() => Find<CheckBox>(page, "AccessStill")!.IsChecked == true);

        // Night light: the hours and warmth are saved, the screens hear of each change, and the hours hide when it is off.
        dialog.Settings.Open("night");
        page = dialog.Settings.Page;
        ShellWindowFixture.PumpUntil(() => Find<ComboBox>(page, "NightFrom")?.IsVisible == true);
        Assert.Equal(21, (int)((ComboBoxItem)Find<ComboBox>(page, "NightFrom")!.SelectedItem).Tag);
        Assert.Equal(7, (int)((ComboBoxItem)Find<ComboBox>(page, "NightTo")!.SelectedItem).Tag);
        Assert.Equal(31, (int)Find<Slider>(page, "NightWarmth")!.Value);
        var from = Find<ComboBox>(page, "NightFrom")!;
        from.SelectedItem = from.Items.Cast<ComboBoxItem>().First(item => (int)item.Tag == 20);
        Find<Slider>(page, "NightWarmth")!.Value = 38;
        Assert.Equal(("20", "2700", 2), (night[NightLightPlan.FromSetting], night[NightLightPlan.WarmthSetting], shown));
        var nightOn = Find<CheckBox>(page, "NightLight")!;
        nightOn.UpdateLayout();
        nightOn.BringIntoView();
        Views.Pump(300);
        BarTrayScenario.Save(dialog.Settings, "pc-night");
        Toggle(nightOn);
        ShellWindowFixture.PumpUntil(() => !from.IsVisible);
        Assert.Equal(("0", 3), (night[NightLightPlan.OnSetting], shown));

        // The eight categories under KillerShell's own six tabs, and over the page the seven pages of the one that is open.
        var tabs = MenuBarTabBlendScenario.Descendants<RadioButton>(dialog).Where(tab => tab.IsVisible).ToList();
        Assert.Equal((6 + 8, 7), (tabs.Count(tab => tab.GroupName == "SettingsTabs"), tabs.Count(tab => tab.GroupName.StartsWith("PcPages"))));
        Assert.Equal(["System", "Night light"], tabs.Where(tab => tab.IsChecked == true).Select(tab => (string)tab.Content).OrderByDescending(name => name));
        BarTrayScenario.Save(dialog, "pc-window");

        // A category goes back to the page last open in it.
        Category("Devices").IsChecked = true;
        Assert.Equal("keyboard", dialog.Settings.Page.Id);
        Category("System").IsChecked = true;
        Assert.Equal("night", dialog.Settings.Page.Id);
        RadioButton Category(string name) => tabs.Single(tab => tab.GroupName == "SettingsTabs" && (string)tab.Content == name);
    }

    internal static T? Find<T>(DependencyObject root, string id) where T : FrameworkElement
        => MenuBarTabBlendScenario.Descendants<T>(root).FirstOrDefault(found => AutomationProperties.GetAutomationId(found) == id && found.IsVisible);

    /// <summary>The card a control sits on: the page's own child that holds it.</summary>
    private static FrameworkElement Card(FrameworkElement page, string id)
    {
        DependencyObject at = MenuBarTabBlendScenario.Descendants<FrameworkElement>(page).Single(found => AutomationProperties.GetAutomationId(found) == id);
        while (VisualTreeHelper.GetParent(at) is { } parent && VisualTreeHelper.GetParent(parent) is { } above && above != page) at = parent;
        return (FrameworkElement)at;
    }

    internal static void Click(Button button) => ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(button).GetPattern(PatternInterface.Invoke)).Invoke();

    internal static void Toggle(CheckBox check) => ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(check).GetPattern(PatternInterface.Toggle)).Toggle();

    private sealed class WifiStandIn : IWifiStore
    {
        internal bool? On = true;
        internal readonly List<(string, string?)> Joined = [];
        private string _connected = "Home";

        public WifiState Read() => new(On, On == true ? [Net("Home", 90, WifiSecurity.Wpa2, known: true), Net("Cafe", 60, WifiSecurity.Wpa2, known: false),
            Net("Library", 40, WifiSecurity.Open, known: false), Net("Office", 30, WifiSecurity.Other, known: false)] : []);

        private WifiNetwork Net(string name, int signal, WifiSecurity security, bool known)
            => new(name, System.Text.Encoding.UTF8.GetBytes(name), signal, security != WifiSecurity.Open, _connected == name, known,
                security != WifiSecurity.Other || known, known ? name : "", security);

        public bool SetOn(bool on) { On = on; return true; }
        public bool Join(WifiNetwork network, string? password) { Joined.Add((network.Name, password)); _connected = network.Name; return true; }
        public bool Leave() { _connected = ""; return true; }
        public bool Forget(WifiNetwork network) => true;
    }

    private sealed class BluetoothStandIn : IBluetoothStore
    {
        internal readonly List<string> Changes = [];
        internal bool? On = true;
        private bool _speakerPaired;

        public BluetoothState Read(bool look)
        {
            var devices = new List<BluetoothDevice> { new("hp", "Headphones", true, true) };
            if (_speakerPaired || look) devices.Add(new("sp", "Speaker", _speakerPaired, false));
            return new(On, On == true ? devices : []);
        }

        public bool SetOn(bool on) { Changes.Add("on " + on); return true; }
        public bool Pair(string id) { Changes.Add("pair speaker"); _speakerPaired = true; return true; }
        public bool Forget(string id) { Changes.Add("forget " + id); return true; }
    }

    private sealed class InputStandIn : IInputStore
    {
        internal readonly List<string> Changes = [];
        private TouchpadState _pad = new(10, true, true, true, false);
        private int _rate = 31;

        public InputState Read() => new(12, false, 3, 1, _rate, _pad,
            [new("00000409", "English (United States)"), new("04070407", "Deutsch (Deutschland)")], "00000409");

        public bool SetPointerSpeed(int speed) { Changes.Add("speed " + speed); return true; }
        public bool SetSwapped(bool swapped) { Changes.Add("swap " + swapped); return true; }
        public bool SetScrollLines(int lines) { Changes.Add("lines " + lines); return true; }
        public bool SetRepeatDelay(int delay) { Changes.Add("delay " + delay); return true; }
        public bool SetRepeatRate(int rate) { Changes.Add("rate " + rate); _rate = rate; return true; }
        public bool SetTouchpad(TouchpadState touchpad) { Changes.Add("touchpad natural " + touchpad.Natural); _pad = touchpad; return true; }
        public bool SetDefaultLayout(string id) { Changes.Add("layout " + id); return true; }
    }

    private sealed class AccessStandIn : IAccessStore
    {
        internal readonly List<string> Changes = [];
        private AccessState _state = new(false, false, false, true, false);

        public AccessState Read() => _state;

        public bool Set(AccessSwitch which, bool on)
        {
            Changes.Add(which + " " + on);
            if (which == AccessSwitch.Still) _state = _state with { Still = on };
            return true;
        }
    }
}
