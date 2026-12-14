using KillerShell.Controls;
using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

using KillerShell.Models;
using KillerShell.Shell;

namespace KillerShell
{
    // Double-click a process row in Tools/ProcessListControl.cs (Grid_MouseDoubleClick, Processes
    // mode) to get here. Trimmed copy of EventDetailsDialog's shape - same About-card styling,
    // same title-bar Previous/Next chevrons stepping through the grid's CURRENT sort/filter order,
    // same Escape/Ctrl+C/Left/Right dialog-scoped shortcuts - minus the raw-XML toggle and online
    // search, neither of which has a process equivalent.
    public partial class ProcessDetailsDialog : Window
    {
        private readonly IList<ProcessInfo> _entries;
        private int _index;

        private ProcessInfo Current => _entries[_index];

        public ProcessDetailsDialog(IList<ProcessInfo> entries, int startIndex)
        {
            InitializeComponent();
            try
            {
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new System.Uri("pack://application:,,,/Resources/ksh-icon.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                TitleIcon.Source = decoder.Frames[0];
            }
            catch { TitleIcon.Visibility = Visibility.Collapsed; }
            _entries = entries;
            _index = startIndex >= 0 && startIndex < entries.Count ? startIndex : 0;

            Loaded += (_, _) => Anim.FadeIn(RootBorder);

            // Opens sized to its content, then becomes an ordinary resizable window whose body
            // scrolls instead of overflowing (Controls/DialogContentSize.cs).
            DialogContentSize.ReleaseAfterFirstRender(this, BodyRow);

            SourceInitialized += (_, _) =>
            {
                MainWindow.ApplyWindowCorners(this, rounded: true);
                MainWindow.ApplyThemeBorder(this);
                DialogScreenClamp.Apply(this);
            };

            LoadEntry();
        }

        private void LoadEntry()
        {
            FieldsPanel.Children.Clear();
            BuildFields();

            PrevBtn.IsEnabled = _index > 0;
            NextBtn.IsEnabled = _index < _entries.Count - 1;
        }

        private void BuildFields()
        {
            var left = new StackPanel();
            var right = new StackPanel { Margin = new Thickness(20, 0, 0, 0) };

            AddField(left,  "Str_Col_ProcName",   Current.Name);
            AddField(left,  "Str_Col_ProcPid",    Current.Pid.ToString());
            AddField(left,  "Str_Col_ProcUser",   Current.User);
            AddField(left,  "Str_Col_ProcCpu",    Services.BidiText.LeftToRight(Current.CpuLabel)!);
            AddField(left,  "Str_Col_ProcMemory", Current.MemoryLabel, last: true);

            AddField(right, "Str_Col_ProcPath",         Current.Path);
            AddField(right, "Str_Proc_DetailsParentPid", Current.ParentPid);
            AddField(right, "Str_Proc_DetailsStartTime", Services.BidiText.LeftToRight(Current.StartTimeLabel)!, last: true);

            var columns = new Grid();
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            columns.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            Grid.SetColumn(left, 0);
            Grid.SetColumn(right, 1);
            columns.Children.Add(left);
            columns.Children.Add(right);
            FieldsPanel.Children.Add(columns);

            // Full, unwrapped-by-the-grid command line - the grid's own column just clips it.
            AddField(FieldsPanel, "Str_Col_ProcCommandLine", Current.CommandLine, wrap: true, last: true, topMargin: 14);
        }

        private static void AddField(Panel target, string labelKey, string value, bool wrap = false, bool last = false, double topMargin = 0)
        {
            var stack = new StackPanel { Margin = new Thickness(0, topMargin, 0, last ? 0 : 10) };

            var label = new TextBlock { FontFamily = new FontFamily("Consolas"), FontSize = 10 };
            label.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
            label.SetResourceReference(TextBlock.TextProperty, labelKey);
            stack.Children.Add(label);

            var val = new TextBlock
            {
                Text = string.IsNullOrEmpty(value) ? "-" : Services.BidiText.Isolate(value),
                FontSize = 12,
                Margin = new Thickness(0, 1, 0, 0),
                TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            };
            val.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            stack.Children.Add(val);

            target.Children.Add(stack);
        }

        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (Keyboard.Modifiers == ModifierKeys.None)
            {
                // Right to left, the two buttons trade sides, and each key still presses the button on its side.
                bool mirrored = FlowDirection == FlowDirection.RightToLeft;
                if (e.Key == (mirrored ? Key.Right : Key.Left) && PrevBtn.IsEnabled) { Prev_Click(this, new RoutedEventArgs()); e.Handled = true; return; }
                if (e.Key == (mirrored ? Key.Left : Key.Right) && NextBtn.IsEnabled) { Next_Click(this, new RoutedEventArgs()); e.Handled = true; return; }
            }

            base.OnPreviewKeyDown(e);
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape) { Close(); e.Handled = true; return; }

            if (e.Key == Key.C && Keyboard.Modifiers == ModifierKeys.Control)
            {
                CopyDetails_Click(this, new RoutedEventArgs());
                e.Handled = true;
                return;
            }

            base.OnKeyDown(e);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();

        private void Prev_Click(object sender, RoutedEventArgs e)
        {
            if (_index <= 0) return;
            _index--;
            LoadEntry();
        }

        private void Next_Click(object sender, RoutedEventArgs e)
        {
            if (_index >= _entries.Count - 1) return;
            _index++;
            LoadEntry();
        }

        /// <summary>Same formatted-block shape EventViewerControl.FormatDetails produces for an
        /// event row - internal so ProcessListControl's own right-click menu could reuse it too if
        /// a "copy details" row is ever added there.</summary>
        internal static string FormatDetails(ProcessInfo p)
        {
            string nl = Environment.NewLine;
            return MainWindow.LocStatic("Str_Col_ProcName")   + ": " + p.Name + nl
                 + MainWindow.LocStatic("Str_Col_ProcPid")    + ": " + p.Pid + nl
                 + MainWindow.LocStatic("Str_Col_ProcUser")   + ": " + p.User + nl
                 + MainWindow.LocStatic("Str_Col_ProcCpu")    + ": " + p.CpuLabel + nl
                 + MainWindow.LocStatic("Str_Col_ProcMemory") + ": " + p.MemoryLabel + nl
                 + MainWindow.LocStatic("Str_Col_ProcPath")   + ": " + p.Path + nl
                 + MainWindow.LocStatic("Str_Proc_DetailsParentPid") + ": " + p.ParentPid + nl
                 + MainWindow.LocStatic("Str_Proc_DetailsStartTime") + ": " + p.StartTimeLabel + nl
                 + MainWindow.LocStatic("Str_Col_ProcCommandLine") + ": " + p.CommandLine;
        }

        private void CopyDetails_Click(object sender, RoutedEventArgs e)
        {
            try { Clipboard.SetText(FormatDetails(Current)); }
            catch { /* clipboard unavailable - not worth a dialog over */ }
        }
    }
}
