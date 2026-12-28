using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What the pages of the Settings window say and do while something is going on, laid out without a window.</summary>
[Collection(NativeAccessibilityCollection.Name)]
public sealed class SettingsPagesTests
{
    [Fact]
    public Task TheUpdatePageTellsHowItStands() => RuntimeComponentProcess.Run(nameof(UpdatePageScenario), 120000);

    [Fact]
    public Task TheBluetoothPageHasOneRowForEachDevice() => RuntimeComponentProcess.Run(nameof(BluetoothPageScenario), 120000);

    /// <summary>The script that installs, over updates that only pretend to: it names each update and Windows' percent as it goes.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]   // Windows doesn't take the call that tells how far it is, and the updates go in all the same
    public void TheInstallScriptTellsHowFarItIs(bool tells)
    {
        const string first = "f6ce46c1-971c-43f9-a2aa-783df125f003", second = "0fa1201d-4330-4fa8-8ae9-b877473b6441";
        string windows = """
            function New-Object{param([Parameter(Position=0)]$TypeName,$ComObject)
              if($TypeName){return [pscustomobject]@{}}
              if($ComObject -like '*UpdateColl'){$l=[Collections.ArrayList]::new();$l|Add-Member ScriptMethod Item {param($n)$this[$n]} -Force;return ,$l}
              $s=[pscustomobject]@{ClientApplicationID=''}
              $s|Add-Member ScriptMethod CreateUpdateSearcher {$q=[pscustomobject]@{};$q|Add-Member ScriptMethod Search {[pscustomobject]@{Updates=@('FIRST','SECOND','11111111-1111-1111-1111-111111111111'|%{[pscustomobject]@{Identity=[pscustomobject]@{UpdateID=$_};EulaAccepted=$true;IsDownloaded=$true}})}};$q}
              $s|Add-Member ScriptMethod CreateUpdateDownloader {New-Work}
              $s|Add-Member ScriptMethod CreateUpdateInstaller {New-Work}
              $s}
            function New-Work{$w=[pscustomobject]@{Updates=$null}
              foreach($m in 'BeginDownload','BeginInstall'){$w|Add-Member ScriptMethod $m {if(-not TELLS){throw 'no'};$j=[pscustomobject]@{Turn=0};$j|Add-Member ScriptProperty IsCompleted {$this.Turn -ge 4};$j|Add-Member ScriptMethod GetProgress {$this.Turn++;[pscustomobject]@{CurrentUpdateIndex=[int][Math]::Floor(($this.Turn-1)/2);CurrentUpdatePercentComplete=$this.Turn*10}};$j|Add-Member ScriptMethod CleanUp {};$j}}
              foreach($m in 'EndDownload','EndInstall','Download','Install'){$w|Add-Member ScriptMethod $m {if($this.Updates.Count -ne 2){throw 'which'};[pscustomobject]@{ResultCode=2}}}
              $w};
            """.Replace("FIRST", first).Replace("SECOND", second).Replace("TELLS", tells ? "$true" : "$false");
        var told = new ConcurrentQueue<UpdateStep?>();
        using (var pipe = new ProgressPipe(line => told.Enqueue(WindowsUpdates.Step(line))))
        {
            Assert.True(AdminTask.RunAsUser(windows + WindowsUpdates.InstallScript([first, second], pipe.Name)));
            if (tells) Assert.True(SpinWait.SpinUntil(() => told.Count == 8, 5000));
        }
        UpdateStep[] all = [new(first, false, 10), new(first, false, 20), new(second, false, 30), new(second, false, 40),
            new(first, true, 10), new(first, true, 20), new(second, true, 30), new(second, true, 40)];
        Assert.Equal(tells ? all : [], told);
    }
}

