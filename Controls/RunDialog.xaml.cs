using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Shell;

namespace KillerShell
{
    /// <summary>
    /// The title bar and menu bar cards' Run tile (Steve, 2026-11-28): Windows' Win+R box in the app's own chrome.
    /// A program, folder, document or address goes to ShellExecute the same way Run hands it over, so "notepad",
    /// "%temp%", "C:\Windows", "https://killershell.net" and "control printers" all do what they do in Windows.
    /// Enter runs it, Ctrl+Shift+Enter runs it as administrator (Windows' own chord), and Up and Down step through
    /// the last commands, which the drop button at the box's right edge also lists. A command that fails leaves the
    /// box open with the reason under it instead of a message box. The layout is Windows' own Run box.
    /// </summary>
    public partial class RunDialog : Window
    {
        private const string HistoryKey = "RunHistory";
        private const int HistoryLimit = 26;   // Windows keeps a..z in RunMRU, 26 entries

        private readonly string _workingFolder;
        private readonly List<string> _history;
        private int _historyAt = -1;
        private bool _stepping;

        /// <summary>Saves the last commands. The taskbar's process has its own way to save (Desktop/Bars.cs).</summary>
        internal Action<string, string> Save { get; set; } = (key, value) => Services.ThemeManager.SetSetting(key, value);

