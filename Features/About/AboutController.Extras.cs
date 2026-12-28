using System;
using System.ComponentModel;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Features.About
{
    /// <summary>KillerShell's own settings rows, shown in App Settings: the default terminal and
    /// open folders checkboxes, each with whether it takes a click and its note, plus the --demo
    /// preview and the unsaved documents check before an update closes the app.</summary>
    internal interface IAboutShell
    {
        /// <summary>The "Use KillerShell as the default terminal" checkbox, under Close to system
        /// tray: whether it is on, whether it takes a click, and its tooltip.</summary>
        bool DefaultTerminal { set; }
        bool DefaultTerminalEnabled { set; }
        string DefaultTerminalNote { set; }

        /// <summary>Whether the note also shows as text under the checkbox.</summary>
        bool DefaultTerminalNoteVisible { set; }

        /// <summary>The "Open folders in KillerShell" checkbox, under the default terminal one,
        /// with the same four parts.</summary>
        bool OpenFolders { set; }
        bool OpenFoldersEnabled { set; }
        string OpenFoldersNote { set; }
        bool OpenFoldersNoteVisible { set; }

        /// <summary>True under --demo, where the card is rendered in its signed state so marketing
        /// captures from an unsigned local build match the release (DemoMode.cs).</summary>
        bool DemoPreview { get; }

        /// <summary>Checks unsaved documents before starting a relaunch that cannot be canceled.</summary>
        bool ConfirmShutdown();
        /// <summary>What runs in the window's terminals, as MainWindow.RunningIn has it.</summary>
        string? RunningHere();

        /// <summary>Restores close prompts when a relaunch fails.</summary>
        void CancelShutdown();

        /// <summary>Closes the app so the waiting update can finish. False when it stays open.</summary>
        bool ExitForUpdate();
    }

    /// <summary>
    /// APP-OWNED: KillerShell's additions to the shared AboutController (kit file
    /// Features/About/AboutController.cs). Kept out of the kit drift check.
    /// </summary>
    internal sealed partial class AboutController
    {
        private IAboutShell? Shell => _host as IAboutShell;

        /// <summary>Fills the App Settings window (Shell/AppSettings.cs) with what the settings and
        /// the registry hold right now. The About card carried these rows once; it shows none of
        /// them now, so its own Show leaves them alone.</summary>
        internal void ShowSettings()
        {
            _host.StartupUpdateCheck = StartupCheckEnabled;
            if (_host is IAboutStartup startup)
                startup.StartWithWindows = KillerFamily.Deployment.StartupRegistration.IsEnabled(AppInfo.DisplayName);
            if (_host is IAboutTray tray) tray.CloseToTray = CloseToTrayEnabled;
            ShowDefaultTerminal(App.DefaultTerminalSetting());   // DefaultTerminal.cs
            ShowOpenFolders(App.FolderOpenerSetting());
        }

        // --demo previews the signed card (DemoMode.cs), using the real cert values.
        partial void AdjustSignature(ref bool valid, ref string subject, ref string thumbprint)
        {
            if (Shell?.DemoPreview != true) return;
            valid = true;
            subject = AppInfo.DemoSubject;
            thumbprint = AppInfo.DemoThumbprint;
        }

        // CodeSignature reports its placeholders in English; the card shows them translated.
        partial void ShownValue(ref string value)
        {
            if (value == "(none)") value = _host.Loc("Str_About_None");
            else if (value == "(unavailable)") value = _host.Loc("Str_About_Unavailable");
        }

        // Captures stay clean under --demo.
        partial void SkipStartupCheck(ref bool skip) => skip |= Shell?.DemoPreview == true;

        // Nobody expects an update to end what runs in a terminal.
        partial void UpdateQuestion(ConfirmDialog question) => global::KillerShell.Shell.MainWindow.NameRunning(question, Shell?.RunningHere());

        // Checked after the download: documents can change while it is in progress.
        partial void ConfirmUpdateShutdown(ref bool proceed)
        {
            if (Shell is { } shell) proceed = shell.ConfirmShutdown();
        }

        partial void UpdateShutdownCanceled() => Shell?.CancelShutdown();

        // The app stayed usable while the new version got ready, so what changed since is asked about here.
        partial void ShutdownForUpdate(ref bool handled)
        {
            if (Shell is not { } shell) return;
            handled = true;
            if (shell.ExitForUpdate()) return;
            // Off this thread, because ending the waiting copy can take a moment. The button comes back once it's gone.
            if (SelfUpdate.Pending is { } waiting) System.Threading.Tasks.Task.Run(waiting.Cancel);
        }

        /// <summary>Turns KillerShell on or off as the default terminal from the About checkbox,
        /// then shows what the registry actually holds, so a refused write unchecks the box again.</summary>
        internal void SetDefaultTerminal(bool enabled)
        {
            var setting = App.DefaultTerminalSetting();   // DefaultTerminal.cs
            try
            {
                if (enabled) setting.TurnOn();
                else setting.TurnOff();
            }
            catch { /* shown below as whatever the registry kept */ }
            ShowDefaultTerminal(setting);
        }

        private void ShowDefaultTerminal(DefaultTerminalSetting setting)
        {
            if (Shell is not { } shell) return;
            shell.DefaultTerminal        = setting.State == DefaultTerminalState.On;
            shell.DefaultTerminalEnabled = setting.CanChange;
            shell.DefaultTerminalNote    = _host.Loc(setting.NoteKey);
            shell.DefaultTerminalNoteVisible = setting.ShowsNote;
        }

        /// <summary>Turns "Open folders in KillerShell" on or off from the About checkbox, then
        /// shows what the registry actually holds.</summary>
        internal void SetOpenFolders(bool enabled)
        {
            var setting = App.FolderOpenerSetting();   // DefaultTerminal.cs
            try
            {
                if (enabled) setting.TurnOn();
                else setting.TurnOff();
            }
            catch { /* shown below as whatever the registry kept */ }
            App.NotifyAssociationsChanged();
            ShowOpenFolders(setting);
        }

        private void ShowOpenFolders(FolderOpenerSetting setting)
        {
            if (Shell is not { } shell) return;
            shell.OpenFolders            = setting.State == FolderOpenerState.On;
            shell.OpenFoldersEnabled     = setting.CanChange;
            shell.OpenFoldersNote        = _host.Loc(setting.NoteKey);
            shell.OpenFoldersNoteVisible = setting.ShowsNote;
        }

        partial void UpdateNotVerified(Exception failure)
        {
            // The download arrived but was refused, so the releases page is no remedy: say so.
            new ConfirmDialog(AppInfo.DisplayName, _host.Loc("Str_About_UpdateNotVerified"), _host.Loc("Str_Btn_OK"), notice: true) { Owner = _host.Window }.ShowDialog();
        }

        partial void UpdateHandoffFailed(Exception failure)
        {
            if (!OffersManualDownload(failure)) return;
            var dialog = new ConfirmDialog(AppInfo.DisplayName, string.Format(_host.Loc("Str_About_UpdateHandoffFailed"), HandoffReason(failure, _host.Loc)),
                _host.Loc("Str_Btn_Yes"), _host.Loc("Str_Btn_Cancel")) { Owner = _host.Window };
            dialog.ShowDialog();
            if (dialog.Confirmed) WebLink.Open(UpdateService.ReleasesUrl);
        }

        /// <summary>Whether a failed hand-off tells the user and offers the releases page. Declining the UAC
        /// prompt (Win32 1223) is the user's own answer, so it stays quiet.</summary>
        internal static bool OffersManualDownload(Exception failure)
            => !(failure is Win32Exception { NativeErrorCode: 1223 });

        /// <summary>The reason line of the failed hand-off dialog. The exit code of an elevated helper
        /// or of the new version's copy is explained in the interface language; any other failure keeps its own message.</summary>
        internal static string HandoffReason(Exception failure, Func<string, string> loc)
        {
            if (failure is Services.UpdateCopyException { ExitCode: null }) return loc("Str_About_UpdateCopyTimedOut");
            int? exitCode = (failure as Services.UpdateHelperException)?.ExitCode ?? (failure as Services.UpdateCopyException)?.ExitCode;
            return exitCode is int code
                ? code switch
                {
                    KillerFamily.Deployment.InstallerExitCodes.SecurityRejected => loc("Str_About_UpdateHelperRefused"),
                    KillerFamily.Deployment.InstallerExitCodes.Busy => loc("Str_About_UpdateHelperBusy"),
                    KillerFamily.Deployment.InstallerExitCodes.DiskFull => loc("Str_About_UpdateHelperDiskFull"),
                    KillerFamily.Deployment.InstallerExitCodes.AccessDenied => loc("Str_About_UpdateHelperDenied"),
                    _ => string.Format(loc("Str_About_UpdateHelperFailed"), code.ToString(System.Globalization.CultureInfo.InvariantCulture)),
                }
                : failure.Message;
        }
    }
}