public static class UpdatePageScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var windows = new UpdatesStandIn { Updates = UpdatesStandIn.Waiting };
            UpdatePage.Store = () => windows;
            var look = new SettingsLook("update");
            look.Page.Refresh();
            look.Until(() => Status(look) == "Ready to install: 4");
            Assert.Equal(["Security update", "Security update", "Driver", "Other Microsoft product"],
                UpdatesStandIn.Waiting.Select(update => Row(look, "Install:" + update.Id).Under));

            // Looking: the button that was pressed turns, stays readable, and does nothing a second time.
            windows.Hold();
            Views.Click(look.Part<Button>("CheckUpdates"));
            look.Until(() => Status(look) == "Checking for updates...");
            Assert.Equal(["CheckUpdates"], Turning(look));
            Assert.Equal(1, look.Part<Button>("CheckUpdates").Opacity);
            Assert.False(look.Part<Button>("InstallAll").IsEnabled);
            Views.Click(look.Part<Button>("CheckUpdates"));
            windows.LetGo();
            look.Until(() => Turning(look).Length == 0);
            Assert.Equal((1, "Ready to install: 4"), (windows.OnlineLooks, Status(look)));

            // Installing: the row Windows is at says how far it is, in Windows' own percent.
            windows.Hold();
            Views.Click(look.Part<Button>("InstallAll"));
            look.Until(() => Turning(look).Length == 1);
            Assert.Equal(["InstallAll"], Turning(look));   // Windows hasn't said yet which one it is at
            windows.Tell(new("b", false, 43));
            look.Until(() => Row(look, "Install:b").Under == "Downloading, 43%");
            Assert.Equal(["row Install:b"], Turning(look));
            Assert.Equal(look.Part<Button>("CheckUpdates").Opacity, look.Part<Button>("InstallAll").Opacity);   // none looks as if it could be pressed
            windows.Tell(new("c", true, 7));
            look.Until(() => Row(look, "Install:c").Under == "Installing, 7%");
            Assert.Equal(["row Install:c"], Turning(look));
            Assert.Equal("Security update", Row(look, "Install:b").Under);

            // With animations off nothing turns, and the words are enough.
            Anim.Enabled = false;
            windows.Tell(new("d", true, 1));
            look.Until(() => Row(look, "Install:d").Under == "Installing, 1%");
            Assert.Empty(Turning(look));
            Anim.Enabled = true;

            // What didn't go in is still there, and says so. A restart that waits is told when there is nothing else to say.
            windows.Fails = true;
            windows.LetGo();
            look.Until(() => Status(look).StartsWith("Windows couldn't finish"));
            Assert.Equal(4, windows.Updates.Count);
            windows.Fails = false;

            // A no to the administrator prompt is told as one, and the next click may ask again.
            const string no = "The administrator prompt was declined. Nothing was changed, and you can try again.";
            windows.Declines = true;
            Views.Click(look.Part<Button>("InstallAll"));
            look.Until(() => Status(look) == no);
            Assert.True(look.Part<Button>("InstallAll").IsEnabled);
            windows.Declines = false;
            Views.Click(look.Part<Button>("InstallAll"));
            look.Until(() => Status(look) == "Ready to install: 4");
            var products = look.Part<CheckBox>("OtherProducts");
            windows.Declines = true;
            products.RaiseEvent(new RoutedEventArgs(SwitchBox.AskedEvent, products));
            look.Until(() => Status(look) == no);
            Assert.True(products.IsChecked);
            windows.Declines = false;
            products.RaiseEvent(new RoutedEventArgs(SwitchBox.AskedEvent, products));
            look.Until(() => products.IsChecked == false);
            Assert.Equal("Ready to install: 4", Status(look));

            (windows.Updates, windows.Restarts) = ([], true);
            Views.Click(look.Part<Button>("CheckUpdates"));
            look.Until(() => Status(look) == "A restart is waiting.");
            Assert.True(look.Part<Button>("RestartForUpdates").IsEnabled);
            windows.Restarts = false;
            look.Page.Refresh();
            look.Until(() => Status(look) == "No updates found.");

            // Read out: what has no words but a mark on the screen, and a button by its word alone.
            Assert.Contains(look.Parts<TextBlock>(), text => AutomationProperties.GetName(text).StartsWith("Installed, "));
            Assert.Equal("Check for updates", UIElementAutomationPeer.CreatePeerForElement(look.Part<Button>("CheckUpdates")).GetName());
            Assert.False(windows.Closed);
            look.Close();
            Assert.True(windows.Closed);   // with it go the administrator's rights
        }
        finally { app.Shutdown(); }
    }

    private static string Status(SettingsLook look) => look.Part<TextBlock>("UpdateStatus").Text;

    internal static PcRow Row(SettingsLook look, string button)
    {
        for (var at = (FrameworkElement)look.Part<Button>(button).Parent; ; at = (FrameworkElement)at.Parent)
            if (at is PcRow row) return row;
    }

    /// <summary>What turns: a button by its id, or a row by its button's.</summary>
    internal static string[] Turning(SettingsLook look)
        => [.. look.Parts<BusyGlyph>().Where(glyph => glyph.Turns).Select(glyph =>
        {
            for (var at = (FrameworkElement)glyph.Parent; ; at = (FrameworkElement)at.Parent)
            {
                if (at is Button button) return AutomationProperties.GetAutomationId(button);
                if (at is PcRow row) return "row " + MenuBarTabBlendScenario.Descendants<Button>(row).Select(AutomationProperties.GetAutomationId).First();
            }
        })];
}

