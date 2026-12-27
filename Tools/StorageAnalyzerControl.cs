using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Shell;
using KillerFamily.Accessibility;

// The control behind a Storage Analyzer tab: pick a folder or drive, scan it, and see every
// byte as a WizTree/WinDirStat-style treemap - a rectangle per file, area proportional to
// size, folders as nested outlines, drawn in KillerShell's own retro language.
//
// Elevated scans of a local NTFS volume enumerate the MFT by file ID, then query file sizes
// directly from the volume handle. Everything else uses the parallel FindFirstFileExW directory
// walk: non-NTFS and network paths, ordinary accounts, and any machine where the MFT APIs refuse
// the request. Both routes build the exact same FsNode tree for the renderer.
//
// Rendering is done by hand on one surface, the same reasoning as the terminal: a scan of a
// system drive is easily 200k+ visible rectangles, and one OnRender pass over frozen brushes
// is fast where 200k elements would not be. Rects smaller than a couple of pixels are pruned
// - their bytes are already inside their parent's rectangle.
//
// Same "own host, own control, MOVED not rebuilt between activations" rule as
// ProcessListControl/EventViewerControl/PerformanceMonitorControl (Shell/StorageTabs.cs): the
// scan result is the state, and a rebuild would throw a whole scan away on a tab switch.
namespace KillerShell.Tools
{
    internal sealed partial class StorageAnalyzerControl : Grid
    {
        // ── The scanned tree ─────────────────────────────────────
        private sealed class FsNode
        {
            internal string Name = "";
            internal long Size;                 // files: the file's bytes; dirs: aggregated after the scan
            internal bool IsDir;
            internal FsNode? Parent;
            internal List<FsNode>? Children;    // dirs only, sorted largest-first after the scan
            internal Rect Rect;                 // where the last render put it (see _gen)
            internal int Gen;                   // render generation Rect belongs to - stale rects must not hit-test
        }

        private FsNode? _root;                  // the scan result
        private FsNode? _zoomRoot;              // what the map currently shows (a dir under _root)
        private string _rootPath = "";
        private FsNode? _hover;
        private FsNode? _selected;
        private int _gen;

        // ── Scan machinery ───────────────────────────────────────
        private sealed class ScanState
        {
            internal readonly string Path;
            internal FsNode Root;
            private readonly CancellationTokenSource _cancellation = new();
            private bool _finished;
            internal readonly CancellationToken Token;
            internal readonly ConcurrentQueue<(string Path, FsNode Node)> Queue = new();
            internal int Pending = 1;           // directories queued but not fully processed
            internal int WorkersRemaining;
            internal long Files, Directories, Bytes, Skipped;

            internal ScanState(string path)
            {
                Path = path;
                Token = _cancellation.Token;
                Root = new FsNode { Name = path, IsDir = true, Children = [] };
                Queue.Enqueue((path, Root));
            }

            internal void Cancel()
            {
                lock (_cancellation)
                    if (!_finished) _cancellation.Cancel();
            }

            internal void Complete()
            {
                // Worker cleanup must still run after the dispatcher stops, while a late
                // Stop request must never cancel an already disposed token source.
                lock (_cancellation)
                {
                    if (_finished) return;
                    _finished = true;
                    _cancellation.Dispose();
                }
            }
        }

        private ScanState? _scan;
        private bool _scanning;
        private readonly DispatcherTimer _progressTimer;
        private readonly Func<string, CancellationToken, Services.StorageDirectoryReadResult> _readDirectory;
        private readonly Func<string, bool> _canUseMft;
        private readonly Func<string, CancellationToken, Services.StorageMftReadResult?> _readMft;
        private readonly Func<ModifierKeys> _keyboardModifiers;

        // ── UI ───────────────────────────────────────────────────
        private readonly TextBox _targetBox;
        private readonly Button _scanBtn;
        private readonly StackPanel _breadcrumb;
        private readonly Grid _bar;

        /// <summary>
        /// Where scan progress, the finished summary and errors go: the WINDOW's own status
        /// bar, via the tab's per-tab status line (StorageTabs.cs wires this to SetTabStatus).
        /// It was an inline TextBlock in the target bar first, and every progress update
        /// resized the target box beside it - status text belongs in the status bar.
        /// </summary>
        internal Action<string>? ReportStatus;
        internal Action? ExportRequested;
        private readonly TreemapSurface _map;
        private readonly TextBlock _footerLeft;
        private readonly TextBlock _footerRight;
        private readonly Border _categoryLegend;

        // Color mode, persisted app-wide: "cat" = by extension category, "folder" = by
        // top-level folder hue. Toggled from the toolbar pair or the map's context menu.
        private bool _colorByFolder;
        private readonly Border _colorTypeBtn = null!;
        private readonly Border _colorFolderBtn = null!;

        // ── View controls (toolbar, right of Scan) ───────────────
        // Both are VIEW filters over the existing tree, never rescans: changing either just
        // re-lays the map out, so they are instant even on a million-file scan.
        //
        // DEPTH: how many folder levels below the zoom root get their own rectangles. 0 is
        // unlimited (every file individually). At 1, each immediate child folder is ONE solid
        // block - which is the "where did my space actually go" read, and the fastest possible
        // paint. A depth-capped folder is drawn as a single rect carrying its whole subtree's
        // bytes, so no space ever goes missing from the picture, it is only summarized.
        private int _depthLimit;
        private static readonly int[] DepthChoices = [0, 1, 2, 3, 4];
        private readonly Border _depthBtn = null!;
        private readonly TextBlock _depthBadge = null!;

        // MIN SIZE: anything smaller is folded away rather than drawn. The bytes are NOT lost -
        // a hidden child still counts inside its parent's rectangle - so the map stays honest
        // while the thousands of sub-pixel rects that cost the most to draw disappear.
        private long _minSize;
        private static readonly long[] MinSizeChoices = [0, 1L << 20, 10L << 20, 100L << 20];
        private readonly Border _minSizeBtn = null!;
        private readonly TextBlock _minBadge = null!;

