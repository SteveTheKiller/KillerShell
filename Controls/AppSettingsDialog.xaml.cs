using System.Windows;
using System.Windows.Input;

namespace KillerShell.Controls
{
    /// <summary>
    /// App Settings, opened by Ctrl+, or the gear under Theme on the rail. The window holds the
    /// controls and nothing else: Shell/AppSettings.cs fills them each time it opens and acts on
    /// every click, because the settings themselves belong to the main window.
    /// </summary>
    public partial class AppSettingsDialog : Window
    {
        public AppSettingsDialog()
        {
            InitializeComponent();
            if (!DialogChrome.SetTitleIcon(TitleIcon)) TitleIcon.Visibility = Visibility.Collapsed;
            SourceInitialized += (_, _) => Shell.MainWindow.ApplyThemeBorder(this);
            PaintDanger(ClearDataButton);
            // Ctrl+, closes the window it opened, like Escape.
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key == Key.Escape || (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control))
                {
                    Close();
                    e.Handled = true;
                }
            };
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        // Clear all Data in the danger red, the same paint ConfirmDialog gives a destructive answer Enter does not
        // press: hollow with a red outline and red words at rest, filled red on hover and press with whichever of
        // white or near-black reads on it, and the red words alone on 98SE's beveled button. The window is modal,
        // so the theme can't change under it.
        private static void PaintDanger(System.Windows.Controls.Button button)
        {
            if (button.TryFindResource("DangerRed") is not System.Windows.Media.SolidColorBrush red) return;
            if (button.TryFindResource("UseDialogCaption") is true)
            {
                button.Resources["OutlineTextBrush"] = red;
                button.Resources["OutlineHoverTextBrush"] = red;
                return;
            }
            System.Windows.Media.Color c = red.Color;
            var pressed = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(c.A,
                (byte)(c.R * 0.72), (byte)(c.G * 0.72), (byte)(c.B * 0.72)));
            pressed.Freeze();
            if (button.TryFindResource("ButtonFaceBrush") is System.Windows.Media.Brush face)
                button.Resources["OutlineFaceBrush"] = face;
            button.Resources["OutlineRestBrush"] = red;
            button.Resources["OutlineTextBrush"] = red;
            button.Resources["OutlineHoverBrush"] = red;
            button.Resources["OutlinePressedFillBrush"] = pressed;
            button.Resources["OutlineHoverTextBrush"] = OnRed(c);
        }

        // White or near-black, whichever has the higher contrast on the danger red.
        private static System.Windows.Media.Brush OnRed(System.Windows.Media.Color c)
        {
            static double Channel(byte v) { double s = v / 255.0; return s <= 0.03928 ? s / 12.92 : System.Math.Pow((s + 0.055) / 1.055, 2.4); }
            double l = 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
            var dark = System.Windows.Media.Color.FromRgb(0x14, 0x14, 0x14);
            double darkL = 0.2126 * Channel(dark.R) + 0.7152 * Channel(dark.G) + 0.0722 * Channel(dark.B);
            if (1.05 / (l + 0.05) >= (l + 0.05) / (darkL + 0.05)) return System.Windows.Media.Brushes.White;
            var onRed = new System.Windows.Media.SolidColorBrush(dark);
            onRed.Freeze();
            return onRed;
        }
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
    }
}
