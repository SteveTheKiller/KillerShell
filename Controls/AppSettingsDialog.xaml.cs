using System.Linq;
using System.Windows;
using System.Windows.Controls;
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
            DangerPaint.Apply(ClearDataButton);
            // Where each tab's foot curves into the pane. The first stands on the pane's side and has no curve there.
            foreach (var tab in SettingsTabs.Children.OfType<RadioButton>())
            {
                tab.ApplyTemplate();
                var face = (TabSurfaceBorder)tab.Template.FindName("Face", tab);
                face.FootEdge = SettingsPane;
                face.FootShade = TabsShadow;
                face.FlareLeft = tab != GeneralTab;
            }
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

        /// <summary>The icon in front of a tab's name.</summary>
        public static readonly DependencyProperty TabGlyphProperty = DependencyProperty.RegisterAttached(
            "TabGlyph", typeof(string), typeof(AppSettingsDialog), new PropertyMetadata(""));
        public static string GetTabGlyph(DependencyObject tab) => (string)tab.GetValue(TabGlyphProperty);
        public static void SetTabGlyph(DependencyObject tab, string value) => tab.SetValue(TabGlyphProperty, value);

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
    }
}
