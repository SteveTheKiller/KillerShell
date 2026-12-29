using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Everything that can be pressed, chosen, dragged or typed in on Settings' pages.</summary>
public sealed class SettingsInventoryTests
{
    [Fact]
    public Task NoPageLosesAnythingThatCanBeDoneOnIt() => RuntimeComponentProcess.Run(nameof(SettingsInventoryScenario), 240000);
}

public static class SettingsInventoryScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            string? evidence = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
            var lines = new List<string>();
            foreach (var part in SettingsMap.Parts)
            {
                using var pc = new PretendPc();
                var found = new SortedSet<string>(StringComparer.Ordinal);
                Look(part, pc, found, _ => { });
                if (part.Id == "time") Look(part, pc, found, one => one.Clock = TimeSyncState.Off);
                if (part.Id == "about") Look(part, pc, found, one => one.NextName = "NEW-PC");
                if (part.Id == "power") Look(part, pc, found, one => (one.HasBattery, one.Locked) = (false, PowerTime.Screen));
                lines.Add(part.Id + ": " + string.Join(" ", found));
            }
            if (!string.IsNullOrEmpty(evidence)) File.WriteAllLines(Path.Combine(evidence, "inventory.txt"), lines);
            Assert.True(Nameless.Count == 0, "A screen reader has no name for " + string.Join(", ", Nameless));
            foreach (var part in SettingsMap.Parts)
            {
                string line = lines.Single(one => one.StartsWith(part.Id + ": ", StringComparison.Ordinal));
                var missing = Expected.Single(one => one.StartsWith(part.Id + ": ", StringComparison.Ordinal)).Substring(part.Id.Length + 2).Split(' ').Except(line.Substring(part.Id.Length + 2).Split(' '));
                Assert.True(!missing.Any(), $"{part.Id} lost {string.Join(" ", missing)}");
            }
        }
        finally { app.Shutdown(); }
    }

    private static readonly SortedSet<string> Nameless = [];

    private static void Look(SettingsPart part, PretendPc pc, SortedSet<string> found, Action<PretendPc> change)
    {
        change(pc);
        var look = new SettingsLook(part.Id);
        PretendPc.FillOwn(look.Dialog);
        look.Dialog.Settings.Refresh();
        look.Settle(250);
        if (part.Id == "wifi")
        {
            Views.Click(look.Part<Button>("Join:Example Cafe"));   // asks for its password
            look.Settle(200);
            var password = look.Part<PasswordBox>("WifiPassword");
            password.Password = "example";
            if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE")))
            {
                foreach (var theme in new[] { Theme.Light, Theme.SE98, Theme.Dark })
                {
                    ThemeManager.LoadDict(theme, Accent.Blue);
                    look.Settle(200);
                    look.Save("wifi-password-" + theme);
                }
            }
            Assert.Same(look.Dialog.FindResource("TextFieldBrush"), password.Background);   // a field like the others, not a white one
            Assert.Same(look.Dialog.FindResource("DarkPasswordBox"), password.Style?.BasedOn);
        }
        var page = part.Own ? Own(look, part.Id) : look.Page;
        foreach (var control in MenuBarTabBlendScenario.Descendants<FrameworkElement>(page).Where(IsControl))
        {
            string id = AutomationProperties.GetAutomationId(control), kind = control is ToggleButton ? "check" : control is ButtonBase ? "button" : control.GetType().Name;
            if (id.Length == 0) id = control.Name;
            if (id.Length == 0) id = "unnamed";
            found.Add($"{kind}/{id.Replace(' ', '_')}");
            if (id != "unnamed" && control.Visibility == Visibility.Visible && control is not TextBox { IsReadOnly: true })
                if (string.IsNullOrEmpty(UIElementAutomationPeer.CreatePeerForElement(control)?.GetName())) Nameless.Add(part.Id + "/" + id);
        }
        look.Close();
    }

    private static FrameworkElement Own(SettingsLook look, string id) => id switch
    {
        "general" => look.Dialog.GeneralPage, "taskbar" => look.Dialog.TaskbarPage, "taskbarlook" => look.Dialog.BarLookPage, "clock" => look.Dialog.ClockPage,
        "animations" => look.Dialog.MotionPage, _ => look.Dialog.AssociationsPage,
    };

    private static bool IsControl(FrameworkElement element)
        => element.TemplatedParent == null && element is ButtonBase or ComboBox or Slider or TextBox or PasswordBox or DataGrid or ListBox or DisplayMap.Box && element.TemplatedParent == null;

    /// <summary>What the pages had before they got their new look, read off them then. Only the dead button that said "Default" on
    /// the default printer is left out.</summary>
    private static readonly string[] Expected =
    [
        "general: button/unnamed check/ConfirmFolderDeleteBox check/DefaultTerminalBox check/KillerIconsBox check/OpenFoldersBox check/ShowShortcutsBox check/StartWithWindowsBox check/StartupUpdateCheckBox check/WhatsNewBox",
        "wifi: PasswordBox/WifiPassword button/Forget:Example_Home button/Join:Example_Cafe button/Join:Example_Library button/Leave:Example_Home button/WifiJoin check/WifiOn",
        "network: ComboBox/DnsAssignment:7 ComboBox/IpAssignment:7 TextBox/Address:7 TextBox/Dns1:7 TextBox/Dns2:7 TextBox/Gateway:7 TextBox/Mask:7 TextBox/unnamed button/SaveNetwork:7 button/Vpn",
        "bluetooth: button/BluetoothLook button/Forget:Desk_Speaker button/Forget:Example_Headset button/Forget:Example_Keyboard button/Forget:Example_Mouse button/Forget:Example_Phone button/Forget:HX-20 check/BluetoothOn",
        "background: ComboBox/BackgroundFit ComboBox/BackgroundScreen ComboBox/BackgroundTurns TextBox/BackgroundCode button/BackgroundBrowse button/BackgroundClear button/BackgroundSlidesBrowse button/BackgroundSlidesOff button/BackgroundUseColor button/unnamed check/BackgroundShuffle",
        "colors: ComboBox/ColorMode button/unnamed check/AccentBars check/Transparency",
        "animations: ComboBox/MotionLevel Slider/MotionSpeed",
        "taskbar: ComboBox/TaskbarAltTab ComboBox/TaskbarMenuPlace ComboBox/TaskbarWinTab check/DesktopBox check/TaskbarAllWindows check/TaskbarBox check/TaskbarHideWindows check/TaskbarWinApps check/TaskbarWinKey check/TaskbarWinR",
        "taskbarlook: BarPartsList/TaskbarParts ComboBox/TaskbarDock ComboBox/TaskbarEdge ComboBox/TaskbarPreviews ComboBox/TaskbarTheme ComboBox/TaskbarWhich Slider/TaskbarSize button/TaskbarPartBack button/TaskbarPartOn check/TaskbarAutoHide check/TaskbarGroup check/TaskbarNames check/TaskbarPreviewFrame check/TaskbarPreviewTitle check/TaskbarSameAccent check/TaskbarSameEverywhere check/TaskbarTray",
        "clipboard: ComboBox/ClipboardKeep button/ClipboardClearAll check/ClipboardOn check/ClipboardRemote check/ClipboardWinV",
        "notifications: button/DoNotDisturb button/NotifyApps check/NotifyLock check/NotifyOn check/NotifySound",
        "time: ComboBox/DateFormat ComboBox/TimeFormat ComboBox/TimeZone TextBox/ClockDate TextBox/ClockTime button/ClockSet button/TimeSyncNow check/TimeAutomatic",
        "clock: ComboBox/TaskbarClockColor ComboBox/TaskbarClockFont ComboBox/TaskbarClockSize ComboBox/TaskbarClockStyle ComboBox/TaskbarDate ComboBox/TaskbarTime check/TaskbarClockSeconds",
        @"display: Box/Monitor:\\.\DISPLAY1 Box/Monitor:\\.\DISPLAY2 ComboBox/DisplayLayout ComboBox/Orientation ComboBox/RefreshRate ComboBox/Resolution ComboBox/Screen button/KeepDisplay button/MakeMain button/UndoDisplay",
        "night: ComboBox/NightFrom ComboBox/NightTo Slider/NightWarmth check/NightLight",
        "sound: ComboBox/InputDevice ComboBox/OutputDevice Slider/Volume:InputVolume Slider/Volume:Volume Slider/Volume:browser Slider/Volume:player Slider/Volume:system button/Mute:InputVolume button/Mute:Volume button/Mute:browser button/Mute:player button/Mute:system",
        "mouse: Slider/PointerSpeed Slider/ScrollLines Slider/TouchpadSpeed check/NaturalScrolling check/SwapButtons check/TapToClick check/TouchpadWithMouse check/TwoFingerTap",
        "keyboard: ComboBox/KeyboardLayout Slider/RepeatDelay Slider/RepeatRate button/LanguageSettings",
        "printers: button/AddPrinter button/DefaultPrinter:Example_Laser button/DefaultPrinter:Microsoft_Print_to_PDF button/Queue:Example_Laser button/Queue:Example_Photo button/Queue:Microsoft_Print_to_PDF button/RemovePrinter:Example_Laser button/RemovePrinter:Example_Photo button/RemovePrinter:Microsoft_Print_to_PDF check/ManagedPrinter",
        "power: ComboBox/HibernateOnBattery ComboBox/HibernatePluggedIn ComboBox/LidOnBattery ComboBox/LidPluggedIn ComboBox/PowerButtonOnBattery ComboBox/PowerButtonPluggedIn ComboBox/PowerPlan ComboBox/ScreenOnBattery ComboBox/ScreenPluggedIn ComboBox/SleepButtonOnBattery ComboBox/SleepButtonPluggedIn ComboBox/SleepOnBattery ComboBox/SleepPluggedIn",
        "storage: button/DiskCleanup button/EmptyBin button/StorageAnalyzer button/StorageSense",
        "installed: DataGrid/unnamed TextBox/FindInstalled button/UninstallProgram",
        "apps: ComboBox/Default.htm ComboBox/Default.jpg ComboBox/Default.mp3 ComboBox/Default.mp4 ComboBox/Default.pdf ComboBox/Default.txt ComboBox/Default.zip ComboBox/Defaulthttp ComboBox/Defaultmailto",
        "associations: button/AssocRegisterBtn button/AssocSettingsBtn check/AssocAllUsers",
        "startup: DataGrid/unnamed",
        "access: check/AccessContrast check/AccessSonar check/AccessSticky check/AccessStill check/AccessVanish",
        "privacy: button/Change:Camera button/Change:Location button/Change:Microphone",
        "update: button/ActiveHours button/CheckUpdates button/Install:a button/Install:b button/Install:c button/Install:d button/InstallAll button/PauseUpdates button/RestartForUpdates check/OtherProducts",
        "about: TextBox/PcName TextBox/unnamed button/Accounts button/CopyPcInfo button/RenamePc button/RestartPc",
    ];
}
