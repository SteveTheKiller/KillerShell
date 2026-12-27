using System.Collections.Generic;
using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell
{
    /// <summary>Gives a drive letter to a shared folder.</summary>
    public partial class MapDriveDialog : Window
    {
        /// <summary>The letter the share was given, such as "Z:", or null when the box was closed without one.</summary>
        internal string? Mapped { get; private set; }

        private bool _closed;

        internal MapDriveDialog(string share, IReadOnlyList<string> letters)
        {
            InitializeComponent();
            DialogFade.Follow(this, RootBorder);
            if (!DialogChrome.SetTitleIcon(TitleIcon)) TitleIcon.Visibility = Visibility.Collapsed;
            LetterBox.ItemsSource = letters;
            LetterBox.SelectedIndex = letters.Count > 0 ? 0 : -1;
            FolderBox.Text = share;
            ShowReady();
            Loaded += (_, _) =>
            {
                FolderBox.Focus();
                FolderBox.CaretIndex = FolderBox.Text.Length;
            };
            Closed += (_, _) => _closed = true;
            SourceInitialized += (_, _) => MainWindow.ApplyThemeBorder(this);
        }

        private string Share => FolderBox.Text.Trim().Trim('"').Replace('/', '\\').TrimEnd('\\');

        private void ShowReady() => OkButton.IsEnabled = Fields.IsEnabled && LetterBox.SelectedItem != null && WindowsNetwork.ShareOf(Share) != null;

        private void FolderBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            if (ErrorText == null) return;   // still loading
            ErrorText.Visibility = Visibility.Collapsed;
            ShowReady();
        }

        private async void OK_Click(object sender, RoutedEventArgs e)
        {
            string letter = (string)LetterBox.SelectedItem, share = Share;
            bool keep = KeepBox.IsChecked == true, otherAccount = OtherAccountBox.IsChecked == true;
            var window = new WindowInteropHelper(this).Handle;
            ErrorText.Visibility = Visibility.Collapsed;
            Fields.IsEnabled = false;
            ShowReady();
            int error = await MainWindow.OnOwnThread(() => MainWindow.Network.Connect(window, letter, share, keep, otherAccount));
            if (error == 0) Mapped = letter;
            if (_closed) return;
            if (error == 0) { Close(); return; }

            Fields.IsEnabled = true;
            ShowReady();
            FolderBox.Focus();
            if (error == WindowsNetwork.Canceled) return;   // the sign-in was closed, and nothing failed
            ErrorText.Text = new Win32Exception(error).Message;
            ErrorText.Visibility = Visibility.Visible;
        }

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
    }
}
