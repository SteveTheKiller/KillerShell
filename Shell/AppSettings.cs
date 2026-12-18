using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Features.About;

// APP-OWNED: the App Settings window (Controls/AppSettingsDialog.xaml), opened by Ctrl+, or the
// gear under Theme on the rail. It holds every app-wide choice the About card used to carry
// (Start with Windows, Close to tray, the startup update check, What's new, the default terminal,
// open folders, the Recycle Bin question, shortcuts in menus, Clear all Data) and the file
// associations card that used to hang off the theme menu.
namespace KillerShell.Shell
{
    public partial class MainWindow : IAboutStartup, IAboutShell
    {
        /// <summary>The open window, null while it is closed. One at a time.</summary>
        private AppSettingsDialog? _appSettings;

        // The kit's Shell/About.cs and Shell/WhatsNew.cs still write these two by their old About
        // card names. They are detached boxes that only hold the value; the window's own boxes bind
        // to them, so the startup prompt's "Always check" box and the What's new card's box stay in
        // step with App Settings without either kit file changing.
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutWhatsNewCheck = new();

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

        /// <summary>Opens App Settings in a new window. With ":taskbar" after it, on that tab.</summary>
        internal const string AppSettingsFlag = "--settings", TaskbarSettingsTab = "taskbar";

