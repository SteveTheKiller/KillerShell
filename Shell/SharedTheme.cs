using System;
using System.Windows;
using KillerShell.Services;

// "Theme all windows" in the theme menu. Each window is its own process with its own copy of the
// theme, so a change reaches the others by message: the window that changed has already saved its
// theme, accent and film grain, and the rest load what was saved. Off, a change stays in the window
// it was made in, and a new window opens with the last one saved.
// Partial of MainWindow.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private const string ThemeAllWindowsKey = "ThemeAllWindows";
        private static readonly IntPtr AllTopLevelWindows = new(0xFFFF);   // HWND_BROADCAST

        // The process that changed goes in wParam, so it can ignore its own message.
        private static readonly uint WM_KS_THEMECHANGED = RegisterWindowMessage("KillerShell_ThemeChanged");   // TabHandoff.cs

        private bool _themeArriving;

        /// <summary>Read fresh each time: any window can tick the box. An administrator window keeps
        /// its own theme (ThemeManager.Elevated), so it neither sends nor follows.</summary>
        private static bool ThemeAllWindows
            => !ThemeManager.Elevated && ThemeManager.GetSetting(ThemeAllWindowsKey) == "1";

        private void SyncSharedThemeCheck()
        {
            SharedThemeCheck.Visibility = ThemeManager.Elevated ? Visibility.Collapsed : Visibility.Visible;
            SharedThemeCheck.IsChecked = ThemeAllWindows;
        }

        private void SharedThemeCheck_Click(object sender, RoutedEventArgs e)
        {
            ThemeManager.SetSetting(ThemeAllWindowsKey, SharedThemeCheck.IsChecked == true ? "1" : "0");
            ShareTheme();
        }

        /// <summary>Sends this window's look to the others, when the box is ticked. The whole look is
        /// saved first, because the saved one may be another window's from before the box was ticked.</summary>
        private void ShareTheme()
        {
            if (!ThemeAllWindows) return;
            Theme theme = ThemeManager.Current;
            // The name of an older version's theme stays while it stands for this look. Another look goes over it, and the
            // color it stood for is kept for its theme, Bruised or Delirium.
            var old = ThemeManager.Named(ThemeManager.GetSetting("Theme"));
            if (old?.Color == null || theme != old.Value.Theme || old.Value.Color != ThemeManager.AccentChoiceFor(theme))
            {
                if (old is { Color: { } color } named) ThemeManager.SetSetting(ThemeAccentRules.SettingKey(named.Theme.ToString()), color.ToString());
                string family = theme == Theme.SE98 ? "98SE" : theme.ToString();   // as ThemeManager saves it
                ThemeManager.SetSetting("Theme", family);
                if (ThemeManager.SupportsAccents(theme))
                    ThemeManager.SetSetting(ThemeAccentRules.SettingKey(family), ThemeManager.AccentChoiceFor(theme).ToString());
            }
            ThemeManager.SetSetting("FilmGrain", FilmGrain.Enabled ? "1" : "0");
            AnnounceTheme();
        }

        /// <summary>Tells every window that another look was saved. Each one follows only while the box is ticked.</summary>
        internal static void AnnounceTheme()
            => PostMessage(AllTopLevelWindows, WM_KS_THEMECHANGED,
                new IntPtr(System.Diagnostics.Process.GetCurrentProcess().Id), IntPtr.Zero);

        /// <summary>Another window changed its theme. Quick changes in a row arrive as one.</summary>
        private void ThemeArrived(IntPtr sender)
        {
            if (_themeArriving || !ThemeAllWindows) return;
            if (sender.ToInt64() == System.Diagnostics.Process.GetCurrentProcess().Id) return;
            _themeArriving = true;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() =>
            {
                _themeArriving = false;
                CrossfadeSwap(LoadSavedTheme,
                              () => { RefreshTerminalThemes(); RefreshEditorThemes(); },
                              () => ApplyThemeBorder(this));
                ApplyWindowCorners(this, rounded: WindowState == WindowState.Normal);
            }));
        }

        /// <summary>Loads the saved theme, accents and film grain. Nothing is written back, so a newer
        /// change saved meanwhile by another window is not overwritten with this one.</summary>
        private static void LoadSavedTheme()
        {
            var save = ThemeManager.SetSetting;
            ThemeManager.SetSetting = (_, _) => { };
            try
            {
                ThemeManager.Initialize();
                bool grain = ThemeManager.GetSetting("FilmGrain") != "0";
                if (grain != FilmGrain.Enabled) FilmGrain.Set(grain);   // applies the theme too
                else ThemeManager.Apply(ThemeManager.Current);
            }
            finally { ThemeManager.SetSetting = save; }
        }
    }
}
