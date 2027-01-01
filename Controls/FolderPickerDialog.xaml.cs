using KillerShell.Controls;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using KillerShell.Shell;

namespace KillerShell
{
    // Grunge-themed, Explorer-style folder picker. Resizable; quick places + drives on
    // the left; the current folder's contents on the right with list / icon / details
    // views and sortable columns. Files show dimmed for context - only folders select.
    public partial class FolderPickerDialog : Window
    {
        public string? SelectedPath { get; private set; }
        internal Func<string, CancellationToken, Services.PickerListing?> ReadDirectory { get; set; } = Services.PickerDirectoryReader.Read;
        internal Func<CancellationToken, (string Label, string Path)[]> ReadDrives { get; set; } = DrivesNamed(Loc("Str_QA_LocalDisk"));
        // The name is looked up here, on the window's thread, because the drives are read on a worker.
        private static Func<CancellationToken, (string Label, string Path)[]> DrivesNamed(string localDisk)
            => token => Services.PickerDirectoryReader.ReadDrives(localDisk, token);
        internal Func<string, bool> FolderExists { get; set; } = Directory.Exists;
        private readonly Services.PickerWork _navigationWork;
        private readonly Services.PickerWork _sortWork;
        private readonly Services.PickerWork _placesWork;
        private readonly Services.PickerWork _validationWork;
        internal Task NavigationTask { get; private set; } = Task.CompletedTask;
        internal Task SortTask { get; private set; } = Task.CompletedTask;
        internal Task PlacesTask { get; private set; } = Task.CompletedTask;
        internal Task AcceptanceTask { get; private set; } = Task.CompletedTask;

        public ObservableCollection<PickerPlace> Places  { get; } = [];
        public ObservableCollection<PickerEntry> Entries { get; } = [];

        private readonly List<PickerEntry> _raw = [];
        private string _currentDir = string.Empty;
        private bool _navigating;   // suppresses selection feedback while lists rebuild
        private int  _viewMode;     // 0 list, 1 icons, 2 details
        private int _pickerIconSize = 32;
        private int _pickerWheelDelta;
        private static readonly int[] PickerIconSizes = [16, 32, 48, 96];
        private int  _sortKey;      // 0 name, 1 size, 2 modified
        private bool _sortAsc = true;

        // Segoe MDL2 Assets glyphs, built from codepoints so the source stays pure ASCII.
        private static readonly string GlyphHome      = ((char)0xE80F).ToString();   // home
        private static readonly string GlyphDesktop   = ((char)0xE7F4).ToString();   // monitor
        private static readonly string GlyphDocuments = ((char)0xE8A5).ToString();   // document
        private static readonly string GlyphDownloads = ((char)0xE896).ToString();   // download arrow
        private static readonly string GlyphPictures  = ((char)0xE91B).ToString();   // photo
        private static readonly string GlyphDrive     = ((char)0xEDA2).ToString();   // hard drive
        private static readonly string ArrowUp        = ((char)0xE70E).ToString();   // chevron up
        private static readonly string ArrowDown      = ((char)0xE70D).ToString();   // chevron down

        /// <summary>
        /// Whether a saved top-left corner is worth restoring. Any real number is: a monitor
        /// to the left of or above the primary one has negative coordinates, and a spot that is
        /// now off every screen is pulled back by WorkAreaFit when the window opens.
        /// </summary>
        internal static bool UsableSavedPosition(double x, double y)
            => !double.IsNaN(x) && !double.IsInfinity(x) && !double.IsNaN(y) && !double.IsInfinity(y);

        internal void RememberPlace()
        {
            try
            {
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                double drawn = KillerFamily.Windowing.DialogScale.Drawn(this);   // or it would grow at every opening
                Services.ThemeManager.SetSetting("PickerW", (Width / drawn).ToString(ci));
                Services.ThemeManager.SetSetting("PickerH", (Height / drawn).ToString(ci));
                Services.ThemeManager.SetSetting("PickerX", Left.ToString(ci));
                Services.ThemeManager.SetSetting("PickerY", Top.ToString(ci));
            }
            catch { /* registry unavailable - not worth failing the close */ }
        }

