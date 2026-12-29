using System;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using KillerShell.Controls;
using KillerShell.Desktop;
using KillerShell.Features.About;
using KillerShell.Services;

// APP-OWNED: the Settings window (Controls/AppSettingsDialog.xaml), opened by Ctrl+, or the
// gear under Theme on the rail. KillerShell's own parts of its pages, filled here, hold every app-wide
// choice the About card used to carry (Start with Windows, the startup update check, What's new, the
// default terminal, open folders, the Recycle Bin question, shortcuts in menus, Clear all Data) and the
// file associations card that used to hang off the theme menu.
namespace KillerShell.Shell
{
    public partial class MainWindow : IAboutStartup, IAboutShell
    {
        /// <summary>The open window, null while it is closed. There is one for the whole program.</summary>
        private static AppSettingsDialog? _appSettings;

        // The kit's Shell/About.cs and Shell/WhatsNew.cs still write these two by their old About
        // card names. They are detached boxes that only hold the value; the window's own boxes bind
        // to them, so the startup prompt's "Always check" box and the What's new card's box stay in
        // step with Settings without either kit file changing.
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutWhatsNewCheck = new();

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

        /// <summary>Opens Settings. With a page's name after a colon, as in --settings:taskbar, on that page.</summary>
        internal const string AppSettingsFlag = "--settings", TaskbarSettingsTab = "taskbar";

        /// <summary>The page a command line asks for, "" for the first one, or null when it doesn't ask for KillerShell's settings.</summary>
        internal static string? AppSettingsTab(string[] args)
            => args.Where(arg => string.Equals(arg, AppSettingsFlag, StringComparison.OrdinalIgnoreCase)
                    || arg.StartsWith(AppSettingsFlag + ":", StringComparison.OrdinalIgnoreCase))
                .Select(arg => arg.Substring(Math.Min(arg.Length, AppSettingsFlag.Length + 1))).FirstOrDefault();

        /// <summary>A start that is only for KillerShell's settings, which then show with no window behind them.</summary>
        internal static bool SettingsAlone(string[] args) => AppSettingsTab(args) != null;

        internal void ShowAppSettings() => ShowAppSettings("");

        /// <summary>Opens Settings on the page a name stands for (Tools/SettingsMap.cs). Without one it stays where it is while it is
        /// open, and starts on General otherwise.</summary>
        internal void ShowAppSettings(string tab) => OpenSettings(dlg => dlg.Open(tab));

        /// <summary>The size someone gave the window by its edges. Without one it opens as wide as its pages need, and high enough
        /// for every tab when the screen has the room.</summary>
        internal const string SettingsSizeSetting = "SettingsWindowSize";

        private void KeepSize(AppSettingsDialog dlg)
        {
            string[] saved = (App.GetSetting(SettingsSizeSetting) ?? "").Split('x');
            if (saved.Length == 2 && int.TryParse(saved[0], NumberStyles.None, CultureInfo.InvariantCulture, out int width)
                && int.TryParse(saved[1], NumberStyles.None, CultureInfo.InvariantCulture, out int height))
                (dlg.Width, dlg.Height, dlg.HasOwnSize) = (width, height, true);
            else
            {
                // It opens over this window, or without one on the screen the pointer is on.
                var pointer = System.Windows.Forms.Cursor.Position;
                var over = DesktopNative.BoundsOf(new System.Windows.Interop.WindowInteropHelper(this).Handle);
                dlg.OpenTall(SavedWindowBounds.RoomAt(IsVisible ? new Rect(over.Left, over.Top, over.Width, over.Height) : new Rect(pointer.X, pointer.Y, 0, 0),
                    SavedWindowBounds.ReadScreens(out _)) / KillerFamily.Windowing.DialogScale.Of(this));   // it is drawn at the app's size
            }
            dlg.SizedByHand = () =>
            {
                Size size = dlg.TakeSize(dlg.RenderSize);
                App.SetSetting(SettingsSizeSetting, FormattableString.Invariant($"{size.Width:0}x{size.Height:0}"));
            };
        }

