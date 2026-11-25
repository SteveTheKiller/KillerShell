using System.Windows;
using KillerShell.Controls;
using KillerShell.Features;
using KillerShell.Features.About;

// APP-OWNED: KillerShell's half of the About overlay that the kit's Shell/About.cs does not
// cover. The card's own settings (Start with Windows, Close to tray, default terminal, open
// folders, ask before recycling a folder, Clear all Data), the --demo preview and the unsaved
// documents check before an update closes the app.
namespace KillerShell.Shell
{
    public partial class MainWindow : IAboutStartup, IAboutTray, IAboutShell
    {
        /// <summary>After the first paint and any startup dialog (MainWindow.xaml.cs). An elevated
        /// window never offers an update: the swap would run, and relaunch, as administrator.</summary>
        private void CheckForUpdatesOnStartup()
        {
            if (!IsElevated) _about.CheckOnStartup();   // Elevation.cs
        }

        // Read every time the card opens: the delete prompt's don't-ask-again box can turn this
        // off while the window is up. Assigned before the card shows, so the Changed handler
        // writing the same value back is harmless.
        // The What's new box is read the same way, since another KillerShell window can change it.
        partial void OnOverlayShowing(UIElement overlay)
        {
            if (overlay != AboutOverlay) return;
            AboutConfirmFolderDelete.IsChecked = ConfirmFolderDelete;   // FileCommands.cs
            SyncWhatsNewChecks();                                        // WhatsNew.cs
        }

        // ---- The What's new card (Shell/WhatsNew.cs) ----

        /// <summary>A console program's or a folder's window is there for that alone, and the
        /// --demo preview is for screenshots. Neither shows the card or records the version.</summary>
        partial void SkipWhatsNew(ref bool skip) => skip |= IsTaskWindow || DemoMode;   // StartupPaths.cs, DemoMode.cs

        /// <summary>One overlay at a time, so the F1 card steps aside. The card's icon, wordmark and
        /// grain come from its markup, as on the About card.</summary>
        partial void ShowingWhatsNew()
        {
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);
            if (!_whatsNewClipFollowsTheme)
            {
                // The clip is a local value cut to one theme's corner, so a theme change cuts it again.
                _whatsNewClipFollowsTheme = true;
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(ClipWhatsNewNotes),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            ClipWhatsNewNotes();
        }

        private bool _whatsNewClipFollowsTheme;

        private void WhatsNewNotesClip_SizeChanged(object sender, SizeChangedEventArgs e) => ClipWhatsNewNotes();

        /// <summary>A Border's CornerRadius never clips its children, and the notes' ScrollViewer
        /// clips square, so lines scrolling under the top and bottom edges painted over the rounded
        /// corners. The clip follows the pane's inner edge: the theme's corner less the 1px border.</summary>
        private void ClipWhatsNewNotes()
        {
            double width = WhatsNewNotesClip.ActualWidth, height = WhatsNewNotesClip.ActualHeight;
            if (width <= 0 || height <= 0) return;
            double corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r.TopLeft : 0;
            double radius = System.Math.Max(0, corner - 1);
            WhatsNewNotesClip.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }

        // ---- IShellServices ----

        Window IShellServices.Window => this;
        string IShellServices.Loc(string key) => Loc(key);
        void IShellServices.SetStatus(string text) => SetTabStatus(_active, text);

        // ---- IAboutStartup, IAboutTray, IAboutShell ----

        bool IAboutStartup.StartWithWindows { set => AboutStartWithWindows.IsChecked = value; }
        bool IAboutTray.CloseToTray         { set => AboutCloseToTray.IsChecked = value; }

        bool IAboutShell.DefaultTerminal        { set => AboutDefaultTerminal.IsChecked = value; }
        bool IAboutShell.DefaultTerminalEnabled { set => AboutDefaultTerminal.IsEnabled = value; }
        string IAboutShell.DefaultTerminalNote
        {
            set
            {
                AboutDefaultTerminal.ToolTip = value;
                AboutDefaultTerminalNote.Text = value;
                System.Windows.Automation.AutomationProperties.SetHelpText(AboutDefaultTerminal, value);
            }
        }
        bool IAboutShell.DefaultTerminalNoteVisible
        {
            set => AboutDefaultTerminalNote.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }
        bool IAboutShell.OpenFolders        { set => AboutOpenFolders.IsChecked = value; }
        bool IAboutShell.OpenFoldersEnabled { set => AboutOpenFolders.IsEnabled = value; }
        string IAboutShell.OpenFoldersNote
        {
            set
            {
                AboutOpenFolders.ToolTip = value;
                AboutOpenFoldersNote.Text = value;
                System.Windows.Automation.AutomationProperties.SetHelpText(AboutOpenFolders, value);
            }
        }
        bool IAboutShell.OpenFoldersNoteVisible
        {
            set => AboutOpenFoldersNote.Visibility = value ? Visibility.Visible : Visibility.Collapsed;
        }

        bool IAboutShell.DemoPreview => DemoMode;
        bool IAboutShell.ConfirmShutdown() => ConfirmShutdown();
        void IAboutShell.CancelShutdown() => CancelShutdown();

        // ---- The card's settings ----

        /// <summary>Ask before recycling a folder. This is the only way back after the delete
        /// prompt's don't-ask-again box has been ticked.</summary>
        private void AboutConfirmFolderDelete_Changed(object sender, RoutedEventArgs e)
            => ConfirmFolderDelete = AboutConfirmFolderDelete.IsChecked == true;   // FileCommands.cs

        private void AboutStartWithWindows_Click(object sender, RoutedEventArgs e)
            => _about.SetStartWithWindows(AboutStartWithWindows.IsChecked == true);

        private void AboutCloseToTray_Click(object sender, RoutedEventArgs e)
            => _about.SetCloseToTray(AboutCloseToTray.IsChecked == true);

        private void AboutDefaultTerminal_Click(object sender, RoutedEventArgs e)
            => _about.SetDefaultTerminal(AboutDefaultTerminal.IsChecked == true);   // DefaultTerminal.cs

        private void AboutOpenFolders_Click(object sender, RoutedEventArgs e)
            => _about.SetOpenFolders(AboutOpenFolders.IsChecked == true);   // Services/FolderOpenerSetting.cs

        /// <summary>Clear all Data, the footer's destructive link. Wipes every saved preference
        /// and the temp files extracted from archives; the user's own files are not touched.
        /// Always asks.</summary>
        private void AboutClearData_Click(object sender, RoutedEventArgs e)
        {
            var dlg = new ConfirmDialog(Loc("Str_Dlg_ClearDataMsg"), "",
                                        Loc("Str_About_ClearData")) { Owner = this };
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;

            App.ClearAllData();

            // The card shows the old value of a setting that was just deleted; put it back in step.
            AboutConfirmFolderDelete.IsChecked = ConfirmFolderDelete;
            SyncWhatsNewChecks();
            SetTabStatusKey(_active, "Str_Status_DataCleared");
        }
    }
}