        public FolderPickerDialog(string? initialPath = null)
        {
            _navigationWork = new Services.PickerWork(Dispatcher);
            _sortWork = new Services.PickerWork(Dispatcher);
            _placesWork = new Services.PickerWork(Dispatcher);
            _validationWork = new Services.PickerWork(Dispatcher);
            Closed += (_, _) => { _navigationWork.Dispose(); _sortWork.Dispose(); _placesWork.Dispose(); _validationWork.Dispose(); };
            InitializeComponent();
            RowStrip.KeepOver(DetailsHeader, FolderList, 10);
            RowStripes.Watch(FolderList);
            DialogFade.Follow(this, RootBorder);
            // Esc is Cancel. Enter is Select, the default button, except in the path box, which goes to the typed path.
            PreviewKeyDown += (_, e) => { if (e.Key == Key.Escape) { Close(); e.Handled = true; } };
            try
            {
                var decoder = System.Windows.Media.Imaging.BitmapDecoder.Create(
                    new System.Uri("pack://application:,,,/Resources/ksh-icon.ico"),
                    System.Windows.Media.Imaging.BitmapCreateOptions.None,
                    System.Windows.Media.Imaging.BitmapCacheOption.OnLoad);
                TitleIcon.Source = decoder.Frames[0];
            }
            catch { TitleIcon.Visibility = Visibility.Collapsed; }
            PathBox.TextChanged += (_, _) => _validationWork.Cancel();
            void RefreshPickerChrome() => PickerWindowChrome.Apply(this, RootBorder);
            Loaded += (_, _) => Services.ThemeManager.ThemeChanged += RefreshPickerChrome;
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= RefreshPickerChrome;

            // Remember the last picker size AND placement across opens and restarts
            // (HKCU\Software\KillerShell via the shared registry setting hooks).
            try
            {
                var ci = System.Globalization.CultureInfo.InvariantCulture;
                if (double.TryParse(Services.ThemeManager.GetSetting("PickerW"),
                        System.Globalization.NumberStyles.Float, ci, out double w) &&
                    double.TryParse(Services.ThemeManager.GetSetting("PickerH"),
                        System.Globalization.NumberStyles.Float, ci, out double h))
                {
                    // Not capped to the primary monitor's work area: the picker may come back on
                    // a bigger one. WorkAreaFit sizes it to whichever monitor it lands on.
                    if (!double.IsNaN(w) && !double.IsInfinity(w) && w > 0) Width = Math.Max(MinWidth, w);
                    if (!double.IsNaN(h) && !double.IsInfinity(h) && h > 0) Height = Math.Max(MinHeight, h);
                }
                if (double.TryParse(Services.ThemeManager.GetSetting("PickerX"),
                        System.Globalization.NumberStyles.Float, ci, out double x) &&
                    double.TryParse(Services.ThemeManager.GetSetting("PickerY"),
                        System.Globalization.NumberStyles.Float, ci, out double y))
                {
                    if (UsableSavedPosition(x, y))
                    {
                        WindowStartupLocation = WindowStartupLocation.Manual;
                        Left = x;
                        Top  = y;
                    }
                }
            }
            catch { /* bad/missing value - keep the default size/placement */ }
            Closing += (_, _) => RememberPlace();
            // Win11 rounds the HWND and draws the drop shadow (no-op on Win10) -
            // same native-chrome approach as the KillerScan main window. The hook also
            // claims WM_ERASEBKGND (KillerPDF's anti-flash trick for resizes).
            SourceInitialized += (_, _) =>
            {
                PickerWindowChrome.Apply(this, RootBorder);
                var src = (System.Windows.Interop.HwndSource?)PresentationSource.FromVisual(this);
                src?.AddHook((h, msg, w, l, ref handled) =>
                {
                    if (msg == 0x0014 /* WM_ERASEBKGND */) { handled = true; return new IntPtr(1); }
                    return IntPtr.Zero;
                });
            };
            // Same as FileDialog: pull a restored spot back onto a monitor that still exists.
            SourceInitialized += (_, _) => KillerFamily.Windowing.WorkAreaFit.Fit(this);

            BuildPlaces();
            PlacesList.ItemsSource = Places;
            FolderList.ItemsSource = Entries;
            ApplyView();

            string fallback = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var exists = FolderExists;
            var read = ReadDirectory;
            StartNavigation(token =>
            {
                string start = !string.IsNullOrWhiteSpace(initialPath) && exists(initialPath!) ? initialPath! : fallback;
                return (start, read(start, token));
            });
        }