        /// <summary>Brings the Settings window up, or forward when it is open already, on the page <paramref name="go"/> picks.</summary>
        private void OpenSettings(Action<AppSettingsDialog> go)
        {
            ThemeFlyout.IsOpen = false;
            if (_appSettings is { } open && !DialogFade.Leaving(open))
            {
                if (open.WindowState == WindowState.Minimized) open.WindowState = WindowState.Normal;
                open.Activate();
                go(open);
                return;
            }

            var dlg = new AppSettingsDialog { Icon = _shellIcon ?? Icon };   // the window's own is its tab's (TitleContext.cs)
            KeepSize(dlg);
            if (IsVisible)
            {
                dlg.Owner = this;
                // A tab of its own, so whatever the window was showing stays.
                dlg.Settings.OpenFolder = folder =>
                {
                    CaptureTab(_active);
                    ActivateTab(CreateTab());
                    _ = NavigateTo(folder);
                    Activate();
                };
            }
            else
            {
                // Nothing behind it to sit over, and it needs its own taskbar button to be found again.
                dlg.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                dlg.ShowInTaskbar = true;
                dlg.Settings.OpenFolder = folder => BarMenu.Start("--new-window \"" + folder + "\"");
            }
            dlg.FitAppSize(KillerFamily.Windowing.DialogScale.Of(this));   // DialogSizes.cs, and again from AppScale.Extras.cs
            dlg.SizeWheel = e => LogoBar_MouseWheel(dlg, e);     // AppScale.cs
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
            WireIconRow(dlg);                                    // FolderColorPicker.cs
            WireTaskbarRows(dlg);                                // TaskbarSettings.cs
            WireMotionRows(dlg);                                 // MotionSettings.cs
            dlg.AssocRegisterBtn.Click += AssocToggle_Click;     // AssociationsCard.cs
            dlg.AssocSettingsBtn.Click += AssocSettings_Click;
            dlg.ClearDataButton.Click += ClearData_Click;

            // The main window stays usable beside it, so its theme can change, and so can a choice in Windows
            // Settings or another KillerShell window.
            Action themed = () => Dispatcher.BeginInvoke(new Action(RefillAppSettings));
            ThemeManager.ThemeChanged += themed;
            dlg.Activated += (_, _) => SyncAppSettings();
            dlg.Closed += (_, _) =>
            {
                ThemeManager.ThemeChanged -= themed;
                if (_appSettings == dlg) _appSettings = null;   // or it was opened again while this one faded
            };

            _appSettings = dlg;
            FillAppSettings();
            go(dlg);
            dlg.Show();
        }

        /// <summary>Everything again, names included, for a new language or theme.</summary>
        private void RefillAppSettings()
        {
            if (_appSettings is not { } dlg) return;
            FillTaskbarChoices(dlg);                             // TaskbarSettings.cs
            FillMotionChoices(dlg);                              // MotionSettings.cs
            FillAppSettings();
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

        private void FillAppSettings()
        {
            if (_appSettings is not { } dlg) return;
            FolderColorChanged();                                  // FolderColorPicker.cs, back to black after Clear all Data
            ShowFolderColors(dlg);
            SyncAssocCard();                                       // AssociationsCard.cs
            SyncAppSettings();
        }

        /// <summary>Reads every value fresh: the delete prompt's don't-ask-again box, another
        /// KillerShell window and Windows Settings can all change one. It runs each time the window comes
        /// forward, even under a click on one of its boxes, so it changes the boxes and never replaces them.</summary>
        private void SyncAppSettings()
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
            SyncTaskbarRows();
            ShowMotionRows(dlg);
            if (!Equals(dlg.AssocStatus.Tag, AssocState())) SyncAssocCard();   // a ticked All users box waits for Register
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
            dlg.DefaultToCancel();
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
        string? IAboutShell.RunningHere() => RunningHere();
        bool IAboutShell.ConfirmShutdown() => ConfirmShutdown();
        void IAboutShell.CancelShutdown() => CancelShutdown();
        bool IAboutShell.ExitForUpdate() => ExitForUpdate();
    }
}