        /// <summary>The tab a command line asks for, "" for the first one, or null when it doesn't ask for App Settings.</summary>
        internal static string? AppSettingsTab(string[] args)
            => args.Where(arg => string.Equals(arg, AppSettingsFlag, StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith(AppSettingsFlag + ":", StringComparison.OrdinalIgnoreCase))
                .Select(arg => arg.Substring(Math.Min(arg.Length, AppSettingsFlag.Length + 1))).FirstOrDefault();

        /// <summary>A start that is only for App Settings, which then shows with no window behind it.</summary>
        internal static bool SettingsAlone(string[] args) => AppSettingsTab(args) != null;

        /// <summary>For a window that is made to hold the settings and is never shown.</summary>
        internal void ShowSettingsAlone(string tab) => ShowAppSettings(tab);

        internal void ShowAppSettings() => ShowAppSettings("");

        private void ShowAppSettings(string tab)
        {
            if (_appSettings != null) { _appSettings.Activate(); return; }
            ThemeFlyout.IsOpen = false;

            var dlg = new AppSettingsDialog();
            if (IsVisible) dlg.Owner = this;
            else
            {
                // Nothing behind it to sit over, and it needs its own taskbar button to be found again.
                dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dlg.ShowInTaskbar = true;
                dlg.Icon = Icon;
            }
            Bind(dlg.StartupUpdateCheckBox, AboutStartupUpdateCheck);
            Bind(dlg.WhatsNewBox, AboutWhatsNewCheck);
            OnChoice(dlg.StartupUpdateCheckBox, _about.SetStartupCheck);
            OnChoice(dlg.WhatsNewBox, SetWhatsNewEnabled);                  // Shell/WhatsNew.cs
            OnChoice(dlg.StartWithWindowsBox, _about.SetStartWithWindows);
            OnChoice(dlg.DefaultTerminalBox, _about.SetDefaultTerminal);    // DefaultTerminal.cs
            OnChoice(dlg.OpenFoldersBox, _about.SetOpenFolders);            // Services/FolderOpenerSetting.cs
            // Ask before recycling a folder. This is the only way back after the delete prompt's
            // don't-ask-again box has been ticked.
            OnChoice(dlg.ConfirmFolderDeleteBox, on => ConfirmFolderDelete = on);   // FileCommands.cs
            WireTaskbarRows(dlg);                                // TaskbarSettings.cs
            WireMotionRows(dlg);                                 // MotionSettings.cs
            dlg.AssocRegisterBtn.Click += AssocToggle_Click;     // AssociationsCard.cs
            dlg.AssocSettingsBtn.Click += AssocSettings_Click;
            dlg.ClearDataButton.Click += ClearData_Click;

            _appSettings = dlg;
            try
            {
                FillAppSettings();
                if (string.Equals(tab, TaskbarSettingsTab, StringComparison.OrdinalIgnoreCase)) dlg.TaskbarTab.IsChecked = true;
                dlg.ShowDialog();
            }
            finally { _appSettings = null; }
        }

        private bool _showingChoices;   // a box is being set to what is saved, which is not a choice

        /// <summary>Checked and Unchecked, not Click: Narrator ticks a box without one.</summary>
        private void OnChoice(CheckBox box, Action<bool> save)
        {
            void Save(object? _, RoutedEventArgs __)
            {
                if (_showingChoices) return;
                _showingChoices = true;   // saving shows what was really kept, so a refused choice goes back
                try { save(box.IsChecked == true); }
                finally { _showingChoices = false; }
            }
            box.Checked += Save;
            box.Unchecked += Save;
        }

        private static void Bind(CheckBox shown, CheckBox value)
            => shown.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Binding(nameof(CheckBox.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });

        /// <summary>Reads every value fresh: the delete prompt's don't-ask-again box, another
        /// KillerShell window and Windows Settings can all change one while this window is shut.</summary>
        private void FillAppSettings()
        {
            if (_appSettings is not { } dlg) return;
            _showingChoices = true;
            try
            {
                _about.ShowSettings();                                 // Features/About/AboutController.Extras.cs
                SyncWhatsNewChecks();                                  // WhatsNew.cs
                dlg.ConfirmFolderDeleteBox.IsChecked = ConfirmFolderDelete;   // FileCommands.cs
            }
            finally { _showingChoices = false; }
            FolderColorChanged();                                  // FolderColorPicker.cs, back to black after Clear all Data
            ShowFolderColors(dlg);
            SyncTaskbarRows();
            SyncAssocCard();                                       // AssociationsCard.cs
        }

        /// <summary>Opens the window when KillerShell was started with --settings, as the KillerShell
        /// taskbar's menu does, or the shortcuts card for --shortcuts.</summary>
        private void ApplyStartupSettings()
        {
            if (AppSettingsTab(Environment.GetCommandLineArgs()) is { } tab)
                Dispatcher.BeginInvoke(new Action(() => ShowAppSettings(tab)),System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            else if (Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "--shortcuts", StringComparison.OrdinalIgnoreCase)))
                Dispatcher.BeginInvoke(new Action(() => Shortcuts_Click(this, new RoutedEventArgs())), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        /// <summary>Clear all Data. Wipes every saved preference and the temp files extracted from
        /// archives; the user's own files are not touched. Always asks.</summary>
        private void ClearData_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ConfirmDialog(Loc("Str_Dlg_ClearDataMsg"), "",
                                        Loc("Str_About_ClearData")) { Owner = (Window?)_appSettings ?? this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            App.ClearAllData();

            // The window shows the old value of a setting that was just deleted; put it back in step.
            FillAppSettings();
            SetTabStatusKey(_active, "Str_Status_DataCleared");
        }

        // ---- IAboutStartup, IAboutShell ----
        // AboutController reports what the registry and the settings actually hold through these, so
        // a refused write unchecks the box again. With the window shut there is nothing to show.

        bool IAboutStartup.StartWithWindows { set { if (_appSettings is { } s) s.StartWithWindowsBox.IsChecked = value; } }

        bool IAboutShell.DefaultTerminal        { set { if (_appSettings is { } s) s.DefaultTerminalBox.IsChecked = value; } }
        bool IAboutShell.DefaultTerminalEnabled { set { if (_appSettings is { } s) s.DefaultTerminalBox.IsEnabled = value; } }
        string IAboutShell.DefaultTerminalNote
        {
            set
            {
                if (_appSettings is not { } s) return;
                s.DefaultTerminalBox.ToolTip = value;
                s.DefaultTerminalNote.Text = value;
                System.Windows.Automation.AutomationProperties.SetHelpText(s.DefaultTerminalBox, value);
            }
        }
        bool IAboutShell.DefaultTerminalNoteVisible
        {
            set { if (_appSettings is { } s) s.DefaultTerminalNote.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
        }
        bool IAboutShell.OpenFolders        { set { if (_appSettings is { } s) s.OpenFoldersBox.IsChecked = value; } }
        bool IAboutShell.OpenFoldersEnabled { set { if (_appSettings is { } s) s.OpenFoldersBox.IsEnabled = value; } }
        string IAboutShell.OpenFoldersNote
        {
            set
            {
                if (_appSettings is not { } s) return;
                s.OpenFoldersBox.ToolTip = value;
                s.OpenFoldersNote.Text = value;
                System.Windows.Automation.AutomationProperties.SetHelpText(s.OpenFoldersBox, value);
            }
        }
        bool IAboutShell.OpenFoldersNoteVisible
        {
            set { if (_appSettings is { } s) s.OpenFoldersNote.Visibility = value ? Visibility.Visible : Visibility.Collapsed; }
        }

        bool IAboutShell.DemoPreview => DemoMode;
        bool IAboutShell.ConfirmShutdown() => ConfirmShutdown();
        void IAboutShell.CancelShutdown() => CancelShutdown();
    }
}