        // ── Quick places: known folders + ready drives ───────────────────────────
        private void BuildPlaces()
        {
            PickerPlace[] known =
            [
                new(GlyphHome, Loc("Str_QA_Home"), Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)),
                new(GlyphDesktop, Loc("Str_QA_Desktop"), Environment.GetFolderPath(Environment.SpecialFolder.Desktop)),
                new(GlyphDocuments, Loc("Str_QA_Documents"), Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments)),
                new(GlyphDownloads, Loc("Str_QA_Downloads"), Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Downloads")),
                new(GlyphPictures, Loc("Str_QA_Pictures"), Environment.GetFolderPath(Environment.SpecialFolder.MyPictures)),
            ];
            var read = ReadDrives;
            var exists = FolderExists;
            PlacesTask = _placesWork.RunAsync(token =>
            {
                var places = new List<PickerPlace>();
                foreach (var place in known)
                {
                    token.ThrowIfCancellationRequested();
                    if (place.Path.Length > 0 && exists(place.Path)) places.Add(place);
                }
                foreach (var place in read(token)) places.Add(new PickerPlace(GlyphDrive, place.Label, place.Path));
                return places.ToArray();
            }, (places, token) => Services.PickerWork.PublishAsync(places, Places, token, MutateRows));
        }

        private static string Loc(string key)
            => Application.Current.TryFindResource(key) as string ?? key;

        // ── Navigation ───────────────────────────────────────────────────────────
        private void NavigateTo(string dir)
        {
            if (string.IsNullOrWhiteSpace(dir)) return;
            var read = ReadDirectory;
            StartNavigation(token => (dir, read(dir, token)));
        }

        private void StartNavigation(Func<CancellationToken, (string Directory, Services.PickerListing? Listing)> read)
        {
            _sortWork.Cancel();
            _validationWork.Cancel();
            NavigationTask = _navigationWork.RunAsync(read, async (result, token) =>
            {
                if (result.Listing == null) { SelMeta.Text = Loc("Str_Dlg_NoSuchFolder"); return; }
                string dir = result.Directory;
                _currentDir = dir;
                PathBox.Text = dir;
                _raw.Clear();
                _raw.AddRange(result.Listing.Entries);
                await ApplySortAsync();
                token.ThrowIfCancellationRequested();
                UpButton.IsEnabled = Directory.GetParent(dir) != null;
                UpdateInfoSummary();
                // A folder too big or slow to read in full still opens; say what is missing.
                if (Services.PickerDirectoryReader.LimitNote(result.Listing.Limit, Loc) is { } note) SelMeta.Text = note;
            }, _ => SelMeta.Text = Loc("Str_Dlg_NoSuchFolder"));
        }

        private void Up_Click(object sender, RoutedEventArgs e)
        {
            var parent = Directory.GetParent(_currentDir);
            if (parent != null) NavigateTo(parent.FullName);
        }