        /// <summary>The working folder a launched program starts in: the pane's folder, so "cmd" opens there.</summary>
        /// <param name="command">What the box opens with, instead of the last command.</param>
        public RunDialog(string? workingFolder, string command = "")
        {
            InitializeComponent();
            _workingFolder = workingFolder is { Length: > 0 } && Directory.Exists(workingFolder)
                ? workingFolder
                : Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            _history = LoadHistory();
            try
            {
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new Uri("pack://application:,,,/Resources/ksh-icon.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                TitleIcon.Source = decoder.Frames[0];
                // Beside the prompt, where Windows' Run box has its own icon: the app's 32px frame, or the
                // nearest larger one scaled down when the file has no 32.
                RunIcon.Source = decoder.Frames.Where(frame => frame.PixelWidth >= 32)
                    .OrderBy(frame => frame.PixelWidth).FirstOrDefault() ?? decoder.Frames[0];
            }
            catch
            {
                TitleIcon.Visibility = Visibility.Collapsed;
                RunIcon.Visibility = Visibility.Collapsed;
            }
            HistoryButton.IsEnabled = _history.Count > 0;
            Loaded += (_, _) =>
            {
                Anim.FadeIn(RootBorder);
                // Windows opens Run on the last command, selected, so Enter repeats it and typing replaces it.
                if (command.Length > 0) CommandBox.Text = command;
                else if (_history.Count > 0) { _stepping = true; CommandBox.Text = _history[0]; _stepping = false; _historyAt = 0; }
                CommandBox.Focus();
                CommandBox.SelectAll();
            };
            SourceInitialized += (_, _) => MainWindow.ApplyThemeBorder(this);
        }

        private static List<string> LoadHistory()
        {
            string saved = Services.ThemeManager.GetSetting(HistoryKey) ?? string.Empty;
            return [.. saved.Split('\n').Select(line => line.Trim()).Where(line => line.Length > 0).Take(HistoryLimit)];
        }

        /// <summary>Newest first, no repeats, capped at the same 26 entries Windows keeps.</summary>
        internal static List<string> Remember(IEnumerable<string> history, string command)
        {
            var next = new List<string> { command };
            next.AddRange(history.Where(entry => !string.Equals(entry, command, StringComparison.OrdinalIgnoreCase)));
            return [.. next.Take(HistoryLimit)];
        }

        /// <summary>
        /// Splits a Run line into what ShellExecute opens and the arguments it gets. A line that is already a whole
        /// path or address ("C:\Program Files", "https://...") opens as one piece, spaces and all; otherwise a quoted
        /// first token or the first word is the program and the rest are its arguments. Environment variables expand
        /// first, so "%temp%" and "%windir%\notepad.exe" work the way they do in Windows.
        /// </summary>
        internal static (string File, string Arguments) Parse(string line, Func<string, bool> exists)
        {
            string text = Environment.ExpandEnvironmentVariables(line.Trim());
            if (text.Length == 0) return (string.Empty, string.Empty);
            if (exists(text) || Uri.TryCreate(text, UriKind.Absolute, out var uri) && !uri.IsFile && !uri.IsUnc && text.Contains("://"))
                return (text, string.Empty);
            if (text[0] == '"')
            {
                int close = text.IndexOf('"', 1);
                if (close < 0) return (text.Trim('"'), string.Empty);
                return (text.Substring(1, close - 1), text.Substring(close + 1).Trim());
            }
            int space = text.IndexOf(' ');
            return space < 0 ? (text, string.Empty) : (text.Substring(0, space), text.Substring(space + 1).Trim());
        }

        private void Run(bool asAdmin)
        {
            string line = CommandBox.Text.Trim();
            if (line.Length == 0) return;
            var (file, arguments) = Parse(line, path => File.Exists(path) || Directory.Exists(path));
            try
            {
                var start = new ProcessStartInfo(file, arguments) { UseShellExecute = true, WorkingDirectory = _workingFolder };
                if (asAdmin) start.Verb = "runas";
                Process.Start(start)?.Dispose();
            }
            catch (Win32Exception error) when (error.NativeErrorCode == 1223)
            {
                // ERROR_CANCELLED: the UAC prompt was declined. Nothing failed, so the box stays as it was.
                return;
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException or FileNotFoundException)
            {
                ErrorText.Text = string.Format(Shell.MainWindow.LocStatic("Str_Run_Failed"), file);
                ErrorText.Visibility = Visibility.Visible;
                CommandBox.Focus();
                CommandBox.SelectAll();
                return;
            }
            Save(HistoryKey, string.Join("\n", Remember(_history, line)));
            Close();
        }

        private void CommandBox_PreviewKeyDown(object sender, KeyEventArgs e)
        {
            switch (e.Key)
            {
                case Key.Enter:
                    Run(asAdmin: Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
                    e.Handled = true;
                    break;
                case Key.Escape:
                    Close();
                    e.Handled = true;
                    break;
                case Key.Up or Key.Down when _history.Count > 0:
                    _historyAt = Math.Max(0, Math.Min(_history.Count - 1, _historyAt + (e.Key == Key.Down ? 1 : -1)));
                    if (_historyAt < 0) _historyAt = 0;
                    _stepping = true;
                    CommandBox.Text = _history[_historyAt];
                    _stepping = false;
                    CommandBox.CaretIndex = CommandBox.Text.Length;
                    e.Handled = true;
                    break;
            }
        }

        private void CommandBox_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            ErrorText.Visibility = Visibility.Collapsed;
            if (!_stepping) _historyAt = -1;
            OkButton.IsEnabled = CommandBox.Text.Trim().Length > 0;
        }

        private void Browse_Click(object sender, RoutedEventArgs e)
        {
            var picker = new FileDialog(FileDialogMode.Open)
            {
                Title = Shell.MainWindow.LocStatic("Str_Run_BrowseTitle"),
                Filter = Shell.MainWindow.LocStatic("Str_Run_BrowseFilter"),
                InitialDirectory = _workingFolder,
            };
            if (picker.ShowDialog(this) != true) return;
            string path = picker.FileName;
            CommandBox.Text = path.Contains(' ') ? "\"" + path + "\"" : path;
            CommandBox.Focus();
            CommandBox.CaretIndex = CommandBox.Text.Length;
        }

        // The drop button lists the past commands under the box, newest first, as Windows' Run box does; picking
        // one puts it in the box, ready for Enter.
        private void History_Click(object sender, RoutedEventArgs e)
        {
            if (_history.Count == 0) return;
            var list = new System.Windows.Controls.ContextMenu
            {
                PlacementTarget = CommandBox,
                Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom,
                MinWidth = CommandBox.ActualWidth,
            };
            foreach (string command in _history)
            {
                var item = new System.Windows.Controls.MenuItem { Header = command };
                item.Click += (_, _) =>
                {
                    _stepping = true;
                    CommandBox.Text = command;
                    _stepping = false;
                    _historyAt = _history.IndexOf(command);
                    CommandBox.Focus();
                    CommandBox.CaretIndex = CommandBox.Text.Length;
                };
                list.Items.Add(item);
            }
            list.IsOpen = true;
        }

        private void OK_Click(object sender, RoutedEventArgs e)
            => Run(asAdmin: Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);
    }
}