public static class BluetoothPageScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            using var bluetooth = new BluetoothDevicesStandIn();
            BluetoothPage.Store = () => bluetooth;
            var look = new SettingsLook("bluetooth");
            look.Page.Refresh();
            look.Until(() => Rows(look).Length > 1);

            // The connected ones first, one row for a device paired through two adapters, and two that share a name told apart.
            Assert.Equal(["Example Headset, Headphones, 02:00:00:00:00:12", "Example Keyboard, Keyboard", "Desk Speaker, Speaker", "Example Headset, Headphones, 02:00:00:00:00:13",
                "Example Mouse, Mouse", "Example Phone, Phone", "HX-20"], Rows(look));

            // Forgetting one forgets it on every adapter.
            Views.Click(look.Parts<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "Forget:Desk Speaker"));
            look.Until(() => Rows(look).Length == 6);
            Assert.Equal(2, bluetooth.Forgotten.Count);

            // Looking takes a while: the button turns, a line says so, and what is found gets its own rows.
            bluetooth.Hold();
            Views.Click(look.Part<Button>("BluetoothLook"));
            look.Until(() => UpdatePageScenario.Turning(look).Length == 1);
            Assert.Equal(["BluetoothLook"], UpdatePageScenario.Turning(look));
            Assert.Equal("Looking for devices...", look.Part<TextBlock>("BluetoothNearby").Text);
            bluetooth.LetGo();
            look.Until(() => Rows(look).Length == 8);
            Assert.Empty(UpdatePageScenario.Turning(look));
            Assert.Equal(["Example Gamepad, Game controller", "TV 55"], Rows(look).Skip(6));

            // Turned off, the switch is all there is.
            var on = look.Part<CheckBox>("BluetoothOn");
            on.RaiseEvent(new RoutedEventArgs(SwitchBox.AskedEvent, on));
            look.Until(() => Rows(look).Length == 0);
            Assert.False(on.IsChecked);
            for (var at = look.Part<Button>("BluetoothLook") as FrameworkElement; at!.Visibility == Visibility.Visible; at = (FrameworkElement)at.Parent)
                Assert.NotSame(look.Page, at);   // it is hidden before the page is reached

            // Something that throws leaves nothing turning.
            on.RaiseEvent(new RoutedEventArgs(SwitchBox.AskedEvent, on));
            look.Until(() => Rows(look).Length > 1);
            bluetooth.Throws = true;
            Views.Click(look.Part<Button>("BluetoothLook"));
            look.Until(() => look.Dialog.Message.Length > 0 && UpdatePageScenario.Turning(look).Length == 0);
            look.Close();
        }
        finally { app.Shutdown(); }
    }

    private static string[] Rows(SettingsLook look)
        => [.. look.Parts<PcRow>().Where(row => row.ActualHeight > 0 && MenuBarTabBlendScenario.Descendants<Button>(row).Any(button => button.ActualHeight > 0))
            .Select(row => row.Under.Length > 0 ? row.Title.Text + ", " + row.Under : row.Title.Text)
            .Select(words => words.Replace("\u200E", ""))];   // the marks that keep a name in its own direction
}
