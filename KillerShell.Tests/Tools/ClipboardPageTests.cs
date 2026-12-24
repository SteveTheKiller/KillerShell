using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The clipboard history's part of Settings, laid out without a window, over a history that is only pretended.</summary>
public sealed class ClipboardPageTests
{
    [Fact]
    public Task TheClipboardHistoryIsSetOnTheTaskbarsPage() => RuntimeComponentProcess.Run(nameof(ClipboardPageScenario), 120000);

    [EvidenceFact]
    public Task PicturesOfIt() => RuntimeComponentProcess.Run(nameof(ClipboardPagePictures), 120000);
}

/// <summary>A clipboard history with settings and nothing in it.</summary>
internal sealed class ClipboardStandIn : IClipboardStore
{
    internal ClipboardState State = new(Allowed: true, On: true, ClipKeep.Week, Remote: false, WinV: false, BarIsOn: true, ShortcutWorks: true);
    internal readonly List<string> Done = [];

    public ClipboardState Read() { lock (Done) return State; }
    public void Turn(bool on) => Do("turn " + on, state => state with { On = on });
    public void KeepFor(ClipKeep keep) => Do("keep " + keep, state => state with { Keep = keep });
    public void TakeRemote(bool on) => Do("remote " + on, state => state with { Remote = on });
    public void TakeWinV(bool on) => Do("win+v " + on, state => state with { WinV = on });
    public void Clear() => Do("clear", state => state);

    private void Do(string what, Func<ClipboardState, ClipboardState> change) { lock (Done) { Done.Add(what); State = change(State); } }
}

