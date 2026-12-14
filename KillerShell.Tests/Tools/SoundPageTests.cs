using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SoundPageTests
{
    [Fact]
    public Task TheSoundPageSetsTheDeviceAndEachProgram() => RuntimeComponentProcess.Run(nameof(SoundPageScenario), 120000);
}

public static class SoundPageScenario
{
    public static void Run()
    {
        SoundStandIn? sound = null;
        SoundPage.Source = changed => sound = new SoundStandIn(changed);
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        var window = fixture.Window;
        window.Width = 1000;
        window.Height = 620;

        window.OpenPcSettings("sound");
        var tab = window.Pane.Active!;
        var page = tab.PcSettings!.Page;
        ShellWindowFixture.PumpUntil(() => Sliders().Count() == 5);
        Assert.Equal([40, 90, 100, 80, 25], Sliders().Select(slider => (int)slider.Value));
        Assert.Equal(["Volume:Volume", "Volume:InputVolume", "Volume:system", "Volume:browser", "Volume:player"], Sliders().Select(AutomationProperties.GetAutomationId));
        Assert.Empty(sound!.Changes);   // showing a volume doesn't set it
        Assert.Equal(["Volume", "Volume", "System sounds", "Browser", "Music player"], Sliders().Select(slider => UIElementAutomationPeer.CreatePeerForElement(slider).GetName()));

        // Names that aren't KillerShell's own keep their reading order in a window that reads the other way.
        foreach (string name in new[] { "Speakers (High Definition Audio Device)", "Browser" })
            Assert.Contains(MenuBarTabBlendScenario.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == BidiText.Isolate(name));

        // The device, one program, and a mute each go to their own place.
        Slider("Volume").Value = 55;
        Slider("player").Value = 60;
        Click("browser");
        ShellWindowFixture.PumpUntil(() => Mute("browser").Tag as string == "on");
        Assert.Equal(["device 55", "player 60", "browser muted True"], sound.Changes);
        Assert.Equal(ToggleState.On, ((IToggleProvider)UIElementAutomationPeer.CreatePeerForElement(Mute("browser")).GetPattern(PatternInterface.Toggle)).ToggleState);
        Click("browser");
        ShellWindowFixture.PumpUntil(() => Mute("browser").Tag == null);

        // Another device can be chosen. One Windows refuses goes back to the one in use and says so.
        sound.Changes.Clear();
        Slider("InputVolume").Value = 70;
        Device("OutputDevice").SelectedIndex = 1;
        ShellWindowFixture.PumpUntil(() => sound.Output == "headset");
        Views.Pump(1500);
        Assert.Equal("headset", ((ComboBoxItem)Device("OutputDevice").SelectedItem).Tag);
        sound.Refuses = true;
        Device("OutputDevice").SelectedIndex = 0;
        ShellWindowFixture.PumpUntil(() => tab.StatusMessage == MainWindow.LocStatic("Str_Assoc_Failed") && "headset".Equals((Device("OutputDevice").SelectedItem as ComboBoxItem)?.Tag));
        sound.Refuses = false;
        Assert.Equal(["input 70", "use headset", "use speakers"], sound.Changes);
        sound.Output = "speakers";
        ShellWindowFixture.PumpUntil(() => "speakers".Equals((Device("OutputDevice").SelectedItem as ComboBoxItem)?.Tag));

        // A program that starts or quits changes the list, and the others keep their rows.
        var kept = Slider("player");
        kept.Focus();
        sound.Programs.RemoveAll(program => program.Id == "browser");
        sound.Programs.Add(new ProgramSound("video", "A video player with quite a long name of its own", 70, false));
        ShellWindowFixture.PumpUntil(() => Sliders().Any(slider => AutomationProperties.GetAutomationId(slider) == "Volume:video") && Sliders().Count() == 5);
        Assert.Same(kept, Slider("player"));
        Assert.True(kept.IsKeyboardFocused);

        foreach (var (locale, theme) in new[] { (Locale.EnUS, Theme.Dark), (Locale.EnUS, Theme.Light), (Locale.EnUS, Theme.SE98), (Locale.EnUS, Theme.TrashPolka),
            (Locale.Ar, Theme.Dark), (Locale.ItIT, Theme.Decay), (Locale.HuHU, Theme.Black) })
        {
            LocaleManager.Apply(locale);
            ThemeManager.Apply(theme);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Assert.Equal(MainWindow.LocStatic("Str_Tray_Mute"), Mute("player").ToolTip);
            Views.Save((FrameworkElement)window.Content, $"sound-{locale}-{theme}".ToLowerInvariant());
        }
        LocaleManager.Apply(Locale.EnUS);
        ThemeManager.Apply(Theme.Dark);
        window.RelocalizeDynamicUi();
        window.Width = window.MinWidth;
        Views.Pump(400);
        Views.Save((FrameworkElement)window.Content, "sound-narrow");

        // With no device there is nothing to set.
        sound.Unplugged = true;
        sound.Programs.Clear();
        sound.Say(SoundState.None);
        ShellWindowFixture.PumpUntil(() => !Sliders().Any());
        Assert.Contains(MenuBarTabBlendScenario.Descendants<TextBlock>(page), text => text.IsVisible && text.Text == MainWindow.LocStatic("Str_Tray_NoDevice"));
        Views.Save((FrameworkElement)window.Content, "sound-none");

        // Looking stops with the page out of view, and for good with the tab.
        tab.PcSettings.Open("power");
        Views.Pump(300);
        int looks = sound.Looks;
        Views.Pump(2500);
        Assert.Equal((looks, false), (sound.Looks, sound.Stopped));
        window.CloseTab_Click(new Button { Tag = tab }, new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        ShellWindowFixture.PumpUntil(() => tab.PcSettings == null);
        Assert.True(sound.Stopped);

        IEnumerable<Slider> Sliders() => MenuBarTabBlendScenario.Descendants<Slider>(page).Where(slider => slider.IsVisible);
        Slider Slider(string id) => Sliders().Single(slider => AutomationProperties.GetAutomationId(slider) == "Volume:" + id);
        ComboBox Device(string id) => PowerPageScenario.Box(page, id)!;
        Button Mute(string id) => MenuBarTabBlendScenario.Descendants<Button>(page).Single(button => AutomationProperties.GetAutomationId(button) == "Mute:" + id);
        void Click(string id) => Mute(id).RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
    }

    private sealed class SoundStandIn : ISound
    {
        private readonly Action<SoundState> _changed;
        private SoundState _state = new("Speakers (High Definition Audio Device)", 40, false);
        internal readonly List<string> Changes = [];
        internal readonly List<ProgramSound> Programs = [new("system", "", 100, false), new("browser", "Browser", 80, false), new("player", "Music player", 25, false)];
        internal int Looks, Input = 90;
        internal bool Stopped, Refuses, Unplugged, InputMuted;
        internal string Output = "speakers";

        public void LookAtDevices(Action<SoundDevices> found) => found(Unplugged ? new([], "", [], "", 0, false)
            : new([new("speakers", "Speakers (High Definition Audio Device)"), new("headset", "Headset")], Output, [new("mic", "Microphone (USB)")], "mic", Input, InputMuted));

        public void Use(string device, Action<bool> done)
        {
            Changes.Add("use " + device);
            if (!Refuses) Output = device;
            done(!Refuses);
        }

        public void SetInput(int percent)
        {
            Changes.Add("input " + percent);
            Input = percent;
        }

        public void MuteInput(bool muted) => InputMuted = muted;

        internal SoundStandIn(Action<SoundState> changed)
        {
            _changed = changed;
            changed(_state);
        }

        internal void Say(SoundState state) => _changed(_state = state);
        public void Check() { }

        public void Look(Action<IReadOnlyList<ProgramSound>> found)
        {
            Looks++;
            found([.. Programs]);
        }

        public void Set(int percent)
        {
            Changes.Add("device " + percent);
            Say(_state with { Percent = percent, Muted = false });
        }

        public void Mute(bool muted) => Say(_state with { Muted = muted });

        public void Set(string program, int percent)
        {
            Changes.Add(program + " " + percent);
            Change(program, sound => sound with { Percent = percent, Muted = false });
        }

        public void Mute(string program, bool muted)
        {
            Changes.Add($"{program} muted {muted}");
            Change(program, sound => sound with { Muted = muted });
        }

        private void Change(string program, Func<ProgramSound, ProgramSound> change)
        {
            int index = Programs.FindIndex(found => found.Id == program);
            Programs[index] = change(Programs[index]);
        }

        public void Stop() => Stopped = true;
    }
}
