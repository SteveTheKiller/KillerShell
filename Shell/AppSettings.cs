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
    public partial class MainWindow : IAboutStartup, IAboutTray, IAboutShell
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

        internal void ShowAppSettings()
        {
            if (_appSettings != null) { _appSettings.Activate(); return; }
            ThemeFlyout.IsOpen = false;

            var dlg = new AppSettingsDialog { Owner = this };
            Bind(dlg.StartupUpdateCheckBox, AboutStartupUpdateCheck);
            Bind(dlg.WhatsNewBox, AboutWhatsNewCheck);
            dlg.StartupUpdateCheckBox.Click += AboutStartupUpdateCheck_Click;   // Shell/About.cs
            dlg.WhatsNewBox.Click += AboutWhatsNewCheck_Click;                 // Shell/WhatsNew.cs
            dlg.StartWithWindowsBox.Click += (_, _) => _about.SetStartWithWindows(dlg.StartWithWindowsBox.IsChecked == true);
            dlg.CloseToTrayBox.Click += (_, _) => _about.SetCloseToTray(dlg.CloseToTrayBox.IsChecked == true);
            dlg.DefaultTerminalBox.Click += (_, _) => _about.SetDefaultTerminal(dlg.DefaultTerminalBox.IsChecked == true);   // DefaultTerminal.cs
            dlg.OpenFoldersBox.Click += (_, _) => _about.SetOpenFolders(dlg.OpenFoldersBox.IsChecked == true);               // Services/FolderOpenerSetting.cs
            // Ask before recycling a folder. This is the only way back after the delete prompt's
            // don't-ask-again box has been ticked.
            dlg.ConfirmFolderDeleteBox.Click += (_, _) => ConfirmFolderDelete = dlg.ConfirmFolderDeleteBox.IsChecked == true;   // FileCommands.cs
            dlg.TaskbarBox.Checked += TaskbarBox_Changed;     // not Click: Narrator ticks a box without one
            dlg.TaskbarBox.Unchecked += TaskbarBox_Changed;
            dlg.AssocRegisterBtn.Click += AssocToggle_Click;     // AssociationsCard.cs
            dlg.AssocSettingsBtn.Click += AssocSettings_Click;
            dlg.ClearDataButton.Click += ClearData_Click;

            _appSettings = dlg;
            try
            {
                FillAppSettings();
                dlg.ShowDialog();
            }
            finally { _appSettings = null; }
        }

        private static void Bind(CheckBox shown, CheckBox value)
            => shown.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty,
                new Binding(nameof(CheckBox.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });

        /// <summary>Reads every value fresh: the delete prompt's don't-ask-again box, another
        /// KillerShell window and Windows Settings can all change one while this window is shut.</summary>
        private void FillAppSettings()
        {
            if (_appSettings is not { } dlg) return;
            _about.ShowSettings();                                 // Features/About/AboutController.Extras.cs
            SyncWhatsNewChecks();                                  // WhatsNew.cs
            dlg.ConfirmFolderDeleteBox.IsChecked = ConfirmFolderDelete;   // FileCommands.cs
            SyncTaskbarRows();
            SyncAssocCard();                                       // AssociationsCard.cs
        }

        /// <summary>Opens the window when KillerShell was started with --settings, as the KillerShell
        /// taskbar's menu does.</summary>
        private void ApplyStartupSettings()
        {
            if (Array.Exists(Environment.GetCommandLineArgs(), a => string.Equals(a, "--settings", StringComparison.OrdinalIgnoreCase)))
                Dispatcher.BeginInvoke(new Action(ShowAppSettings), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
        }

        // ---- The KillerShell taskbar (Desktop/) ----

        private async void TaskbarBox_Changed(object sender, RoutedEventArgs e)
        {
            if (_appSettings is not { } dlg) return;
            bool on = dlg.TaskbarBox.IsChecked == true;
            if (on == TaskbarSwitch.IsOn) return;   // SyncTaskbarRows showing what is already so
            dlg.TaskbarBox.IsEnabled = false;   // until the taskbar has really come or gone
            await System.Threading.Tasks.Task.Run(() => TaskbarSwitch.Set(on));
            SyncTaskbarRows();
        }

        private void SyncTaskbarRows()
        {
            if (_appSettings is not { } dlg) return;
            bool on = TaskbarSwitch.IsOn, allowed = on || TaskbarSwitch.CanTurnOn;
            dlg.TaskbarBox.IsChecked = on;
            dlg.TaskbarBox.IsEnabled = allowed;
            dlg.TaskbarNote.Text = !allowed ? Loc("Str_Taskbar_NotAdmin") : BarShortcut.Works(on) ? Loc("Str_Taskbar_Keyboard") : "";
            dlg.TaskbarNote.Visibility = dlg.TaskbarNote.Text.Length > 0 ? Visibility.Visible : Visibility.Collapsed;
            System.Windows.Automation.AutomationProperties.SetHelpText(dlg.TaskbarBox, dlg.TaskbarNote.Text);

            dlg.TaskbarScreens.Children.Clear();
            var screens = BarScreens.Connected();
            if (!on || screens.Count < 2) return;
            var chosen = BarScreens.Pick(screens, App.GetSetting(BarScreens.Setting));
            foreach (var screen in screens.OrderBy(s => s.Device, StringComparer.OrdinalIgnoreCase))
            {
                var (width, height) = DesktopNative.ResolutionOf(screen);
                var box = new CheckBox
                {
                    IsChecked = chosen.Contains(screen),
                    Style = (Style)dlg.FindResource("SettingsCheck"),
                    Content = new TextBlock
                    {
                        Text = string.Format(Loc(screen.IsMain ? "Str_Taskbar_MainMonitor" : "Str_Taskbar_Monitor"),
                            screen.Device.TrimStart('\\', '.').Replace("DISPLAY", ""), Services.BidiText.Isolate(width + " x " + height)),
                        TextWrapping = TextWrapping.Wrap,
                    },
                };
                box.SetResourceReference(ForegroundProperty, "TextBrush");
                // The taskbar watches the settings and moves by itself (Desktop/Bars.cs).
                void Choose(object? _, RoutedEventArgs __) => App.SetSetting(BarScreens.Setting, BarScreens.Choose(
                    BarScreens.Connected(), App.GetSetting(BarScreens.Setting), screen.Id, box.IsChecked == true));
                box.Checked += Choose;
                box.Unchecked += Choose;
                dlg.TaskbarScreens.Children.Add(box);
            }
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

        // ---- IAboutStartup, IAboutTray, IAboutShell ----
        // AboutController reports what the registry and the settings actually hold through these, so
        // a refused write unchecks the box again. With the window shut there is nothing to show.

        bool IAboutStartup.StartWithWindows { set { if (_appSettings is { } s) s.StartWithWindowsBox.IsChecked = value; } }
        bool IAboutTray.CloseToTray         { set { if (_appSettings is { } s) s.CloseToTrayBox.IsChecked = value; } }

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