        private void Places_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_navigating) return;
            if (PlacesList.SelectedItem is PickerPlace p) NavigateTo(p.Path);
        }

        private void Folders_SelectionChanged(object sender, SelectionChangedEventArgs e)
        {
            if (_navigating) return;
            if (FolderList.SelectedItem is PickerEntry en)
            {
                // Only folders are pickable; a file click just shows its details below.
                if (en.IsFolder) PathBox.Text = en.FullPath;
                ShowName(en.Name);
                SelMeta.Text = Services.BidiText.LeftToRight(en.IsFolder
                    ? en.ModifiedLabel
                    : $"{en.SizeLabel}  |  {en.ModifiedLabel}");
            }
            else UpdateInfoSummary();
        }

        private void Folders_DoubleClick(object sender, MouseButtonEventArgs e)
        {
            if (FolderList.SelectedItem is PickerEntry en && en.IsFolder) NavigateTo(en.FullPath);
        }

        private void PathBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter) return;
            var typed = PathBox.Text?.Trim();
            if (!string.IsNullOrEmpty(typed)) NavigateTo(typed!);
            e.Handled = true;
        }

        // Footer info when nothing is selected: current folder + content counts.
        private void UpdateInfoSummary()
        {
            int folders = _raw.Count(x => x.IsFolder);
            int files   = _raw.Count - folders;
            var leaf    = Path.GetFileName(_currentDir.TrimEnd('\\'));
            ShowName(leaf.Length == 0 ? _currentDir : leaf);
            SelMeta.Text = string.Format(Loc("Str_Sum_Counts"), folders, files);
        }

        // The name beside the buttons, cut off at its own end in a window of either direction.
        private void ShowName(string name)
        {
            Services.BidiText.SetName(SelName, name);
            SelName.Text = Services.BidiText.Isolate(name);
        }

        // ── View modes ───────────────────────────────────────────────────────────
        private void ViewList_Click(object sender, RoutedEventArgs e)    => SetView(0);
        private void ViewIcons_Click(object sender, RoutedEventArgs e)   => SetView(1);
        private void ViewDetails_Click(object sender, RoutedEventArgs e) => SetView(2);

        private void SetView(int mode)
        {
            _viewMode = mode;
            ApplyView();
        }

        /// <summary>
        /// The three views differ in panel, template AND scroll direction - that last one is the
        /// part that is easy to miss. List view wraps into columns and scrolls sideways, which
        /// only works if vertical scrolling is DISABLED: an enabled vertical ScrollViewer hands
        /// the panel infinite height, so a vertical WrapPanel never wraps and you get one tall
        /// column.
        /// </summary>
        /// <remarks>
        /// This is FileDialog.xaml.cs ApplyView, ported verbatim (2026-08-09). The copy here had
        /// drifted badly: icons view asked for "PanelWrap", which is real but is declared in
        /// FilePane.xaml's OWN ListBox resources - a pane-local key a dialog's FindResource can
        /// never see, so it threw ResourceReferenceKeyNotFoundException and took the app down.
        /// It also used PanelStack for LIST view, so the pane rendered as one tall column
        /// instead of Explorer's columns-scrolling-right, never applied IconTemplate at all,
        /// and set no scroll directions. The app-level keys, the ones a dialog can actually
        /// resolve, are PanelListCols / PanelIconGrid / PanelStack and
        /// RowTemplate / IconTemplate / DetailsTemplate, all in Controls.xaml.
        /// </remarks>
        private void ApplyView()
        {
            Resources["PickerIconSize"] = (double)_pickerIconSize;
            Resources["PickerIconTileWidth"] = (double)Math.Max(96, _pickerIconSize + 36);
            switch (_viewMode)
            {
                case 1:  // icons: grid, wraps across, scrolls down
                    FolderList.ItemsPanel   = (ItemsPanelTemplate)FindResource("PanelIconGrid");
                    FolderList.ItemTemplate = (DataTemplate)FindResource("IconTemplate");
                    ScrollViewer.SetHorizontalScrollBarVisibility(FolderList, ScrollBarVisibility.Disabled);
                    ScrollViewer.SetVerticalScrollBarVisibility(FolderList, ScrollBarVisibility.Auto);
                    break;

                case 2:  // details: one row per entry, scrolls down
                    FolderList.ItemsPanel   = (ItemsPanelTemplate)FindResource("PanelStack");
                    FolderList.ItemTemplate = (DataTemplate)FindResource("DetailsTemplate");
                    ScrollViewer.SetHorizontalScrollBarVisibility(FolderList, ScrollBarVisibility.Disabled);
                    ScrollViewer.SetVerticalScrollBarVisibility(FolderList, ScrollBarVisibility.Auto);
                    break;

                default: // list: columns of small icons, scrolls RIGHT
                    FolderList.ItemsPanel   = (ItemsPanelTemplate)FindResource("PanelListCols");
                    FolderList.ItemTemplate = (DataTemplate)FindResource("RowTemplate");
                    ScrollViewer.SetHorizontalScrollBarVisibility(FolderList, ScrollBarVisibility.Auto);
                    ScrollViewer.SetVerticalScrollBarVisibility(FolderList, ScrollBarVisibility.Disabled);
                    break;
            }

            // Only the view with columns has lines to keep track of.
            FolderList.Tag = _viewMode == 2 ? "columns" : null;
            DetailsHeader.Visibility = _viewMode == 2 ? Visibility.Visible : Visibility.Collapsed;
            ViewListBtn.Tag    = _viewMode == 0 ? "on" : null;
            ViewIconsBtn.Tag   = _viewMode == 1 ? "on" : null;
            ViewDetailsBtn.Tag = _viewMode == 2 ? "on" : null;
        }

        private void ChangePickerView(int delta)
        {
            _pickerWheelDelta += delta;
            int steps = _pickerWheelDelta / 120;
            _pickerWheelDelta %= 120;
            if (steps == 0) return;
            int current = _viewMode == 2 ? 0 : _viewMode == 0 ? 1 :
                Array.IndexOf(PickerIconSizes, _pickerIconSize) + 2;
            int next = Math.Max(0, Math.Min(PickerIconSizes.Length + 1, current + steps));
            if (next >= 2) _pickerIconSize = PickerIconSizes[next - 2];
            SetView(next == 0 ? 2 : next == 1 ? 0 : 1);
        }

        /// <summary>
        /// List view (the default) wraps into columns and scrolls RIGHT with vertical scrolling
        /// explicitly disabled (see ApplyView) - a plain mouse wheel only ever drives vertical
        /// scroll, so without this it has nothing to grab onto. Icons/Details already scroll fine
        /// under the wheel since they scroll vertically. Ported from FileDialog.xaml.cs with the
        /// view fix - the wheel was dead in this dialog's list view for the same reason.
        /// </summary>
        private void FolderList_PreviewMouseWheel(object sender, MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                ChangePickerView(e.Delta);
                e.Handled = true;
                return;
            }
            _pickerWheelDelta = 0;
            if (_viewMode != 0) return;
            var sv = FindScrollViewer(FolderList);
            if (sv == null) return;
            KillerFamily.Controls.WheelScroll.By(sv, -e.Delta, sideways: true);
            e.Handled = true;
        }

        private static ScrollViewer? FindScrollViewer(DependencyObject root)
        {
            if (root is ScrollViewer found) return found;
            int n = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
            for (int i = 0; i < n; i++)
                if (FindScrollViewer(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } sv) return sv;
            return null;
        }

        // ── Sorting ──────────────────────────────────────────────────────────────
        private void SortName_Click(object sender, RoutedEventArgs e)     => SetSort(0);
        private void SortSize_Click(object sender, RoutedEventArgs e)     => SetSort(1);
        private void SortModified_Click(object sender, RoutedEventArgs e) => SetSort(2);

        private void SetSort(int key)
        {
            if (_sortKey == key) _sortAsc = !_sortAsc;
            else { _sortKey = key; _sortAsc = key == 0; }   // size/modified start biggest/newest first
            ApplySort();
        }

        // Folders always list before files; within each group the sort key applies
        // (folders fall back to name order for the size key - they have no size here).
        private void ApplySort() => SortTask = ApplySortAsync();

        private Task ApplySortAsync()
        {
            var raw = _raw.ToArray();
            int key = _sortKey;
            bool ascending = _sortAsc;
            string? selected = (FolderList.SelectedItem as PickerEntry)?.FullPath;
            int Cmp(PickerEntry a, PickerEntry b)
            {
                int r = key switch
                {
                    1 => (a.IsFolder && b.IsFolder)
                            ? string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase)
                            : a.SizeBytes.CompareTo(b.SizeBytes),
                    2 => a.Modified.CompareTo(b.Modified),
                    _ => string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase),
                };
                return ascending ? r : -r;
            }
            return _sortWork.RunAsync(token =>
            {
                var folders = raw.Where(x => x.IsFolder).ToList();
                var files = raw.Where(x => !x.IsFolder).ToList();
                folders.Sort(Cmp);
                files.Sort(Cmp);
                return folders.Concat(files).ToArray();
            }, async (ordered, token) =>
            {
                await Services.PickerWork.PublishAsync(ordered, Entries, token, MutateRows);
                token.ThrowIfCancellationRequested();
                if (selected != null && FolderList.SelectedItem == null)
                    MutateRows(() => FolderList.SelectedItem = Entries.FirstOrDefault(entry => entry.FullPath == selected));
                EmptyHint.Visibility = Entries.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
                NameArrow.Text = key == 0 ? (ascending ? ArrowUp : ArrowDown) : string.Empty;
                SizeArrow.Text = key == 1 ? (ascending ? ArrowUp : ArrowDown) : string.Empty;
                ModArrow.Text = key == 2 ? (ascending ? ArrowUp : ArrowDown) : string.Empty;
            });
        }

        private void MutateRows(Action change)
        {
            bool was = _navigating;
            _navigating = true;
            try { change(); }
            finally { _navigating = was; }
        }

        // ── Chrome / confirm ─────────────────────────────────────────────────────
        private void TitleBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e) => DialogChrome.Drag(this, e);

        // The status bar's size grip (98SE): hand the drag to Windows as a resize of the corner the
        // grip sits in, the same as the main window footer's grip (Chrome.cs). A right-to-left
        // language mirrors it into the bottom-left corner.
        private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
        {
            if (WindowState != WindowState.Normal) return;
            e.Handled = true;
            var direction = (sender as FrameworkElement)?.FlowDirection ?? FlowDirection;
            SendMessage(new System.Windows.Interop.WindowInteropHelper(this).Handle,
                        0x00A1 /* WM_NCLBUTTONDOWN */, new IntPtr(Services.LayoutDirection.GripHitTest(direction)), IntPtr.Zero);
        }

        // WPF mirrors the grip but not its diagonal cursor.
        private void ResizeGrip_QueryCursor(object sender, QueryCursorEventArgs e)
        {
            if (sender is not FrameworkElement grip) return;
            e.Cursor = Services.LayoutDirection.GripCursor(grip.FlowDirection);
            e.Handled = true;
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")]
        private static extern IntPtr SendMessage(IntPtr hWnd, int msg, IntPtr wParam, IntPtr lParam);

        private void Cancel_Click(object sender, RoutedEventArgs e) => Close();

        private void OK_Click(object sender, RoutedEventArgs e)
        {
            if (!NavigationTask.IsCompleted)
            {
                // A folder is still opening. Say so with the wait cursor rather than ignoring OK.
                Cursor = System.Windows.Input.Cursors.Wait;
                NavigationTask.ContinueWith(_ => Dispatcher.BeginInvoke((Action)(() => Cursor = null)));
                return;
            }
            var path = PathBox.Text?.Trim();
            var exists = FolderExists;
            AcceptanceTask = _validationWork.RunAsync(_ => !string.IsNullOrEmpty(path) && exists(path!), (valid, token) =>
            {
                if (valid)
                {
                    SelectedPath = path;
                    DialogResult = true;
                }
                Close();
                return Task.CompletedTask;
            });
        }
    }

    public sealed class PickerPlace(string glyph, string label, string path, bool pinned = false)
    {
        public string Glyph { get; } = glyph;

        /// <summary>The Killer icon, where that code means something else.</summary>
        public string? GlyphName => Glyph switch { "\uE8A5" => "document", "\uE91B" => "pictures", _ => null };

        public string Label { get; } = label;
        public string Path  { get; } = path;

        public override string ToString() => Label;
        public bool Pinned { get; } = pinned;
    }

    // One row in the folder pane: a subfolder or a (dimmed, non-pickable) file.
    public sealed class PickerEntry(string name, string fullPath, bool isFolder, long sizeBytes, DateTime modified)
    {
        private static readonly string GlyphFolder = ((char)0xE8B7).ToString();
        private static readonly string GlyphFile   = ((char)0xE8A5).ToString();

        public string   Name      { get; } = name;
        public string   FullPath  { get; } = fullPath;
        public bool     IsFolder  { get; } = isFolder;
        public long     SizeBytes { get; } = sizeBytes;
        public DateTime Modified  { get; } = modified;

        public override string ToString() => Name;

        public string Glyph         => IsFolder ? GlyphFolder : GlyphFile;

        /// <summary>Real Explorer icon, 16px, for the list and details rows. Lazily fetched and
        /// cached by extension in ShellIcons, so binding it per row is cheap.</summary>
        public System.Windows.Media.ImageSource? Icon
            => Services.ShellIcons.Small(FullPath, IsFolder);

        /// <summary>Real Explorer icon, 32px, for the icon grid.</summary>
        public System.Windows.Media.ImageSource? IconLarge
            => Services.ShellIcons.Large(FullPath, IsFolder);
        public string SizeLabel     => IsFolder ? string.Empty : FormatSize(SizeBytes);
        public string ModifiedLabel => Modified == DateTime.MinValue ? string.Empty : Services.DisplayTime.Minutes(Modified);

        private static string FormatSize(long b)
        {
            if (b < 1024) return b + " B";
            double kb = b / 1024.0;
            if (kb < 1024) return kb.ToString("0") + " KB";
            double mb = kb / 1024.0;
            if (mb < 1024) return mb.ToString("0.0") + " MB";
            return (mb / 1024.0).ToString("0.00") + " GB";
        }
    }
}