        internal StorageAnalyzerControl(string? initialPath,
            Func<string, CancellationToken, Services.StorageDirectoryReadResult>? readDirectory = null,
            Func<string, bool>? canUseMft = null,
            Func<string, CancellationToken, Services.StorageMftReadResult?>? readMft = null,
            Func<ModifierKeys>? keyboardModifiers = null)
        {
            _readDirectory = readDirectory ?? Services.StorageDirectoryReader.ReadForMap;
            _canUseMft = canUseMft ?? CanUseMftFastPath;
            _readMft = readMft ?? ReadMft;
            _keyboardModifiers = keyboardModifiers ?? (() => Keyboard.Modifiers);
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // target + scan bar
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // breadcrumb
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) }); // the map
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // storage-info footer
            ToolTabChrome.SetBarRows(this, 1);   // the scan bar follows bottom tabs (ToolTabChrome.PlaceBars)

            this.SetResourceReference(BackgroundProperty, "PaneBrush");
            ToolTabChrome.Ink(this);
            // Grain over the opaque root, all four rows - same as the other tool tabs: an
            // opaque face hides the pane's own grain layer, so it repaints its own. The map
            // and its well are opaque surfaces above this; the bar and footer rows show it.
            var rootGrain = ToolTabChrome.Grain();
            SetRowSpan(rootGrain, 4);
            Children.Add(rootGrain);

            // Focusable so the tab can actually OWN the keyboard: StorageAnalyzerHasFocus walks
            // up from the focused element, and the local single-key shortcuts below need
            // something inside this control to be focused for that walk to succeed. A click
            // anywhere that is not an input lands here.
            // No Background assignment here: a local `Background = Brushes.Transparent` beats a
            // SetResourceReference in the dependency-property system, so the line that lived
            // here silently CANCELED the PaneBrush above - the tab showed the darker
            // MenuBackgroundBrush through on every theme where the two differ, which is twelve
            // of the thirteen. The opaque PaneBrush is every bit as hit-testable, so the
            // click-to-focus below lost nothing.
            Focusable = true;
            FocusVisualStyle = null;
            PreviewMouseLeftButtonDown += (_, e) =>
            {
                if (e.OriginalSource is not TextBox) Focus();
            };

            _colorByFolder = Services.ThemeManager.GetSetting("StorageColorMode") == "folder";
            _depthLimit = ReadIntSetting("StorageDepth", 0, DepthChoices);
            _minSize    = ReadLongSetting("StorageMinSize", 0, MinSizeChoices);

            // ── Row 0: target box, browse, scan/stop, view controls ───
            var bar = _bar = new Grid();
            bar.SetResourceReference(MarginProperty, "StorageBarMargin");
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            _targetBox = new TextBox
            {
                // A path reads left to right in every language.
                FlowDirection = FlowDirection.LeftToRight,
                VerticalContentAlignment = VerticalAlignment.Center,
                Text = !string.IsNullOrEmpty(initialPath) && Directory.Exists(initialPath)
                     ? initialPath!
                     : (Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\"),
            };
            _targetBox.SetResourceReference(TextBox.FontFamilyProperty, "MonoFont");
            SetColumn(_targetBox, 0);

            var browse = new Button { Width = 26, Height = 24, Margin = new Thickness(4, 0, 0, 0), Content = ((char)0xE838).ToString() };
            browse.SetResourceReference(FrameworkElement.StyleProperty, "ViewToggleBtn");
            browse.FontSize = 15;
            browse.SetResourceReference(ToolTipProperty, "Str_Storage_Browse");
            browse.Click += (_, _) =>
            {
                var dlg = new KillerShell.FolderPickerDialog(_targetBox.Text) { Owner = Window.GetWindow(this) };
                if (dlg.ShowDialog() == true && !string.IsNullOrEmpty(dlg.SelectedPath))
                    _targetBox.Text = dlg.SelectedPath;
            };
            SetColumn(browse, 1);

            _scanBtn = new Button { MinWidth = 64, Height = 24, Margin = new Thickness(6, 0, 0, 0), Padding = new Thickness(10, 0, 10, 0) };
            // Scan is the main action of this tab, so it is filled with the accent.
            _scanBtn.SetResourceReference(FrameworkElement.StyleProperty, "PrimaryButton");
            _scanBtn.SetResourceReference(ContentControl.ContentProperty, "Str_Storage_Scan");
            _scanBtn.Click += (_, _) => { if (_scanning) CancelScan(); else StartScan(); };
            SetColumn(_scanBtn, 2);

            // The view controls, grouped right of Scan behind a divider so they read as
            // "how the map is drawn" rather than as more of "what to scan".
            var viewGroup = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 0, 0) };

            var divider = new Border { Width = 1, Margin = new Thickness(0, 3, 8, 3), Opacity = 0.5 };
            divider.SetResourceReference(Border.BackgroundProperty, "PaneBorderBrush");
            viewGroup.Children.Add(divider);

            // E81E MapLayers for depth, E71C Filter (the funnel PipeBtn already uses, so it is
            // render-proven) for min size. Glyphs with tooltips rather than captions, the way
            // the rest of the app's toolbars read.
            // GLYPH CHECK, per the family rule that these are found by RENDERING candidates and
            // never by trusting the docs: E71C is proven in this repo, E81E is NOT used anywhere
            // else yet. If it draws a blank box, swap it for E7C1 or E71D - one constant here.
            _depthBtn = MakeFilterButton(0xE81E, "Str_Storage_DepthTip", out _depthBadge, BuildDepthMenu);
            viewGroup.Children.Add(_depthBtn);

            _minSizeBtn = MakeFilterButton(0xE71C, "Str_Storage_MinSizeTip", out _minBadge, BuildMinSizeMenu);
            viewGroup.Children.Add(_minSizeBtn);

            // The color pair: two glyph toggles wearing ViewToggleBtn, so the active one lights
            // with Tag="on" exactly like the pane's own view-mode strip. The blocks of the map for
            // by-type, E8B7 (folder) for by-folder.
            _colorTypeBtn = MakeColorToggle(new KillerFamily.Controls.DrawnIcon(KillerFamily.Controls.IconDrawing.MapBlocks, 15)
                { HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center }, "Str_Storage_ColorByType", byFolder: false);
            _colorFolderBtn = MakeColorToggle(new Glyph
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 15,
                Text = ((char)0xE8B7).ToString(),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            }, "Str_Storage_ColorByFolder", byFolder: true);
            viewGroup.Children.Add(_colorTypeBtn);
            viewGroup.Children.Add(_colorFolderBtn);

            SetColumn(viewGroup, 3);

            var export = new Button
            {
                Width = 26, Height = 24, Margin = new Thickness(6, 0, 0, 0),
                Content = ((char)0xEDE1).ToString()
            };
            export.SetResourceReference(FrameworkElement.StyleProperty, "ViewToggleBtn");
            export.FontSize = 15;
            export.SetResourceReference(ToolTipProperty, "Str_Btn_Export");
            export.Click += (_, _) => ExportRequested?.Invoke();
            SetColumn(export, 4);

            bar.Children.Add(_targetBox);
            bar.Children.Add(browse);
            bar.Children.Add(_scanBtn);
            bar.Children.Add(viewGroup);
            bar.Children.Add(export);
            SetRow(bar, 0);
            Children.Add(bar);

            // ── Row 1: breadcrumb of the zoom root ───────────────
            _breadcrumb = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(10, 0, 10, 4), Visibility = Visibility.Collapsed };
            SetRow(_breadcrumb, 1);
            Children.Add(_breadcrumb);

            // ── Row 2: the treemap ───────────────────────────────
            _map = new TreemapSurface(this);
            var mapWell = new Border
            {
                BorderThickness = new Thickness(1),
                Child = _map,
            };
            mapWell.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            _mapWell = mapWell;
            ApplySurfaces();

            // The sunken tier is the MAP, not the whole tab: StorageHost deliberately carries
            // no host-level well (a well around everything wrapped the target bar too, and on
            // 98SE its dark top bevel made the bar read as recessed chrome). The four bevel
            // Borders here are the same crossed sunken pair + inner pair FilePane's wells use,
            // all token-driven and inert off 98SE.
            var mapArea = new Grid();
            mapArea.SetResourceReference(MarginProperty, "MonitorGridMargin");
            mapArea.Children.Add(mapWell);
            _categoryLegend = BuildCategoryLegend();
            Panel.SetZIndex(_categoryLegend, 4);
            mapArea.Children.Add(_categoryLegend);
            void AddBevel(string brushKey, string thickKey, bool inner)
            {
                var b = new Border { IsHitTestVisible = false };
                b.SetResourceReference(Border.BorderBrushProperty, brushKey);
                b.SetResourceReference(Border.BorderThicknessProperty, thickKey);
                if (inner) b.SetResourceReference(MarginProperty, "PaneBevelInnerMargin");
                Panel.SetZIndex(b, 5);
                mapArea.Children.Add(b);
            }
            AddBevel("PaneBevelDarkBrush",   "PaneBevelLightThickness", inner: false);
            AddBevel("PaneBevelLightBrush",  "PaneBevelDarkThickness",  inner: false);
            AddBevel("PaneBevelDark2Brush",  "PaneBevel2LightThickness", inner: true);
            AddBevel("PaneBevelLight2Brush", "PaneBevel2DarkThickness",  inner: true);
            SetRow(mapArea, 2);
            Children.Add(mapArea);

            _map.MouseMove += Map_MouseMove;
            _map.MouseLeave += (_, _) => { _hover = null; UpdateFooterLeft(); _map.InvalidateOverlay(); };
            _map.MouseLeftButtonDown += Map_MouseLeftButtonDown;
            _map.MouseRightButtonUp += (_, e) => { Map_RightClick(e); e.Handled = true; };

            // ── Row 3: the storage-info footer ───────────────────
            // The app footer's height and type (MainWindow.xaml FooterRow, StatusText): FooterHeight, Killer Sans at 16
            // in the footer's text color, so the tab's own status strip reads as the same kind of line.
            var footer = new Grid { Margin = new Thickness(10, 0, 10, 0) };
            footer.SetResourceReference(HeightProperty, "FooterHeight");
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            footer.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            // NO TextTrimming: that ellipsizes the TAIL, which on this line is the file name,
            // the size and the percentage - everything worth reading. ElideFooterLeft trims from
            // the FRONT instead and SizeChanged re-cuts it, so a resize re-measures against the
            // untrimmed original. Same treatment as the window footer's status line.
            _footerLeft = new TextBlock { FontSize = 16, VerticalAlignment = VerticalAlignment.Center };
            _footerLeft.SetResourceReference(TextBlock.FontFamilyProperty, "BrandSansFont");
            _footerLeft.SetResourceReference(TextBlock.ForegroundProperty, "TextFooter");
            TextOptions.SetTextFormattingMode(_footerLeft, TextFormattingMode.Ideal);
            _footerLeft.SizeChanged += (_, _) => ElideFooterLeft();
            _footerRight = new TextBlock { FontSize = 16, Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            _footerRight.SetResourceReference(TextBlock.FontFamilyProperty, "BrandSansFont");
            TextOptions.SetTextFormattingMode(_footerRight, TextFormattingMode.Ideal);
            _footerRight.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            SetColumn(_footerLeft, 0);
            SetColumn(_footerRight, 1);
            footer.Children.Add(_footerLeft);
            footer.Children.Add(_footerRight);
            SetRow(footer, 3);
            Children.Add(footer);

            // Every control touched by this method must exist first. In particular, the
            // category legend was added after the toolbar and the old call above ran before its
            // readonly field was assigned, crashing the tab during construction.
            SyncViewButtons();

            _progressTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            _progressTimer.Tick += (_, _) => UpdateProgressText();

            // Repaint on theme change: brushes here are frozen snapshots for speed, so a theme
            // switch has to drop the caches and redraw - same shape as the terminal's rebuild.
            Services.ThemeManager.ThemeChanged += OnThemeChanged;
        }

        private Border? _mapWell;

        /// <summary>
        /// The map is the file browser's lighter listing surface, and the bar and footer around it take the darker menu
        /// surface the folder bar uses (ToolBarBrush, as the admin tools' bars), so the map reads as the list it
        /// stands for. Every theme takes it, Trash Polka too, in place of the light PaneBrush frame there used to be
        /// around a dark MonitorCellBrush map.
        /// </summary>
        private void ApplySurfaces()
        {
            const string frame = "ToolBarBrush";
            Controls.ThemeMotif.SetBaseBrush(this, frame);
            SetResourceReference(BackgroundProperty, frame);
            if (_mapWell == null) return;
            const string map = "ListPaneBrush";
            Controls.ThemeMotif.SetBaseBrush(_mapWell, map);
            Controls.ThemeMotif.SetScreen(_mapWell, false);
            Controls.ThemeMotif.SetPart(_mapWell, Controls.MotifPart.Window);
            _mapWell.SetResourceReference(Border.BackgroundProperty, map);
        }

        private void OnThemeChanged()
        {
            ApplySurfaces();
            _penCache = null;
            _map.InvalidateMap();
            _map.InvalidateOverlay();
        }

        // ═══════════════════════════════════════════════════════════
        //  KEYBOARD  -  local to this tab
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Single-key shortcuts while the Storage tab has focus, the app's established
        /// local-shortcut convention (the CPU graph's bare L, the Processes grid's row keys).
        /// The window hands the keyboard over whenever StorageAnalyzerHasFocus is true and the
        /// chord is not a window chord (MainWindow.xaml.cs), so these never fight a global.
        ///
        /// The target box is a genuine text-editing surface: a bare D typed into a path must
        /// stay a D. Anything focused inside a TextBox therefore falls straight through.
        /// </summary>
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled) return;

            var mods = _keyboardModifiers();
            bool plain = mods == ModifierKeys.None;

            // Ctrl+Enter starts a scan from anywhere in the tab, including the target box, so
            // typing a path and running it never needs the mouse. Handle this chord before
            // preserving ordinary target-box text input below.
            if (e.Key == Key.Return && mods == ModifierKeys.Control)
            {
                if (!_scanning) StartScan();
                e.Handled = true;
                return;
            }

            if (Keyboard.FocusedElement is TextBox) return;

            if (plain && e.Key == Key.Apps)
            {
                e.Handled = true;
                return;
            }

            // The menu's other verbs on the selected rectangle: Shift+Enter opens it in a new tab,
            // Ctrl+F6 shows it in Explorer (the results list's key for that), Ctrl+Shift+C copies its
            // path (Windows' Copy as path).
            if (_selected != null && e.Key == Key.Return && mods == ModifierKeys.Shift)
            {
                OpenNodeInTab(_selected);
                e.Handled = true;
                return;
            }
            if (_selected != null && e.Key == Key.C && mods == (ModifierKeys.Control | ModifierKeys.Shift))
            {
                CopyNodePath(_selected);
                e.Handled = true;
                return;
            }

            if (_selected != null && e.Key == Key.F6 && mods == ModifierKeys.Control)
            {
                RevealNode(_selected);
                e.Handled = true;
                return;
            }

            if (!plain) return;

            switch (e.Key)
            {
                case Key.Down: SelectSibling(1); break;
                case Key.Up: SelectSibling(-1); break;
                case Key.Right:
                    if (_selected?.IsDir == true) SelectChild(_selected);
                    else if (_selected == null && _zoomRoot != null) SelectChild(_zoomRoot);
                    break;
                case Key.Left:
                    if (_selected?.Parent is { } selectedParent)
                    {
                        if (selectedParent.Parent != null) ZoomTo(selectedParent.Parent);
                        SelectNode(selectedParent);
                    }
                    break;
                case Key.D:      SetDepth(NextChoice(DepthChoices, _depthLimit)); break;
                case Key.M:      SetMinSize(NextChoice(MinSizeChoices, _minSize)); break;
                case Key.C:      SetColorMode(!_colorByFolder); break;
                case Key.F5:     if (!_scanning) StartScan(); break;
                case Key.Escape: if (_scanning) CancelScan(); else return; break;

                // Zooming, mirroring the browse pane's own navigation keys: Backspace climbs
                // one level, Home jumps to the scan root, Enter descends into what is selected.
                case Key.Back:
                    if (_zoomRoot?.Parent is { } up)
                    {
                        var previous = _zoomRoot;
                        ZoomTo(up);
                        SelectNode(previous);
                    }
                    break;
                case Key.Home:
                    if (_root != null) { ZoomTo(_root); SelectChild(_root); }
                    break;
                case Key.Return:
                    if (_selected is { IsDir: true } dir) SelectChild(dir);
                    else if (_selected?.Parent is { } parent && !ReferenceEquals(parent, _zoomRoot)) ZoomTo(parent);
                    break;

                case Key.Delete:
                    if (_selected != null) RecycleNode(_selected, FullPath(_selected));
                    break;

                default: return;   // not ours - let it bubble
            }
            e.Handled = true;
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            if (e.Key == Key.Apps && _keyboardModifiers() == ModifierKeys.None
                && Keyboard.FocusedElement is not TextBox)
            {
                ShowMapMenu(_selected, keyboard: true);
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyUp(e);
        }

        protected override void OnContextMenuOpening(ContextMenuEventArgs e)
        {
            e.Handled = true;
        }

        // ── View-control plumbing ────────────────────────────────
        private static int ReadIntSetting(string key, int fallback, int[] allowed)
        {
            string? s = Services.ThemeManager.GetSetting(key);
            if (s != null && int.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
                && Array.IndexOf(allowed, v) >= 0) return v;
            return fallback;
        }

        private static long ReadLongSetting(string key, long fallback, long[] allowed)
        {
            string? s = Services.ThemeManager.GetSetting(key);
            if (s != null && long.TryParse(s, NumberStyles.Integer, CultureInfo.InvariantCulture, out long v)
                && Array.IndexOf(allowed, v) >= 0) return v;
            return fallback;
        }

        /// <summary>Next value in a cycling choice list, wrapping. An unknown current value
        /// restarts at the head rather than sticking.</summary>
        private static T NextChoice<T>(T[] choices, T current)
        {
            int i = Array.IndexOf(choices, current);
            return choices[(i + 1) % choices.Length];
        }

        /// <summary>
        /// A filter button: bare glyph, tooltip, and a value flyout on click. The current value
        /// shows as a small badge beside the glyph ONLY while the filter is doing something -
        /// at its default the button is a clean glyph like the rest of the toolbar, and an
        /// active filter announces itself rather than hiding in a tooltip.
        /// </summary>
        private static Border MakeFilterButton(int glyph, string tipKey, out TextBlock badge, Func<ContextMenu> buildMenu)
        {
            var g = new Glyph
            {
                FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 15,
                Text = ((char)glyph).ToString(),
                VerticalAlignment = VerticalAlignment.Center,
            };
            badge = new TextBlock
            {
                FontSize = 9.5, Margin = new Thickness(3, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
                Visibility = Visibility.Collapsed,
            };
            badge.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");

            var row = new StackPanel { Orientation = Orientation.Horizontal };
            row.Children.Add(g);
            row.Children.Add(badge);

            var b = new Border
            {
                Height = 24, MinWidth = 26, Padding = new Thickness(5, 0, 5, 0),
                Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand, Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 3)),
                Child = row,
            };
            b.SetResourceReference(ToolTipProperty, tipKey);

            var capturedGlyph = g;
            b.MouseEnter += (_, _) => { if (b.Tag as string != "on") capturedGlyph.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush"); };
            b.MouseLeave += (_, _) => { if (b.Tag as string != "on") capturedGlyph.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); };
            b.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                // A tile card anchored to its own button, the same placement the pane's other cards use.
                MainWindow.OpenUnder(buildMenu(), b);
            };
            return b;
        }

        // One tile per value, the current one filled. Tile ids are the value itself ("0", "2",
        // "1048576"), which is what the card's tests pick by.
        internal ContextMenu BuildDepthMenu()
            => ChoiceCard("storagedepth", DepthChoices.Select(d => new KillerFamily.Controls.CardTile(
                "",
                d == 0 ? MainWindow.LocStatic("Str_Storage_DepthAll")
                       : MainWindow.LocStatic("Str_Storage_Depth") + " " + d.ToString(CultureInfo.InvariantCulture),
                null, () => SetDepth(d))
                { Id = d.ToString(CultureInfo.InvariantCulture), Checked = _depthLimit == d }));

        internal ContextMenu BuildMinSizeMenu()
            => ChoiceCard("storageminsize", MinSizeChoices.Select(m => new KillerFamily.Controls.CardTile(
                "",
                m == 0 ? MainWindow.LocStatic("Str_Storage_MinAll") : FormatSize(m),
                null, () => SetMinSize(m))
                { Id = m.ToString(CultureInfo.InvariantCulture), Checked = _minSize == m }));

        private static ContextMenu ChoiceCard(string tag, IEnumerable<KillerFamily.Controls.CardTile> tiles)
        {
            var card = Controls.CardMenus.TileCard();
            card.Tag = tag;
            Controls.CardMenus.WatchKeyboardStart(card);
            card.Items.Add(Controls.CardMenus.Tiles(card, tiles.ToArray()));
            return card;
        }

        private void SetDepth(int depth)
        {
            _depthLimit = depth;
            Services.ThemeManager.SetSetting("StorageDepth", depth.ToString(CultureInfo.InvariantCulture));
            SyncViewButtons();
            _map.InvalidateMap();
            _map.InvalidateOverlay();
        }

        private void SetMinSize(long min)
        {
            _minSize = min;
            Services.ThemeManager.SetSetting("StorageMinSize", min.ToString(CultureInfo.InvariantCulture));
            SyncViewButtons();
            _map.InvalidateMap();
            _map.InvalidateOverlay();
        }

        /// <summary>One half of the color-mode pair. A Border, not a Button, for the same
        /// reason the perfmon width toggle is: a Button with a transparent background keeps
        /// WPF's default template and its system-blue hover. Tag="on" marks the active mode,
        /// the family's own selected-toggle convention.</summary>
        private Border MakeColorToggle(FrameworkElement icon, string tipKey, bool byFolder)
        {
            var b = new Border
            {
                Width = 26, Height = 24, Margin = new Thickness(0, 0, 4, 0),
                Cursor = Cursors.Hand, Background = Brushes.Transparent,
                CornerRadius = new CornerRadius(KillerShell.Services.ThemeManager.Radius("SmallCornerRadius", 3)),
                Child = icon,
            };
            b.SetResourceReference(ToolTipProperty, tipKey);
            b.MouseEnter += (_, _) => { if (b.Tag as string != "on") icon.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush"); };
            b.MouseLeave += (_, _) => { if (b.Tag as string != "on") icon.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush"); };
            b.MouseLeftButtonUp += (_, e) => { e.Handled = true; SetColorMode(byFolder); };
            return b;
        }

        /// <summary>Repaints all four view controls from live state - captions for the two
        /// cycling buttons, lit/unlit for the color pair.</summary>
        private void SyncViewButtons()
        {
            // A filter at its default reads as a bare glyph; an ACTIVE one lights and shows its
            // value, so the toolbar can never quietly be hiding half the map.
            SyncFilter(_depthBtn, _depthBadge, _depthLimit != 0,
                       _depthLimit.ToString(CultureInfo.InvariantCulture));
            SyncFilter(_minSizeBtn, _minBadge, _minSize != 0, ShortSize(_minSize));

            SyncToggle(_colorTypeBtn, !_colorByFolder);
            SyncToggle(_colorFolderBtn, _colorByFolder);
            _categoryLegend.Visibility = _colorByFolder ? Visibility.Collapsed : Visibility.Visible;
        }

        private static void SyncFilter(Border b, TextBlock badge, bool active, string value)
        {
            b.Tag = active ? "on" : null;
            badge.Visibility = active ? Visibility.Visible : Visibility.Collapsed;
            badge.Text = value;

            if (active) b.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
            else b.Background = Brushes.Transparent;

            string fg = active ? "SelectionFg" : "TextBrush";
            badge.SetResourceReference(TextBlock.ForegroundProperty, fg);
            if (b.Child is StackPanel sp && sp.Children.Count > 0 && sp.Children[0] is TextBlock glyph)
                glyph.SetResourceReference(TextBlock.ForegroundProperty, fg);
        }

        private static void SyncToggle(Border b, bool on)
        {
            b.Tag = on ? "on" : null;
            if (on) b.SetResourceReference(Border.BackgroundProperty, "SelectionBg");
            else b.Background = Brushes.Transparent;
            // A glyph has this color itself, and a drawn icon takes it from here.
            ((FrameworkElement)b.Child).SetResourceReference(TextBlock.ForegroundProperty, on ? "SelectionFg" : "TextBrush");
        }

        /// <summary>Badge-sized size label - "10M" rather than "10.0 MB", because it rides a
        /// 26px button beside a glyph.</summary>
        private static string ShortSize(long bytes)
            => Services.StorageAnalysisLogic.ShortSize(bytes);

        /// <summary>Torn down when the tab closes (StorageTabs.cs) and on window close.</summary>
        internal void Shutdown()
        {
            _accessibilityClosed = true;
            StorageAutomationChanged();
            CancelScan();
            _scan = null;
            _progressTimer.Stop();
            // A path pinned to the status bar just before the tab closed would otherwise come
            // back five seconds later and write this closed tab's summary over the window status.
            if (_pinnedPathTimer != null)
            {
                _pinnedPathTimer.Stop();
                _pinnedPathTimer.Tick -= PinnedPathExpired;
                _pinnedPathTimer = null;
            }
            Services.ThemeManager.ThemeChanged -= OnThemeChanged;
        }

        // ═══════════════════════════════════════════════════════════
        //  SCAN - parallel directory walk
        // ═══════════════════════════════════════════════════════════
        /// <summary>Point the tab at a folder and scan it now. The "Analyze storage" entry
        /// point from the listing, the tree and the saved places (StorageTabs.cs).</summary>
        internal void ScanFolder(string folder)
        {
            if (_scanning) CancelScan();
            _targetBox.Text = folder;
            StartScan();
        }

        private void StartScan()
        {
            string target = _targetBox.Text.Trim();
            if (target.Length == 0 || !Directory.Exists(target))
            {
                ReportStatus?.Invoke(MainWindow.LocStatic("Str_Storage_BadTarget"));
                return;
            }

            _rootPath = target.TrimEnd('\\');
            if (_rootPath.EndsWith(":", StringComparison.Ordinal)) _rootPath += "\\";   // drive root stays rooted

            var scan = new ScanState(_rootPath);
            _scan = scan;
            _root = scan.Root;
            _zoomRoot = _root;
            _hover = null; _selected = null;
            _scanning = true;
            StorageAutomationChanged();

            _scanBtn.SetResourceReference(ContentControl.ContentProperty, "Str_Storage_Stop");
            _progressTimer.Start();
            RebuildBreadcrumb();
            _map.InvalidateMap();
            _map.InvalidateOverlay();
            UpdateFooterRight();

            if (_canUseMft(scan.Path))
            {
                var mft = new Thread(() => MftScanWorker(scan))
                {
                    IsBackground = true,
                    Name = "StorageMftScan"
                };
                mft.Start();
                return;
            }

            StartDirectoryWorkers(scan);
        }

        private void StartDirectoryWorkers(ScanState scan)
        {
            int workers = Math.Max(2, Environment.ProcessorCount);
            scan.WorkersRemaining = workers;
            for (int i = 0; i < workers; i++)
            {
                var t = new Thread(() => ScanWorker(scan)) { IsBackground = true, Name = "StorageScan" };
                t.Start();
            }
        }

        /// <summary>Off until the MFT path can count hard links. Its enumeration gives each file
        /// one parent, so a file whose other name lives in another folder (most Windows components
        /// in Program Files are second names of WinSxS files) is missing from the folder being
        /// scanned: on a clean Windows 11, Program Files read 1 GB short of the directory walk. It
        /// also opens every file on the volume, which made a single-folder scan slower than the
        /// walk. Before file sizes were looked up correctly this path always fell back to the walk,
        /// so the walk is what scans have been showing.</summary>
        private static bool CanUseMftFastPath(string target) => false;

        private static Services.StorageMftReadResult? ReadMft(string target, CancellationToken token)
            => Services.StorageMftReader.TryRead(target, token, out var scan) ? scan : null;

        /// <summary>The fast route is deliberately fail-open. It builds into a private tree and
        /// publishes nothing until the complete MFT graph is valid; an unsupported driver,
        /// inaccessible record, or malformed response simply starts the normal walker.</summary>
        private void MftScanWorker(ScanState state)
        {
            var token = state.Token;
            var privateRoot = new FsNode { Name = state.Path, IsDir = true, Children = [] };
            if (TryScanMft(state, privateRoot, token))
            {
                if (!token.IsCancellationRequested) state.Root = privateRoot;
                FinishScan(state, aborted: token.IsCancellationRequested);
                return;
            }

            if (token.IsCancellationRequested)
            {
                FinishScan(state, aborted: true);
                return;
            }

            // Reset counters because a partially read MFT never becomes visible or contributes
            // to the fallback summary.
            state.Files = 0; state.Directories = 0; state.Bytes = 0; state.Skipped = 0;
            StartDirectoryWorkers(state);
        }

        private bool TryScanMft(ScanState state, FsNode rootNode, CancellationToken token)
        {
            try
            {
                var result = _readMft(state.Path, token);
                if (!result.HasValue) return false;
                var scan = result.Value;

                var byParent = new Dictionary<ulong, List<Services.StorageMftEntry>>();
                foreach (var entry in scan.Entries.Values)
                {
                    if (!byParent.TryGetValue(entry.ParentId, out var list))
                        byParent[entry.ParentId] = list = [];
                    list.Add(entry);
                }

                var pending = new Queue<(ulong Id, FsNode Node)>();
                pending.Enqueue((scan.TargetId, rootNode));
                int candidateFiles = 0;
                while (pending.Count > 0)
                {
                    token.ThrowIfCancellationRequested();
                    var (id, node) = pending.Dequeue();
                    if (!byParent.TryGetValue(id, out var children)) continue;
                    foreach (var entry in children)
                    {
                        if (entry.Id == scan.TargetId || entry.IsReparsePoint || entry.Name is "." or "..") continue;
                        if (entry.IsDirectory)
                        {
                            var child = new FsNode { Name = entry.Name, IsDir = true, Parent = node, Children = [] };
                            node.Children!.Add(child);
                            Interlocked.Increment(ref state.Directories);
                            pending.Enqueue((entry.Id, child));
                        }
                        else
                        {
                            candidateFiles++;
                            long size = entry.Size;
                            if (size < 0) { Interlocked.Increment(ref state.Skipped); continue; }
                            node.Children!.Add(new FsNode { Name = entry.Name, Size = size, Parent = node });
                            Interlocked.Increment(ref state.Files);
                            Interlocked.Add(ref state.Bytes, size);
                        }
                    }
                }
                // A volume with files but no openable file IDs means this driver accepted the
                // enumeration call without supporting the lookup half of the contract. An empty
                // map would be a lie, so hand the target to the directory walker instead.
                if (candidateFiles > 0 && Interlocked.Read(ref state.Files) == 0) return false;
                return true;
            }
            catch (OperationCanceledException) { return true; }
            catch { return false; }
        }

        private void CancelScan()
        {
            if (_scanning) _scan?.Cancel();
            // The last worker finishes after every directory read has left the tree.
        }

        private void ScanWorker(ScanState scan)
        {
            var token = scan.Token;
            try
            {
                while (!token.IsCancellationRequested)
                {
                    if (!scan.Queue.TryDequeue(out var item))
                    {
                        if (Volatile.Read(ref scan.Pending) == 0) return;
                        Thread.Sleep(1);
                        continue;
                    }

                    ScanDirectory(scan, item.Path, item.Node, token);
                    Interlocked.Decrement(ref scan.Pending);
                }
            }
            finally
            {
                // Cancellation must also wait for readers still changing this scan's tree.
                if (Interlocked.Decrement(ref scan.WorkersRemaining) == 0)
                    FinishScan(scan, aborted: token.IsCancellationRequested);
            }
        }

        private void ScanDirectory(ScanState scan, string path, FsNode node, CancellationToken token)
        {
            Services.StorageDirectoryReadResult result = _readDirectory(path, token);
            if (result.Skipped) { Interlocked.Increment(ref scan.Skipped); return; }
            var children = node.Children!;
            foreach (Services.StorageDirectoryEntry entry in result.Entries)
            {
                if (token.IsCancellationRequested) return;
                if (entry.IsDirectory)
                {
                    var child = new FsNode { Name = entry.Name, IsDir = true, Parent = node, Children = [] };
                    lock (children) children.Add(child);
                    Interlocked.Increment(ref scan.Directories);
                    Interlocked.Increment(ref scan.Pending);
                    scan.Queue.Enqueue((path + "\\" + entry.Name, child));
                }
                else
                {
                    var child = new FsNode { Name = entry.Name, Size = entry.Size, Parent = node };
                    lock (children) children.Add(child);
                    Interlocked.Increment(ref scan.Files);
                    Interlocked.Add(ref scan.Bytes, entry.Size);
                }
            }
        }

        private void FinishScan(ScanState scan, bool aborted)
        {
            // Aggregate + sort on the worker, so a million-node tree never stalls the UI.
            Aggregate(scan.Root);
            scan.Complete();
            if (Dispatcher.HasShutdownStarted) return;

            Dispatcher.BeginInvoke((Action)(() =>
            {
                if (!ReferenceEquals(_scan, scan)) return;

                _scanning = false;
                _root = scan.Root;
                _zoomRoot = scan.Root;
                _progressTimer.Stop();
                _scanBtn.SetResourceReference(ContentControl.ContentProperty, "Str_Storage_Scan");
                ReportStatus?.Invoke(aborted
                    ? MainWindow.LocStatic("Str_Storage_Stopped") + "  -  " + ProgressSummary()
                    : ProgressSummary());
                RebuildBreadcrumb();
                UpdateFooterRight();
                UpdateFooterLeft();
                _map.InvalidateMap();
                _map.InvalidateOverlay();
                StorageAutomationChanged();
            }));
        }

        private static long Aggregate(FsNode n)
            => Services.StorageAnalysisLogic.Aggregate(
                n, node => node.Children, node => node.Size, (node, size) => node.Size = size);

        private void UpdateProgressText() => ReportStatus?.Invoke(ProgressSummary());

        private string ProgressSummary()
        {
            var scan = _scan;
            long dirs = scan == null ? 0 : Interlocked.Read(ref scan.Directories);
            long files = scan == null ? 0 : Interlocked.Read(ref scan.Files);
            long bytes = scan == null ? 0 : Interlocked.Read(ref scan.Bytes);
            long skipped = scan == null ? 0 : Interlocked.Read(ref scan.Skipped);
            return Services.StorageAnalysisLogic.ScanSummary(dirs, files, FormatSize(bytes), skipped, MainWindow.LocStatic);
        }

        // ═══════════════════════════════════════════════════════════
        //  TREEMAP - layout + paint
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// The drawing surface. Split from the control so the map (heavy, redrawn on data or
        /// zoom changes) and the hover/selection rings (light, redrawn on every mouse move)
        /// each invalidate on their own - a full 200k-rect repaint per mouse move would not
        /// keep up.
        /// </summary>
        private sealed partial class TreemapSurface : Grid
        {
            private readonly StorageAnalyzerControl _owner;
            private readonly MapLayer _mapLayer;
            private readonly OverlayLayer _overlayLayer;

            internal TreemapSurface(StorageAnalyzerControl owner)
            {
                _owner = owner;
                Focusable = true;
                FocusVisualStyle = null;
                ClipToBounds = true;
                Background = Brushes.Transparent;   // hit-testable everywhere, including pruned areas
                _mapLayer = new MapLayer(owner);
                _overlayLayer = new OverlayLayer(owner) { IsHitTestVisible = false };
                Children.Add(_mapLayer);
                // The map well is its own opaque surface, so the root grain sits underneath it
                // and disappears. Repaint grain here: it gives the empty pre-scan canvas the
                // same texture as the rest of the tab and gently unifies the colored blocks once
                // a map exists. The selection/hover overlay stays above it and remains crisp.
                Children.Add(ToolTabChrome.Grain());
                Children.Add(_overlayLayer);
            }

            // Its own name, NOT a `new` hiding of UIElement.InvalidateVisual - hiding invites a
            // base-typed call silently invalidating the wrong element.
            internal void InvalidateMap() => _mapLayer.InvalidateVisual();
            internal void InvalidateOverlay() => _overlayLayer.InvalidateVisual();

            private sealed class MapLayer : FrameworkElement
            {
                private readonly StorageAnalyzerControl _o;
                // Cached as a bitmap: a hover or selection repaints the overlay above, and without the
                // cache every such repaint made the render thread rasterize the map's 200k+ rectangles
                // under it again, which showed as a long lag on a click. The cache
                // is rebuilt only when the map itself is invalidated (a zoom, a filter, a resize).
                // A cache is drawn at the element's own resolution, and the display scale is a transform
                // above it, so at 110% or 125% a 1x cache would be stretched soft. It renders at the
                // monitor's scale instead, and follows the window to a monitor with another scale.
                private readonly BitmapCache _cache = new() { SnapsToDevicePixels = true };

                internal MapLayer(StorageAnalyzerControl o)
                {
                    _o = o;
                    CacheMode = _cache;
                    Loaded += (_, _) => MatchScale(VisualTreeHelper.GetDpi(this).DpiScaleX);
                }

                protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
                {
                    base.OnDpiChanged(oldDpi, newDpi);
                    MatchScale(newDpi.DpiScaleX);
                }

                private void MatchScale(double scale)
                {
                    if (scale > 0 && _cache.RenderAtScale != scale) _cache.RenderAtScale = scale;
                }
                protected override void OnRender(DrawingContext dc) => _o.RenderMap(dc, RenderSize);
            }

            private sealed class OverlayLayer : FrameworkElement
            {
                private readonly StorageAnalyzerControl _o;
                internal OverlayLayer(StorageAnalyzerControl o) => _o = o;
                protected override void OnRender(DrawingContext dc) => _o.RenderOverlay(dc);
            }
        }

        private Pen? _penCache;
        private readonly Dictionary<string, SolidColorBrush> _brushCache = [];

        private Pen BorderPen()
        {
            if (_penCache == null)
            {
                var p = new Pen(new SolidColorBrush(Color.FromArgb(110, 0, 0, 0)), 1);
                p.Freeze();
                _penCache = p;
            }
            return _penCache;
        }

        private SolidColorBrush CachedBrush(string key, Color c)
        {
            if (_brushCache.TryGetValue(key, out var b)) return b;
            b = new SolidColorBrush(c);
            b.Freeze();
            _brushCache[key] = b;
            return b;
        }

        private void RenderMap(DrawingContext dc, Size size)
        {
            // Never walk the tree while workers are still adding to it - the child lists are
            // only locked on the WRITE side, so a mid-scan enumeration here would race them.
            // _scanning flips on the UI thread only, after aggregation is fully done.
            if (_scanning) return;
            if (_zoomRoot == null || _zoomRoot.Size <= 0 || size.Width < 4 || size.Height < 4) return;

            _gen++;
            var rect = new Rect(0, 0, size.Width, size.Height);
            _zoomRoot.Rect = rect;
            _zoomRoot.Gen = _gen;
            LayoutAndDraw(dc, _zoomRoot, rect, 1);
        }

        /// <summary>
        /// Lays out and paints one folder's children, recursing into subfolders. Both view
        /// filters apply HERE rather than to the tree, so neither ever loses bytes: a
        /// depth-capped folder is drawn as one solid rect carrying its whole subtree, and a
        /// child under the min-size threshold stays inside its parent's rectangle, just not
        /// outlined on its own.
        /// </summary>
        private void LayoutAndDraw(DrawingContext dc, FsNode dir, Rect rect, int depth)
        {
            if (dir.Children == null || dir.Children.Count == 0 || dir.Size <= 0) return;
            if (rect.Width < 3 || rect.Height < 3) return;

            // Children are sorted largest-first, so the first one under the threshold means
            // every one after it is too - the filtered view is a PREFIX of the list, and the
            // squarify pass gets the sublist rather than a copy with holes in it.
            var children = dir.Children;
            if (_minSize > 0)
            {
                int keep = 0;
                while (keep < children.Count && children[keep].Size >= _minSize) keep++;
                if (keep == 0) return;                       // nothing here is big enough to draw
                if (keep < children.Count) children = children.GetRange(0, keep);
            }

            // Squarify against the PARENT's full size, not the kept children's sum: the kept
            // rectangles then keep their true proportion of the parent, and what is filtered
            // out simply leaves the parent's own fill showing. Scaling to the subset instead
            // would inflate every survivor and misrepresent the disk.
            Squarify(children, dir.Size, rect);

            foreach (var child in children)
            {
                var r = child.Rect;
                if (r.Width < 1 || r.Height < 1 || child.Gen != _gen) continue;

                bool atDepthCap = _depthLimit > 0 && depth >= _depthLimit;

                if (child.IsDir && !atDepthCap)
                {
                    // A folder paints its own summary color first, so files too small to draw leave
                    // color showing instead of a dark hole, then its children fill the whole rect, and
                    // its edge goes on LAST, over the color. The old near-clear fill, 1px inset and
                    // first-drawn outline stacked into dark strips at every nesting level, which read
                    // as gaps between the tiles.
                    dc.DrawRectangle(FolderSummaryBrush(child), null, r);
                    LayoutAndDraw(dc, child, r, depth + 1);
                    dc.DrawRectangle(null, BorderPen(), r);
                }
                else
                {
                    // At the cap a FOLDER paints as one block in its own summary color, so the
                    // flattened view still reads as "this folder is the big one".
                    var fill = child.IsDir ? FolderSummaryBrush(child) : FileBrush(child);
                    dc.DrawRectangle(fill, r.Width > 2 && r.Height > 2 ? BorderPen() : null, r);
                }
            }
        }

        /// <summary>
        /// Squarified treemap (Bruls, Huizing, van Wijk): children (already largest-first) are
        /// laid in greedy rows along the shorter side, each row accepted only while it improves
        /// the worst aspect ratio. Writes every child's Rect + Gen; children too small to see
        /// get a degenerate rect the render loop then prunes.
        /// </summary>
        private void Squarify(List<FsNode> children, long total, Rect rect)
        {
            Rect[] layout = Services.StorageAnalysisLogic.Squarify(
                [.. children.Select(child => child.Size)], total, rect);
            for (int index = 0; index < children.Count; index++)
            {
                children[index].Rect = layout[index];
                children[index].Gen = _gen;
            }
        }

        private void RenderOverlay(DrawingContext dc)
        {
            if (_selected != null && _selected.Gen == _gen && _selected.Rect.Width > 0)
            {
                var b = TryFindResource("PrimaryBrush") as Brush ?? Brushes.White;
                dc.DrawRectangle(null, new Pen(b, 2), _selected.Rect);
            }
            if (_hover != null && !ReferenceEquals(_hover, _selected) && _hover.Gen == _gen && _hover.Rect.Width > 0)
            {
                var b = TryFindResource("PrimaryBrush") as Brush ?? Brushes.White;
                dc.DrawRectangle(null, new Pen(b, 1), _hover.Rect);
            }
        }

        // ── Colors ───────────────────────────────────────────────
        /// <summary>A folder's own block: the whole tile when the depth cap stopped the recursion, and
        /// the backing under its children otherwise:
        /// its own top-branch hue in folder mode, and a neutral slate in type mode - there is
        /// no single "file type" for a whole subtree, and borrowing one would lie.</summary>
        private SolidColorBrush FolderSummaryBrush(FsNode dir)
        {
            if (_colorByFolder)
            {
                int idx = TopBranchIndex(dir);
                return CachedBrush("h" + idx, HsvToRgb((idx * 137.508) % 360.0, 0.55, 0.72));
            }
            return CachedBrush("dirsum", Color.FromRgb(0x8A, 0x8F, 0x98));
        }

        private SolidColorBrush FileBrush(FsNode file)
        {
            if (_colorByFolder)
            {
                // Hue per top-level branch of the SCAN root (stable while zooming), stepped by
                // the golden angle so neighbors differ.
                int idx = TopBranchIndex(file);
                return CachedBrush("h" + idx, HsvToRgb((idx * 137.508) % 360.0, 0.55, 0.72));
            }
            return CategoryBrush(file.Name);
        }

        private int TopBranchIndex(FsNode n)
        {
            var cur = n;
            while (cur.Parent != null && !ReferenceEquals(cur.Parent, _root)) cur = cur.Parent;
            if (cur.Parent == null || _root?.Children == null) return 0;
            int i = _root.Children.IndexOf(cur);
            return i < 0 ? 0 : i;
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            double c = v * s, m = v - c;
            double hp = h / 60.0, xx = c * (1 - Math.Abs(hp % 2 - 1));
            double r = 0, g = 0, b = 0;
            if (hp < 1) { r = c; g = xx; } else if (hp < 2) { r = xx; g = c; }
            else if (hp < 3) { g = c; b = xx; } else if (hp < 4) { g = xx; b = c; }
            else if (hp < 5) { r = xx; b = c; } else { r = c; b = xx; }
            return Color.FromRgb((byte)((r + m) * 255), (byte)((g + m) * 255), (byte)((b + m) * 255));
        }

        private SolidColorBrush CategoryBrush(string fileName)
        {
            string key = Services.StorageAnalysisLogic.CategoryFor(fileName);
            return CachedBrush(key, CategoryColor(key));
        }

        private static Color CategoryColor(string key)
            => Services.StorageAnalysisLogic.CategoryColor(key);

        private static Border BuildCategoryLegend()
        {
            var row = new WrapPanel { Margin = new Thickness(7, 4, 7, 4) };
            foreach (var item in new[] { ("img", ".jpg"), ("vid", ".mp4"), ("aud", ".mp3"),
                         ("doc", ".pdf"), ("arc", ".zip"), ("code", ".cs"),
                         ("sys", ".exe"), ("data", ".db"), ("pkg", ".pak"),
                         ("font", ".ttf"), ("cfg", ".ini"), ("oth", "...") })
            {
                var entry = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 10, 0) };
                entry.Children.Add(new Border { Width = 9, Height = 9, Margin = new Thickness(0, 3, 4, 0), Background = new SolidColorBrush(CategoryColor(item.Item1)) });
                var label = new TextBlock { Text = item.Item2, FontSize = 10 };
                label.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                entry.Children.Add(label);
                row.Children.Add(entry);
            }
            var legend = new Border
            {
                Child = row, HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Bottom, Margin = new Thickness(7),
                IsHitTestVisible = false, Opacity = 0.92
            };
            legend.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            legend.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            legend.BorderThickness = new Thickness(1);
            legend.SetResourceReference(Border.CornerRadiusProperty, "ControlCornerRadius");
            return legend;
        }

        // ═══════════════════════════════════════════════════════════
        //  INTERACTION
        // ═══════════════════════════════════════════════════════════
        /// <summary>Deepest FILE at a point, or the deepest laid-out node when the point only
        /// hits pruned children - descending by rectangle from the zoom root, O(depth).</summary>
        private FsNode? NodeAt(Point p)
        {
            if (_scanning) return null;   // same tree-walk-during-scan race RenderMap avoids
            var cur = _zoomRoot;
            if (cur == null || cur.Gen != _gen || !cur.Rect.Contains(p)) return null;
            int depth = 1;
            while (cur.Children != null)
            {
                // Stop where the PAINT stopped: past the depth cap a folder is one solid block,
                // so hit-testing deeper would report a child the user cannot see. Gen already
                // guards the min-size filter - a filtered child never got a rect this pass.
                if (_depthLimit > 0 && depth > _depthLimit) break;

                FsNode? next = null;
                foreach (var c in cur.Children)
                    if (c.Gen == _gen && c.Rect.Width > 0 && c.Rect.Contains(p)) { next = c; break; }
                if (next == null) break;
                cur = next;
                depth++;
            }
            return ReferenceEquals(cur, _zoomRoot) ? null : cur;
        }

        private void Map_MouseMove(object sender, MouseEventArgs e)
        {
            var n = NodeAt(e.GetPosition(_map));
            if (ReferenceEquals(n, _hover)) return;
            _hover = n;
            UpdateFooterLeft();
            _map.InvalidateOverlay();
        }

        private void Map_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            var n = NodeAt(e.GetPosition(_map));
            if (e.ClickCount == 2)
            {
                // Double-click zooms: into the clicked node's FOLDER (or the folder itself).
                var dir = n == null ? null : n.IsDir ? n : n.Parent;
                if (dir != null && !ReferenceEquals(dir, _zoomRoot)) ZoomTo(dir);
                return;
            }
            SelectNode(n);
        }

        // How long a clicked path stays in the window's status bar before the scan summary
        // takes it back. Long enough to read a long path, short enough not to look stuck.
        private static readonly TimeSpan PinnedPathHold = TimeSpan.FromSeconds(5);
        private DispatcherTimer? _pinnedPathTimer;

        /// <summary>
        /// Put the clicked node's full path in the WINDOW status bar for a few seconds.
        /// The pane footer already shows it, but that follows the CURSOR - so the moment you
        /// move the mouse to read a long path it has already changed to whatever you passed
        /// over. Clicking pins it somewhere that does not move.
        /// The window status line trims from the FRONT (ElideFooterStatus), so a path too long
        /// for the bar keeps its file name rather than losing it.
        /// </summary>
        private void PinSelectionToWindowStatus(FsNode? n)
        {
            _pinnedPathTimer?.Stop();

            // Nothing clicked - a click on empty map space deselects, and pinning the last
            // path there would report something that is no longer selected.
            if (n == null) { ReportStatus?.Invoke(ProgressSummary()); return; }

            ReportStatus?.Invoke(FullPath(n));

            // Not restarted from scratch each click: one timer, stopped and re-started, so
            // clicking five squares in a row does not leave five pending reverts racing.
            _pinnedPathTimer ??= new DispatcherTimer();
            _pinnedPathTimer.Interval = PinnedPathHold;
            _pinnedPathTimer.Tick -= PinnedPathExpired;
            _pinnedPathTimer.Tick += PinnedPathExpired;
            _pinnedPathTimer.Start();
        }

        private void PinnedPathExpired(object? sender, EventArgs e)
        {
            _pinnedPathTimer?.Stop();
            if (_accessibilityClosed) return;   // shut down: the tab is gone
            // Back to whatever the tab would otherwise be saying - the scan summary, or the
            // progress line if a scan is running.
            ReportStatus?.Invoke(ProgressSummary());
        }

        private void ZoomTo(FsNode dir)
        {
            var previousRoot = _zoomRoot;
            _zoomRoot = dir;
            _hover = null;
            if (_selected != null && !ContainsNode(dir, _selected)) SelectNode(dir);
            RebuildBreadcrumb();
            _map.InvalidateMap();
            _map.InvalidateOverlay();
            StorageAutomationViewChanged(previousRoot);
        }

        private void RebuildBreadcrumb()
        {
            _breadcrumb.Children.Clear();
            if (_root == null || _zoomRoot == null)
            {
                _breadcrumb.Visibility = Visibility.Collapsed;
                _bar.SetResourceReference(MarginProperty, "StorageBarMargin");
                return;
            }
            _breadcrumb.Visibility = Visibility.Visible;
            // The breadcrumb row is the gap under the bar, so the bar keeps no bottom margin of its own.
            var inset = TryFindResource("StorageBarMargin") is Thickness t ? t : new Thickness(4);
            _bar.Margin = new Thickness(inset.Left, inset.Top, inset.Right, 0);

            var chain = new List<FsNode>();
            for (var cur = _zoomRoot; cur != null; cur = cur.Parent) chain.Insert(0, cur);

            for (int i = 0; i < chain.Count; i++)
            {
                var node = chain[i];
                bool last = i == chain.Count - 1;
                var tb = new TextBlock
                {
                    Text = node.Name,
                    FontSize = 11.5,
                    Cursor = last ? Cursors.Arrow : Cursors.Hand,
                    VerticalAlignment = VerticalAlignment.Center,
                };
                tb.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                // The crumb you are AT is accent (it is the title); the ones you can go back to
                // rest on plain text and go accent on hover - the family hover language.
                tb.SetResourceReference(TextBlock.ForegroundProperty, last ? "PrimaryBrush" : "TextBrush");
                if (!last)
                {
                    var captured = node;
                    tb.MouseEnter += (_, _) => tb.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
                    tb.MouseLeave += (_, _) => tb.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                    tb.MouseLeftButtonUp += (_, _) => ZoomTo(captured);
                }
                _breadcrumb.Children.Add(tb);

                if (!last)
                {
                    var sep = new TextBlock { Text = "  \\  ", FontSize = 11.5, VerticalAlignment = VerticalAlignment.Center };
                    sep.SetResourceReference(TextBlock.FontFamilyProperty, "MonoFont");
                    sep.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                    _breadcrumb.Children.Add(sep);
                }
            }
        }

        // ── Context menu ─────────────────────────────────────────
        internal Action<string>? OpenFolderInNewTab;   // wired by StorageTabs.cs

        private void Map_RightClick(MouseButtonEventArgs e)
        {
            var n = NodeAt(e.GetPosition(_map));
            if (n != null) SelectNode(n);
            ShowMapMenu(n, keyboard: false);
        }

        private ContextMenu MapMenu(FsNode? n)
        {
            var menu = KillerShell.Controls.CardMenus.TileCard();
            string? path = n == null ? null : FullPath(n);

            if (n != null)
            {
                // The card names the item with its icon and size; the full path is the dim line,
                // and Delete (to the Recycle Bin) sits at the header's right end.
                var source = Services.IconCache.For(path!, 32, isDirectory: n.IsDir);
                var icon = source == null ? null : new Controls.PixelImage { Source = source, Width = 32, Height = 32 };
                var header = KillerShell.Controls.CardMenus.Header(icon, n.Name + "  " + FormatSize(n.Size), path!);
                System.Windows.Automation.AutomationProperties.SetName(header, n.Name);
                menu.Items.Add(KillerShell.Controls.CardMenus.HeaderSlot(menu, header,
                    KillerShell.Controls.CardMenus.Loc("Str_Storage_Delete"), "Del", () => RecycleNode(n, path!), MayRecycle(n)));
            }
            else KillerShell.Controls.CardMenus.WatchKeyboardStart(menu);

            // E710 a new tab, as in the folder tree, E838 the family's "show me where this lives" folder, E8C8 Copy. The two
            // color modes are on/off tiles, so the current one shows at a glance; C flips between
            // them, so both carry it. Tiles for an item stay in place, dimmed, on empty space.
            menu.Items.Add(KillerShell.Controls.CardMenus.Tiles(menu,
            [
                KillerShell.Controls.CardMenus.Tile("opentab", 0xE710, "Str_Storage_OpenInTab", "Str_Card_OpenFolder", "Shift+Enter",
                    () => { if (n != null) OpenNodeInTab(n); }, n != null),
                KillerShell.Controls.CardMenus.Tile("explorer", 0xE838, "Str_Storage_RevealExplorer", null, "Ctrl+F6",
                    () => { if (n != null) RevealNode(n); }, n != null),
                KillerShell.Controls.CardMenus.Tile("copypath", 0xE8C8, "Str_Storage_CopyPath", null, "Ctrl+Shift+C",
                    () => { if (n != null) CopyNodePath(n); }, n != null),
                KillerShell.Controls.CardMenus.Tile("bytype", 0xE8FD, "Str_Storage_ColorByType", null, "C",
                    () => SetColorMode(byFolder: false), on: !_colorByFolder) with { Drawing = KillerFamily.Controls.IconDrawing.MapBlocks },
                KillerShell.Controls.CardMenus.Tile("byfolder", 0xE8B7, "Str_Storage_ColorByFolder", null, "C",
                    () => SetColorMode(byFolder: true), on: _colorByFolder),
                KillerShell.Controls.CardMenus.Tile("rescan", 0xE72C, "Str_Storage_Rescan", null, "F5",
                    () => { if (!_scanning) StartScan(); }, _root != null),
            ]));

            return menu;
        }

        private void ShowMapMenu(FsNode? n, bool keyboard)
        {
            var menu = MapMenu(n);
            menu.PlacementTarget = _map;
            menu.Placement = keyboard
                ? System.Windows.Controls.Primitives.PlacementMode.Bottom
                : System.Windows.Controls.Primitives.PlacementMode.MousePoint;
            if (keyboard)
                menu.PlacementRectangle = n != null && n.Gen == _gen && n.Rect.Width > 0
                    ? n.Rect : new Rect(_map.RenderSize);
            if (keyboard) menu.Closed += (_, _) => Focus();
            menu.IsOpen = true;
        }

        private void OpenNodeInTab(FsNode n)
        {
            string path = FullPath(n);
            OpenFolderInNewTab?.Invoke(n.IsDir ? path : (Path.GetDirectoryName(path) ?? path));
        }

        private void RevealNode(FsNode n)
        {
            string path = FullPath(n);
            try
            {
                if (n.IsDir) System.Diagnostics.Process.Start(KillerShell.Services.SystemTools.Explorer, "\"" + path + "\"");
                else System.Diagnostics.Process.Start(KillerShell.Services.SystemTools.Explorer, "/select,\"" + path + "\"");
            }
            catch { /* explorer refusing to start is not this tab's problem to explain */ }
        }

        private void CopyNodePath(FsNode n)
        {
            try { Clipboard.SetText(FullPath(n)); } catch { }
        }

        private void SetColorMode(bool byFolder)
        {
            if (_colorByFolder == byFolder) return;
            _colorByFolder = byFolder;
            Services.ThemeManager.SetSetting("StorageColorMode", byFolder ? "folder" : "cat");
            SyncViewButtons();   // the toolbar pair mirrors this, whichever surface set it
            _map.InvalidateMap();
        }

        // ── Recycle-bin delete (the ONLY destructive action, v1) ─
        /// <summary>
        /// Anything inside the scan, never the scanned folder itself. Keyboard navigation can
        /// select the scan root (Left from a top-level item), and one Delete would then have
        /// sent the whole scanned folder to the Recycle Bin behind a single shell prompt.
        /// </summary>
        private static bool MayRecycle(FsNode n) => n.Parent != null;

        private void RecycleNode(FsNode n, string path)
        {
            if (!MayRecycle(n)) return;
            // FOF_ALLOWUNDO and NO FOF_NOCONFIRMATION: the shell's own recycle confirmation
            // stays on, and nothing here can permanently delete.
            var op = new SHFILEOPSTRUCT
            {
                wFunc = 3,                       // FO_DELETE
                pFrom = path + "\0\0",           // double-null-terminated list of one
                fFlags = 0x40,                   // FOF_ALLOWUNDO
            };
            var since = DateTime.UtcNow;
            int rc = SHFileOperationW(ref op);
            if (rc != 0 || op.fAnyOperationsAborted) return;
            MainWindow.Undoable.Push(Services.UndoKind.Delete, [Services.FileChange.Recycled(path, since)]);   // Shell/UndoFiles.cs

            // Peel the node out of the tree and roll its bytes out of every ancestor - no
            // rescan needed for the map to be truthful again.
            long delta = n.Size;
            if (n.Parent?.Children != null) n.Parent.Children.Remove(n);
            for (var cur = n.Parent; cur != null; cur = cur.Parent) cur.Size -= delta;

            // Deleting the zoom root (or something above it) zooms back to the survivor chain.
            for (var cur = _zoomRoot; cur != null; cur = cur.Parent)
                if (ReferenceEquals(cur, n)) { _zoomRoot = n.Parent ?? _root; RebuildBreadcrumb(); break; }

            if (ReferenceEquals(_selected, n)) _selected = null;
            if (ReferenceEquals(_hover, n)) _hover = null;
            UpdateFooterLeft();
            UpdateFooterRight();
            _map.InvalidateMap();
            _map.InvalidateOverlay();
        }

        // ── Footer ───────────────────────────────────────────────
        private static string FullPath(FsNode n)
        {
            var parts = new List<string>();
            for (var cur = n; cur != null; cur = cur.Parent) parts.Insert(0, cur.Name);
            return JoinScanPath(parts);
        }

        /// <summary>
        /// The root's Name IS the root path, so joining from it rebuilds the absolute path. The
        /// root alone is returned as it is: trimming "C:\" to "C:" made a drive-relative path,
        /// which Windows resolves against the process's current folder on that drive.
        /// </summary>
        internal static string JoinScanPath(IReadOnlyList<string> parts)
        {
            if (parts.Count == 1) return parts[0];
            string joined = parts[0].TrimEnd('\\');
            for (int i = 1; i < parts.Count; i++) joined += "\\" + parts[i];
            return joined;
        }

        internal StorageReport? CreateReport()
        {
            if (_zoomRoot == null || _zoomRoot.Size <= 0) return null;

            StorageReportNode Copy(FsNode source)
            {
                var result = new StorageReportNode(source.Name, FullPath(source), source.Size, source.IsDir);
                if (source.Children != null)
                    foreach (var child in source.Children)
                        if (_minSize == 0 || child.Size >= _minSize)
                            result.Children.Add(Copy(child));
                return result;
            }

            return new StorageReport(
                _rootPath, FullPath(_zoomRoot), _zoomRoot.Size, _depthLimit, _minSize,
                _colorByFolder, Copy(_zoomRoot));
        }

        private void UpdateFooterLeft()
        {
            var n = _hover ?? _selected;
            if (n == null || _zoomRoot == null || _zoomRoot.Size <= 0)
            {
                _footerFull = "";
                _footerLeft.Text = "";
                return;
            }

            double pct = 100.0 * n.Size / _zoomRoot.Size;
            _footerFull = FullPath(n) + "  -  " + FormatSize(n.Size)
                + "  -  " + pct.ToString("0.0", CultureInfo.InvariantCulture) + "%";
            ElideFooterLeft();
        }

        // The untrimmed line. Kept whole so a resize can re-cut it from the original rather than
        // from an already-trimmed copy, which would eat more of it every time the window moved.
        private string _footerFull = "";
        private TextBlock? _footerMeasure;

        // Ellipsis from its codepoint - these sources stay 0 non-ASCII bytes.
        private static readonly string FooterEllipsis = ((char)0x2026).ToString();

        /// <summary>
        /// Trim the footer line from the FRONT, pinning its END to the right. The line is
        /// "path - size - percent", so a tail trim (TextTrimming.CharacterEllipsis, what this
        /// used to be) threw away the file name, the size AND the percentage and left nothing
        /// but the directories you already knew you were in. The tail is the whole point.
        /// Same binary search over measured widths as MainWindow's ElideFooterStatus.
        /// </summary>
        private void ElideFooterLeft()
        {
            if (_footerFull.Length == 0) { _footerLeft.Text = ""; return; }

            double avail = _footerLeft.ActualWidth;
            if (avail <= 0) { _footerLeft.Text = _footerFull; return; }   // pre-layout
            if (Measure(_footerFull) <= avail) { _footerLeft.Text = _footerFull; return; }

            // Longest SUFFIX that still fits behind a leading ellipsis.
            int lo = 0, hi = _footerFull.Length;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;   // drop `mid` characters off the front
                if (Measure(FooterEllipsis + _footerFull[mid..]) <= avail) hi = mid;
                else lo = mid + 1;
            }
            _footerLeft.Text = FooterEllipsis + _footerFull[Math.Min(lo, _footerFull.Length)..];

            double Measure(string s)
            {
                // Font properties are re-copied each call: both ride DynamicResources that a
                // theme or locale switch can change underneath us.
                _footerMeasure ??= new TextBlock();
                _footerMeasure.FontFamily  = _footerLeft.FontFamily;
                _footerMeasure.FontSize    = _footerLeft.FontSize;
                _footerMeasure.FontStyle   = _footerLeft.FontStyle;
                _footerMeasure.FontWeight  = _footerLeft.FontWeight;
                _footerMeasure.FontStretch = _footerLeft.FontStretch;
                TextOptions.SetTextFormattingMode(
                    _footerMeasure, TextOptions.GetTextFormattingMode(_footerLeft));
                _footerMeasure.Text = s;
                _footerMeasure.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return _footerMeasure.DesiredSize.Width;
            }
        }

        private void UpdateFooterRight()
        {
            try
            {
                string? root = Path.GetPathRoot(_rootPath.Length > 0 ? _rootPath : _targetBox.Text);
                if (string.IsNullOrEmpty(root)) { _footerRight.Text = ""; return; }
                var di = new DriveInfo(root!);
                _footerRight.Text = root + "  " + FormatSize(di.TotalSize) + " " + MainWindow.LocStatic("Str_Storage_Total")
                    + "  -  " + FormatSize(di.TotalFreeSpace) + " " + MainWindow.LocStatic("Str_Storage_Free");
            }
            catch { _footerRight.Text = ""; }
        }

        private static string FormatSize(long bytes)
            => Services.StorageAnalysisLogic.FormatSize(bytes);

        // ═══════════════════════════════════════════════════════════
        //  P/Invoke - recycle
        // ═══════════════════════════════════════════════════════════
        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct SHFILEOPSTRUCT
        {
            public IntPtr hwnd;
            public uint wFunc;
            [MarshalAs(UnmanagedType.LPWStr)] public string pFrom;
            [MarshalAs(UnmanagedType.LPWStr)] public string? pTo;
            public ushort fFlags;
            [MarshalAs(UnmanagedType.Bool)] public bool fAnyOperationsAborted;
            public IntPtr hNameMappings;
            [MarshalAs(UnmanagedType.LPWStr)] public string? lpszProgressTitle;
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHFileOperationW(ref SHFILEOPSTRUCT lpFileOp);
    }
}