public static class ClipboardPageScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var pc = new PretendPc();
            var clipboard = new ClipboardStandIn();
            ClipboardPage.Store = () => clipboard;
            var asked = new List<string>();
            bool agrees = false;
            PcPage.Confirm = (_, question, button) => { asked.Add($"{question} [{button}]"); return agrees; };

            var look = new SettingsLook("clipboard");
            Assert.Equal(("Str_Settings_Taskbar", "clipboard"), (look.Dialog.Settings.Entry!.NameKey, look.Dialog.Settings.Part));
            Assert.Equal(Visibility.Hidden, look.Dialog.WindowsButton.Visibility);   // Windows' own history is another one
            Assert.Empty(clipboard.Done);

            var on = look.Part<CheckBox>("ClipboardOn");
            var keep = look.Part<ComboBox>("ClipboardKeep");
            var remote = look.Part<CheckBox>("ClipboardRemote");
            var winV = look.Part<CheckBox>("ClipboardWinV");
            var clear = look.Part<Button>("ClipboardClearAll");
            void Show() { look.Page.Refresh(); look.Settle(150); }
            Show();
            Assert.Equal((true, false, false, "7 days"), (on.IsChecked, remote.IsChecked, winV.IsChecked, ((ComboBoxItem)keep.SelectedItem).Content));
            Assert.Equal(["Until restart", "1 day", "7 days", "30 days", "Until cleared"], keep.Items.Cast<ComboBoxItem>().Select(item => item.Content));
            Assert.Contains("Win+Alt+V opens it.", Words(look));

            // Off and clearing take the pins along, so both ask first. A no leaves everything as it was.
            Press(on);
            look.Settle(150);
            Views.Click(clear);
            look.Settle(150);
            Assert.True(on.IsChecked);
            Assert.Empty(clipboard.Done);
            Assert.Equal(["Turning this off deletes everything in the clipboard history, pins included. Turn it off? [Yes]",
                "Delete everything in the clipboard history, pins included? [Delete]"], asked);

            agrees = true;
            Views.Click(clear);
            keep.SelectedIndex = 0;
            Press(remote);
            look.Settle(150);
            Press(winV);
            look.Settle(150);
            Assert.True(winV.IsChecked);
            Assert.Contains("Win+Alt+V opens it.", Words(look));   // which it still does, in an administrator's window too
            Press(on);
            look.Settle(150);
            Assert.Equal(["clear", "keep Restart", "remote True", "win+v True", "turn False"], clipboard.Done);
            Assert.False(keep.IsEnabled || remote.IsEnabled || winV.IsEnabled || clear.IsEnabled);
            Assert.DoesNotContain("Win+Alt+V opens it.", Words(look));

            asked.Clear();
            Press(on);
            look.Settle(150);
            Assert.Equal((0, "turn True", true), (asked.Count, clipboard.Done.Last(), keep.IsEnabled));

            clipboard.State = clipboard.State with { ShortcutWorks = false };
            Show();
            const string taken = "Another program already uses Win+Alt+V. Open the history from the KillerShell menu.", needsBar = "It only works while the KillerShell taskbar is on.";
            Assert.Contains(taken, Words(look));

            clipboard.State = clipboard.State with { BarIsOn = false };
            Show();
            Assert.Contains(needsBar, Words(look));
            Assert.DoesNotContain(taken, Words(look));

            clipboard.State = clipboard.State with { Allowed = false, On = false };
            Show();
            Assert.Contains("Your organization has turned off clipboard history.", Words(look));
            Assert.DoesNotContain(needsBar, Words(look));
            Assert.False(on.IsEnabled || keep.IsEnabled || clear.IsEnabled);

            // The other parts of this page have nothing in Windows' settings either.
            look.Dialog.Open("taskbar");
            Assert.Equal(Visibility.Hidden, look.Dialog.WindowsButton.Visibility);
            look.Close();
        }
        finally { app.Shutdown(); }
    }

    private static void Press(CheckBox box) => box.RaiseEvent(new RoutedEventArgs(SwitchBox.AskedEvent, box));

    private static string[] Words(SettingsLook look) => [.. MenuBarTabBlendScenario.Descendants<TextBlock>(look.Page).Where(text => Shown(text, look.Page)).Select(text => text.Text)];

    // Without a window nothing counts as visible, so what it stands in is asked, up to its page.
    private static bool Shown(FrameworkElement element, FrameworkElement page)
    {
        for (DependencyObject up = element; up is FrameworkElement one && up != page; up = System.Windows.Media.VisualTreeHelper.GetParent(one))
            if (one.Visibility != Visibility.Visible) return false;
        return true;
    }
}

public static class ClipboardPagePictures
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var pc = new PretendPc();
            foreach (var (name, theme, locale) in new[] { ("dark", Theme.Dark, Locale.EnUS), ("light", Theme.Light, Locale.EnUS), ("98se", Theme.SE98, Locale.EnUS), ("german", Theme.Dark, Locale.De), ("persian", Theme.Dark, Locale.FaIR) })
            {
                ThemeManager.LoadDict(theme, Accent.Blue);
                LocaleManager.Apply(locale);
                foreach (var (state, change) in new (string, Func<ClipboardState, ClipboardState>)[] { ("on", state => state with { WinV = true }), ("taken", state => state with { ShortcutWorks = false }),
                    ("off", state => state with { On = false, ShortcutWorks = false }), ("nobar", state => state with { BarIsOn = false }), ("policy", state => state with { Allowed = false, On = false }) })
                {
                    if (state != "on" && theme != Theme.Dark) continue;
                    var clipboard = new ClipboardStandIn();
                    clipboard.State = change(clipboard.State);
                    ClipboardPage.Store = () => clipboard;
                    var look = new SettingsLook("clipboard");
                    look.Dialog.FlowDirection = LayoutDirection.Current;   // a window takes it as it opens, and this one never does
                    PretendPc.FillOwn(look.Dialog);
                    look.Page.Refresh();
                    look.Settle(300);
                    look.Save($"clipboard-{state}-{name}");
                    look.Close();
                }
            }
        }
        finally { app.Shutdown(); }
    }
}
