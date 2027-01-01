using System.Windows;
using KillerShell.Features;

// APP-OWNED: KillerShell's half of the About overlay that the kit's Shell/About.cs does not
// cover: the startup update check and the What's new card's hooks. The settings the card used to
// carry live in the Settings window now (Shell/AppSettings.cs).
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>After the first paint and any startup dialog (MainWindow.xaml.cs). An elevated
        /// window never offers an update: the swap would run, and relaunch, as administrator.</summary>
        private void CheckForUpdatesOnStartup()
        {
            if (!IsElevated) _about.CheckOnStartup();   // Elevation.cs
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
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(() => { SpaceWhatsNewNotes(); ClipWhatsNewNotes(); }),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            SpaceWhatsNewNotes();
            ClipWhatsNewNotes();
        }

        private bool _whatsNewClipFollowsTheme;

        /// <summary>KillerPDF's header: it copies the title bar, whose icon sits a few px down and hangs
        /// past the bar into the menu row. The card has no row under its header, so the notes pane drops
        /// to leave the same gap under the icon as over it. 98SE's title bar has no such icon, so the pane
        /// needs no drop there.</summary>
        private void SpaceWhatsNewNotes()
        {
            bool flat = TryFindResource("UseDialogCaption") is bool f && f;
            double top = 0;
            // 98SE's bar is lower than the logo, so there the row is as high as that.
            if (flat) WhatsNewHeader.Height = double.NaN;
            else
            {
                WhatsNewHeader.SetResourceReference(HeightProperty, "TitleBarHeight");
                double bar = TryFindResource("TitleBarHeight") is double b ? b : 29;
                double icon = TryFindResource("TitleIconSize") is double i ? i : 27;
                double shift = TryFindResource("TitleLogoTransform") is System.Windows.Media.TranslateTransform t ? t.Y : 0;
                double above = (bar - icon) / 2 + shift;
                top = System.Math.Max(0, System.Math.Round(above + icon + above - bar));
            }
            WhatsNewNotes.Margin = new Thickness(4, top, 4, 4);
            // The choice and Got it center on the whole band down to the notes, not on the bar alone.
            WhatsNewActions.Margin = new Thickness(0, 0, 0, -top);
        }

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

        // What a prompt is owned by. With Settings up on its own, this window was never shown and can't own one.
        Window IShellServices.Window => !IsVisible && _appSettings is { } alone ? alone : this;
        string IShellServices.Loc(string key) => Loc(key);
        void IShellServices.SetStatus(string text) => SetTabStatus(_active, text);
    }
}
