using KillerShell.Controls;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;

using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell
{
    // Rename prompt. See RenameDialog.xaml for why this is a window rather than an inline editor.
    public partial class RenameDialog : Window
    {
        public bool   Confirmed { get; private set; }
        public string NewName   => NameBox.Text.Trim();

        // Nickname mode (ForNickname): an empty box is a valid answer, it clears the nickname,
        // and the whole text is selected because a nickname has no extension to protect.
        private bool _allowEmpty;
        private bool _selectAll;

        /// <summary>
        /// The same prompt, asking for a nickname instead of a new name. Nothing on disk changes;
        /// the caller stores the answer (Services/Nicknames.cs). Confirming an empty box removes it.
        /// </summary>
        internal static RenameDialog ForNickname(string currentNickname)
        {
            var dlg = new RenameDialog(currentNickname) { _allowEmpty = true, _selectAll = true };
            dlg.PromptText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_Fo_NicknameTitle");
            dlg.OkButton.SetResourceReference(ContentProperty, "Str_Btn_Save");
            return dlg;
        }

        /// <summary>The same prompt, naming a file that is about to be made (the editor rail card's New file here).</summary>
        internal static RenameDialog ForNewFile(string suggestedName)
        {
            var dlg = new RenameDialog(suggestedName);
            dlg.PromptText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_Fo_NewFileTitle");
            dlg.OkButton.SetResourceReference(ContentProperty, "Str_Btn_Create");
            return dlg;
        }

        /// <summary>
        /// Asks for one name for several items, showing the first of the numbered names it makes. Returns all of them, or null when
        /// it was canceled.
        /// </summary>
        internal static IReadOnlyList<string>? ForSeveral(Window owner, IReadOnlyList<BatchItem> items, Func<string, bool> exists)
        {
            const int shown = 3;
            var dlg = new RenameDialog(BatchRename.StemOf(items[0])) { Owner = owner, _selectAll = true };
            dlg.PreviewText.Visibility = Visibility.Visible;
            dlg.NameBox.TextChanged += (_, _) => dlg.PreviewText.Text = dlg.NewName.Length == 0 ? string.Empty
                : string.Join(", ", BatchRename.Names(items, dlg.NewName, exists).Take(shown).Select(BidiText.Isolate)) + (items.Count > shown ? ", ..." : string.Empty);
            dlg.ShowDialog();
            return dlg.Confirmed ? [.. BatchRename.Names(items, dlg.NewName, exists)] : null;
        }

        // Whether the answer will do. One that won't leaves the box open with the reason under it.
        private Func<string, bool>? _accepts;

        /// <summary>Asks what a new shortcut opens: a file, a folder, a program or a web address. Null when it was canceled.</summary>
        internal static ShortcutAim? ForShortcut(Window owner, string folder)
        {
            ShortcutAim? aim = null;
            var dlg = new RenameDialog(string.Empty) { Owner = owner, _selectAll = true };
            dlg._accepts = typed => (aim = NewFiles.Aim(typed)) != null;
            dlg.PromptText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_New_ShortcutTitle");
            dlg.PreviewText.SetResourceReference(System.Windows.Controls.TextBlock.TextProperty, "Str_New_ShortcutNone");
            dlg.PreviewText.SetResourceReference(System.Windows.Controls.TextBlock.FontFamilyProperty, "UiFont");
            dlg.OkButton.SetResourceReference(ContentProperty, "Str_Btn_Create");
            dlg.NameBox.TextChanged += (_, _) => dlg.PreviewText.Visibility = Visibility.Collapsed;
            dlg.BrowseButton.Visibility = Visibility.Visible;
            dlg.BrowseButton.Click += (_, _) =>
            {
                var picker = new FileDialog(FileDialogMode.Open)
                {
                    Title = MainWindow.LocStatic("Str_New_ShortcutTitle"),
                    Filter = string.Join("|", MainWindow.LocStatic("Str_Run_BrowseFilter").Split('|').Skip(2)),   // all files
                    InitialDirectory = folder,
                };
                if (picker.ShowDialog(dlg) != true) return;
                dlg.NameBox.Text = picker.FileName;
                dlg.NameBox.Focus();
                dlg.NameBox.CaretIndex = dlg.NameBox.Text.Length;
            };
            dlg.ShowDialog();
            return dlg.Confirmed ? aim : null;
        }

        public RenameDialog(string currentName)
        {
            InitializeComponent();
            DialogFade.Follow(this, RootBorder);
            try
            {
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new System.Uri("pack://application:,,,/Resources/ksh-icon.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                TitleIcon.Source = decoder.Frames[0];
            }
            catch { TitleIcon.Visibility = Visibility.Collapsed; }
            Loaded += (_, _) =>
            {
                NameBox.Text = currentName;
                NameBox.Focus();

                // Select the STEM, not the whole name: renaming almost never means changing the
                // extension, and selecting everything means typing one character silently drops
                // the ".psd" the file needed. Explorer settled this years ago.
                // Never for a nickname: it can hold characters Path rejects, and has no extension.
                string stem = _selectAll ? string.Empty : Path.GetFileNameWithoutExtension(currentName);
                NameBox.Select(0, stem.Length > 0 ? stem.Length : currentName.Length);
            };
            SourceInitialized += (_, _) => MainWindow.ApplyThemeBorder(this);
        }

        private void NameBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key == Key.Enter)      { OK_Click(this, new RoutedEventArgs()); e.Handled = true; }
            else if (e.Key == Key.Escape) { Cancel_Click(this, new RoutedEventArgs()); e.Handled = true; }
        }

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            if (NewName.Length == 0 && !_allowEmpty) return;   // nothing to rename to; leave the box open
            if (_accepts?.Invoke(NewName) == false) { PreviewText.Visibility = Visibility.Visible; NameBox.Focus(); NameBox.SelectAll(); return; }
            Confirmed = true;
            Close();
        }

        private void Cancel_Click(object sender, RoutedEventArgs e)
        {
            Confirmed = false;
            Close();
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
    }
}
