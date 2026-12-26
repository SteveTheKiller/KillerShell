using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Desktop
{
    /// <summary>The desktop on one screen: the wallpaper, and the icons in front of it. It stays behind every other window, also
    /// while it has the keyboard.</summary>
    internal sealed class DeskWindow : Window
    {
        internal static readonly DependencyProperty IconSizeProperty = DependencyProperty.Register("IconSize", typeof(int), typeof(DeskWindow), new PropertyMetadata(48));
        internal static readonly DependencyProperty CellWidthProperty = DependencyProperty.Register("CellWidth", typeof(double), typeof(DeskWindow), new PropertyMetadata(96.0));
        internal static readonly DependencyProperty CellHeightProperty = DependencyProperty.Register("CellHeight", typeof(double), typeof(DeskWindow), new PropertyMetadata(100.0));

        private const int WmEnable = 0x0A, WmSysColorChange = 0x15, WmSettingChange = 0x1A, WmWindowPosChanging = 0x46, WmDisplayChange = 0x7E, WmDpiChanged = 0x2E0;
        private const int ToolWindowStyle = 0x80, NoZOrder = 0x4, NoActivate = 0x10;
        private const double Gap = 8;
        private const string OwnDrag = "KillerShell.DesktopIcons";
        private static readonly IntPtr AtTheBack = new(1);
        private static readonly int TaskbarCreated = DesktopNative.RegisterWindowMessage("TaskbarCreated");

        private readonly Grid _layers = new() { FlowDirection = FlowDirection.LeftToRight };
        private readonly WallpaperView _paper = new();
        private readonly Border _room = new();
        private readonly ListBox _list = new();
        private readonly Rectangle _band = new() { Visibility = Visibility.Collapsed, Opacity = 0.22, StrokeThickness = 1, IsHitTestVisible = false };
        private readonly ObservableCollection<DeskIcon> _icons = [];
        private DesktopNative.Screen _screen;
        private IntPtr _handle;
        private bool _leaving;

        internal DeskWindow(DesktopNative.Screen screen)
        {
            _screen = screen;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/DeskStyles.xaml") });
            Title = "KillerShell";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            (Left, Top, Width, Height) = (screen.Bounds.Left, screen.Bounds.Top, screen.Bounds.Width, screen.Bounds.Height);
            Background = Brushes.Black;
            AllowDrop = true;

            _list.Style = (Style)Resources["DeskIcons"];
            _list.ItemsSource = _icons;
            _list.SetResourceReference(AutomationProperties.NameProperty, "Str_QA_Desktop");
            // The wallpaper and the band are never mirrored. The icons are, for a language that reads from the right.
            _list.SetBinding(FlowDirectionProperty, new Binding(nameof(FlowDirection)) { Source = this });
            _list.SelectionChanged += (_, e) =>
            {
                // One selection, whichever screens it is on.
                if (e.AddedItems.Count > 0 && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) Desks.Unpick(except: this);
            };
            _band.SetResourceReference(Shape.FillProperty, "AccentFillBrush");
            _band.SetResourceReference(Shape.StrokeProperty, "PrimaryBrush");
            _room.Child = _list;
            var above = new Canvas { IsHitTestVisible = false };
            above.Children.Add(_band);
            _layers.Children.Add(_paper);
            _layers.Children.Add(_room);
            _layers.Children.Add(above);
            Content = _layers;

            SourceInitialized += (_, _) =>
            {
                _handle = new WindowInteropHelper(this).Handle;
                DesktopNative.AddExtendedStyle(_handle, ToolWindowStyle);
                SetProp(_handle, "NonRudeHWND", new IntPtr(1));   // it fills the screen, and is no full-screen app the taskbars should hide for
                HwndSource.FromHwnd(_handle).AddHook(Hook);
                Place(_screen);
            };
            Closing += (_, e) => e.Cancel = !_leaving;   // Alt+F4 is for the windows in front of it

            PreviewMouseLeftButtonDown += Press;
            PreviewMouseMove += Pull;
            PreviewMouseLeftButtonUp += LetGo;
            _layers.LostMouseCapture += (_, _) => EndBand();
            PreviewMouseRightButtonDown += (_, e) =>
            {
                e.Handled = true;
                if (IconAt(e.OriginalSource) is not { } icon) { Desks.Unpick(); _list.Focus(); }
                else { if (!IsPicked(icon)) PickOnly(icon); Focus(icon); }
            };
            PreviewMouseRightButtonUp += (_, e) =>
            {
                e.Handled = true;
                DeskMenu.Open(this, IconAt(e.OriginalSource), SpotAt(e.GetPosition(_list)), keyboard: false);
            };
            PreviewKeyDown += OnKey;
            PreviewKeyUp += (_, e) =>
            {
                if (e.Key != Key.Apps) return;
                e.Handled = true;
                DeskMenu.Open(this, Current() is { } icon && IsPicked(icon) ? icon : null, null, keyboard: true);
            };
            PreviewDragEnter += (_, e) => Aim(e);
            PreviewDragOver += (_, e) => Aim(e);
            PreviewDragLeave += (_, e) => Wander(e);
            PreviewDrop += Land;
        }

        internal bool IsReady { get; private set; }
        internal string ScreenId => _screen.Id;
        internal bool IsMain => _screen.IsMain;
        internal DesktopNative.Rect Bounds => _screen.Bounds;

        private double CellWidth => (double)GetValue(CellWidthProperty);
        private double CellHeight => (double)GetValue(CellHeightProperty);

        /// <summary>The two desktops of a PC with two screens are in front of each other, which does no harm.</summary>
        internal bool IsInFrontOf(IntPtr window)
        {
            if (Desks.Windows.Any(desk => desk._handle == window)) return false;
            for (var next = GetWindow(_handle, 2); next != IntPtr.Zero; next = GetWindow(next, 2))   // GW_HWNDNEXT
                if (next == window) return true;
            return false;
        }

        internal void GoBack() => DesktopNative.SetWindowPos(_handle, AtTheBack, 0, 0, 0, 0, 0x13);   // neither moved, resized nor brought into use

        internal void Place(DesktopNative.Screen screen)
        {
            _screen = screen;
            if (_handle == IntPtr.Zero) return;
            var (at, work) = (screen.Bounds, screen.WorkArea);
            if (!DesktopNative.BoundsOf(_handle).Equals(at)) DesktopNative.SetWindowPos(_handle, AtTheBack, at.Left, at.Top, at.Width, at.Height, NoActivate);
            double scale = DesktopNative.ScaleOf(_handle);
            _room.Margin = new Thickness((work.Left - at.Left) / scale + Gap, (work.Top - at.Top) / scale + Gap, (at.Right - work.Right) / scale + Gap, (at.Bottom - work.Bottom) / scale + Gap);
        }

        internal void Leave()
        {
            _leaving = true;
            Close();
        }

        private static (double Width, double Height) Cell(int size) => (size + 48, size + 52);

        internal DeskArea Area(int size)
        {
            double scale = _handle == IntPtr.Zero ? 1 : DesktopNative.ScaleOf(_handle);
            var (width, height) = Cell(size);
            return new DeskArea(ScreenId, Math.Max(1, (int)((_screen.WorkArea.Width / scale - 2 * Gap) / width)), Math.Max(1, (int)((_screen.WorkArea.Height / scale - 2 * Gap) / height)));
        }

        private DeskSpot SpotAt(Point place)
        {
            var area = Area(Desks.IconSize);
            return new DeskSpot(ScreenId, Math.Max(0, Math.Min(area.Columns - 1, (int)(place.X / CellWidth))), Math.Max(0, Math.Min(area.Rows - 1, (int)(place.Y / CellHeight))));
        }

        // What it shows.

        internal void ShowIcons(IReadOnlyList<(DeskItem Item, DeskSpot Spot, CloudState Cloud)> icons, int size)
        {
            bool resized = (int)GetValue(IconSizeProperty) != size;
            var (width, height) = Cell(size);
            SetValue(IconSizeProperty, size);
            SetValue(CellWidthProperty, width);
            SetValue(CellHeightProperty, height);

            var there = _icons.ToDictionary(icon => icon.Key, StringComparer.OrdinalIgnoreCase);
            var wanted = new HashSet<string>(icons.Select(icon => icon.Item.Key), StringComparer.OrdinalIgnoreCase);
            bool hadKeyboard = _list.IsKeyboardFocusWithin;
            foreach (var gone in _icons.Where(icon => !wanted.Contains(icon.Key)).ToList()) _icons.Remove(gone);
            foreach (var (item, spot, cloud) in icons)
            {
                if (there.TryGetValue(item.Key, out var icon)) icon.Update(item);
                else _icons.Add(icon = new DeskIcon(item));
                (icon.Left, icon.Top, icon.Cloud) = (spot.Column * width, spot.Row * height, cloud);
                if (resized) icon.Redraw();
            }
            if (hadKeyboard && !_list.IsKeyboardFocusWithin) _list.Focus();   // the icon that had it is gone
        }

        internal void Redraw() { foreach (var icon in _icons) { icon.Reword(); icon.Redraw(); } }

        internal void RedrawBin() { foreach (var icon in _icons.Where(icon => icon.Item.Place == DeskPlace.RecycleBin)) icon.Redraw(); }

        private string _painted = "";
        private int _painting;

        /// <summary>Asks Windows for this screen's wallpaper, and reads the picture only when it is another one.</summary>
        // A picture on a share that is away, or one this account can't read, has no date to give.
        internal static DateTime Stamp(string picture)
        {
            if (picture.Length == 0) return default;
            try { return File.GetLastWriteTimeUtc(picture); }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return default; }
        }

        internal async void ShowWallpaper()
        {
            int turn = ++_painting;
            var screen = _screen;
            var (paper, stamp) = await Task.Run(() =>
            {
                var paper = Wallpaper.Of(screen.Id);
                return (paper, Stamp(paper.Picture));
            });
            var bounds = DesktopNative.Screens().Select(s => Pixels(s.Bounds)).ToList();
            var (here, all) = (Pixels(screen.Bounds), bounds.Aggregate(Pixels(screen.Bounds), Rect.Union));
            string now = string.Join("|", paper.Picture, stamp.Ticks, paper.Fit, paper.Background, here, all);
            if (turn != _painting || now == _painted) return;
            var picture = await Task.Run(() => paper.Load((int)(paper.Fit == WallpaperFit.Span ? Math.Max(all.Width, all.Height) : Math.Max(here.Width, here.Height))));
            if (turn != _painting) return;
            _painted = now;
            _paper.Show(paper, picture, here, all);
            IsReady = true;
            _ = Dispatcher.BeginInvoke(DispatcherPriority.ContextIdle, new Action(Desks.Ready));   // once it is drawn

            static Rect Pixels(DesktopNative.Rect r) => new(r.Left, r.Top, r.Width, r.Height);
        }

        // The selection.

        internal IEnumerable<DeskIcon> Picked => _list.SelectedItems.Cast<DeskIcon>();
        private bool IsPicked(DeskIcon icon) => _list.SelectedItems.Contains(icon);
        internal void Unpick() => _list.UnselectAll();
        internal void PickAll() => _list.SelectAll();

        internal void PickOnly(DeskIcon icon)
        {
            Desks.Unpick(except: this);
            _list.SelectedItem = icon;
            _anchor = icon;
        }

        /// <summary>Selects what has just arrived or been named. False when it isn't on this screen.</summary>
        internal bool PickByKey(string key)
        {
            if (_icons.FirstOrDefault(icon => string.Equals(icon.Key, key, StringComparison.OrdinalIgnoreCase)) is not { } icon) return false;
            PickOnly(icon);
            if (IsActive) Focus(icon);
            return true;
        }

        private DeskIcon? _anchor;

        /// <summary>Everything between the last one picked and this one, as a block.</summary>
        private void PickUpTo(DeskIcon icon)
        {
            var from = _anchor != null && _icons.Contains(_anchor) ? _anchor : icon;
            double left = Math.Min(from.Left, icon.Left), right = Math.Max(from.Left, icon.Left), top = Math.Min(from.Top, icon.Top), bottom = Math.Max(from.Top, icon.Top);
            Desks.Unpick();
            foreach (var other in _icons.Where(i => i.Left >= left && i.Left <= right && i.Top >= top && i.Top <= bottom)) _list.SelectedItems.Add(other);
            _anchor = from;
        }

        private void Focus(DeskIcon icon) => (_list.ItemContainerGenerator.ContainerFromItem(icon) as ListBoxItem)?.Focus();

        /// <summary>The icon the keyboard is on, or the one selected.</summary>
        private DeskIcon? Current() => (Keyboard.FocusedElement as ListBoxItem)?.DataContext as DeskIcon ?? Picked.FirstOrDefault();

        private DeskIcon? IconAt(object source)
            => source is DependencyObject part && ItemsControl.ContainerFromElement(_list, part) is ListBoxItem item ? item.DataContext as DeskIcon : null;

        /// <summary>Where an icon is drawn, in the list's own measure, for a card opened from the keyboard.</summary>
        internal Rect PlaceOf(DeskIcon? icon) => icon == null ? new Rect(0, 0, 0, 0) : new Rect(icon.Left + CellWidth / 2, icon.Top + CellHeight / 2, 0, 0);
        internal FrameworkElement CardTarget => _list;

        internal void TakeKeyboard()
        {
            DesktopNative.GiveKeyboardTo(_handle);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (Picked.FirstOrDefault() is { } icon) Focus(icon);
                else if (!_list.IsKeyboardFocusWithin) _list.Focus();
            }));
        }

        // The mouse. The list never sees the left button: it would drop the rest of a selection as soon as one of it was pressed.

        private Point _press;
        private DeskIcon? _held;
        private bool _heldWasPicked, _banding;
        private List<DeskIcon> _before = [];

        private void Press(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            var keys = Keyboard.Modifiers;
            _press = e.GetPosition(_layers);
            _held = IconAt(e.OriginalSource);
            if (_held is { } icon)
            {
                Focus(icon);
                if (e.ClickCount == 2 && keys == ModifierKeys.None)
                {
                    _held = null;
                    DeskCommands.Open(this, Desks.Picked);
                    return;
                }
                _heldWasPicked = IsPicked(icon);
                if ((keys & ModifierKeys.Control) != 0)
                {
                    if (_heldWasPicked) _list.SelectedItems.Remove(icon);
                    else _list.SelectedItems.Add(icon);
                    _anchor = icon;
                }
                else if ((keys & ModifierKeys.Shift) != 0) PickUpTo(icon);
                else if (!_heldWasPicked) PickOnly(icon);
            }
            else
            {
                _list.Focus();
                if ((keys & ModifierKeys.Control) == 0) Desks.Unpick();
                _before = [.. Picked];
                _banding = true;
            }
            _layers.CaptureMouse();
        }

        private void Pull(object sender, MouseEventArgs e)
        {
            if (e.LeftButton != MouseButtonState.Pressed || (_held == null && !_banding)) return;
            var now = e.GetPosition(_layers);
            if (_banding) { Stretch(now); return; }
            if (Math.Abs(now.X - _press.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(now.Y - _press.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            var held = _held!;
            _held = null;
            _layers.ReleaseMouseCapture();
            if (!IsPicked(held)) return;   // pressed with Ctrl to let go of it
            var icons = Desks.Picked;
            string[] files = [.. icons.Where(icon => icon.IsFile).Select(icon => icon.Item.Path)];
            Desks.Dragging = ([.. icons.Select(icon => icon.Key)], held.Key);
            try
            {
                if (files.Length > 0) FileDrag.Start(files);
                else DragDrop.DoDragDrop(_list, new DataObject(OwnDrag, ""), DragDropEffects.Move);   // places are nobody's files, and only move about here
            }
            finally { Desks.Dragging = null; }
        }

        private void LetGo(object sender, MouseButtonEventArgs e)
        {
            e.Handled = true;
            // Pressing one of several keeps them all, in case they are about to be dragged. They weren't.
            if (_held is { } icon && _heldWasPicked && (Keyboard.Modifiers & (ModifierKeys.Control | ModifierKeys.Shift)) == 0) PickOnly(icon);
            _held = null;
            _layers.ReleaseMouseCapture();
            EndBand();
        }

        private void Stretch(Point now)
        {
            var band = new Rect(_press, now);
            band.Intersect(new Rect(_layers.RenderSize));
            if (band.IsEmpty) return;
            Canvas.SetLeft(_band, band.X);
            Canvas.SetTop(_band, band.Y);
            (_band.Width, _band.Height, _band.Visibility) = (band.Width, band.Height, Visibility.Visible);
            foreach (var icon in _icons)
            {
                if (_list.ItemContainerGenerator.ContainerFromItem(icon) is not ListBoxItem item) continue;
                var place = item.TransformToAncestor(_layers).TransformBounds(new Rect(item.RenderSize));
                place.Inflate(-CellWidth / 5, -CellHeight / 8);   // the picture and the name, not the room around them
                bool want = band.IntersectsWith(place) || _before.Contains(icon);
                if (want == IsPicked(icon)) continue;
                if (want) _list.SelectedItems.Add(icon);
                else _list.SelectedItems.Remove(icon);
            }
        }

        private void EndBand()
        {
            _banding = false;
            _band.Visibility = Visibility.Collapsed;
        }

        // The keyboard.

        private void OnKey(object sender, KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var keys = Keyboard.Modifiers;
            var (across, down) = key switch { Key.Left => (-1, 0), Key.Right => (1, 0), Key.Up => (0, -1), Key.Down => (0, 1), _ => (0, 0) };
            if ((across, down) == (0, 0)) e.Handled = DeskCommands.Run(this, key, keys);
            else if ((keys & ~ModifierKeys.Shift) == 0)
            {
                e.Handled = true;
                Step(across, down, (keys & ModifierKeys.Shift) != 0);
            }
        }

        private void Step(int across, int down, bool more)
        {
            var from = Current();
            DeskIcon? to = _icons.FirstOrDefault();
            if (from != null && Desks.Spots.TryGetValue(from.Key, out var spot))
            {
                int columns = FlowDirection == FlowDirection.RightToLeft ? -across : across;
                string? next = DeskGrid.Next(Desks.Spots, spot, columns, down);
                to = _icons.FirstOrDefault(icon => icon.Key == next);
                if (to == null)
                {
                    if (!more) Desks.Beside(this, across, down)?.Enter();   // the edge of this screen, and maybe the start of another
                    return;
                }
            }
            if (to == null) return;
            if (more) PickUpTo(to);
            else PickOnly(to);
            Focus(to);
        }

        private void Enter()
        {
            if (_icons.Count == 0) return;
            PickOnly(_icons[0]);
            TakeKeyboard();
        }

        // Things dragged here.

        private DropTargetHelper? _picture;
        private bool _over;
        private string[]? _files;
        private bool _contents;   // files that aren't on disk yet, such as a mail attachment
        private DeskIcon? _aimed;

        private void Aim(DragEventArgs e)
        {
            e.Handled = true;
            _over = true;
            bool first = _picture == null;
            if (first) _files = e.Data.GetDataPresent(DataFormats.FileDrop) ? e.Data.GetData(DataFormats.FileDrop) as string[] : null;
            if (first) _contents = DroppedContents.In(e.Data);
            e.Effects = Judge(e, out _, out var icon);
            Highlight(e.Effects == DragDropEffects.None ? null : icon);
            if (first)
            {
                // One Enter for each drag, because Windows' helper falls over a second one (MainWindow.Window_DragEnter).
                _picture = new DropTargetHelper();
                if (e.Data is System.Runtime.InteropServices.ComTypes.IDataObject data) _picture.Enter(_handle, data, PointToScreen(e.GetPosition(this)), (int)e.Effects);
            }
            else _picture!.Over(PointToScreen(e.GetPosition(this)), (int)e.Effects);
        }

        private void Highlight(DeskIcon? icon)
        {
            if (_aimed == icon) return;
            if (_aimed != null) _aimed.IsAimed = false;
            if (icon != null) icon.IsAimed = true;
            _aimed = icon;
        }

        private void Wander(DragEventArgs e)
        {
            // WPF says this for every icon the pointer leaves. Only when no DragOver follows has it left the window.
            e.Handled = true;
            _over = false;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
            {
                if (_over || _picture == null) return;
                _picture.Leave();
                EndDrag();
            }));
        }

        private void EndDrag()
        {
            _picture?.Dispose();
            _picture = null;
            _files = null;
            _contents = false;
            Highlight(null);
        }

        private void Land(object sender, DragEventArgs e)
        {
            e.Handled = true;
            e.Effects = Judge(e, out var act, out _);
            bool contents = _contents;
            if (e.Data is System.Runtime.InteropServices.ComTypes.IDataObject data) _picture?.Drop(data, PointToScreen(e.GetPosition(this)), (int)e.Effects);
            EndDrag();
            // After the program it came from has been answered, since this can ask questions and take its time. Contents are
            // saved before that, because the program takes them back.
            if (contents) act?.Invoke();
            else if (act != null) Dispatcher.BeginInvoke(act);
        }

        /// <summary>What letting go here would do.</summary>
        private DragDropEffects Judge(DragEventArgs e, out Action? act, out DeskIcon? into)
        {
            act = null;
            into = null;
            var own = Desks.Dragging;
            var over = IconAt(e.OriginalSource);
            if (over != null && own is { } mine && mine.Keys.Contains(over.Key)) over = null;   // on itself, which is nowhere
            bool ctrl = (e.KeyStates & DragDropKeyStates.ControlKey) != 0, shift = (e.KeyStates & DragDropKeyStates.ShiftKey) != 0;
            var files = _files;

            if (over?.Item.Place == DeskPlace.RecycleBin)
            {
                if (files is not { Length: > 0 } || (e.AllowedEffects & DragDropEffects.Move) == 0) return DragDropEffects.None;
                into = over;
                act = () => DeskCommands.Delete(this, files, forever: shift);
                return DragDropEffects.Move;
            }

            var area = Area(Desks.IconSize);
            var spot = SpotAt(e.GetPosition(_list));
            string? folder = over?.Folder;
            if (folder == null && own is { } moving)
            {
                act = () => Desks.Move(moving.Keys, moving.Held, spot, area);
                return DragDropEffects.Move;
            }
            if (over != null && folder == null && !over.IsFile) return DragDropEffects.None;
            into = folder == null ? null : over;
            string target = folder ?? Desks.Folders().Mine;
            if (_contents)
            {
                if ((e.AllowedEffects & DragDropEffects.Copy) == 0) return DragDropEffects.None;
                act = () =>
                {
                    var saved = MainWindow.SaveContents(e.Data);
                    Dispatcher.BeginInvoke(new Action(() => DeskCommands.BringContents(this, saved, target, folder == null ? spot : null)));
                };
                return DragDropEffects.Copy;
            }
            if (files is not { Length: > 0 }) return DragDropEffects.None;
            bool move = FileDrag.Moves(files[0], target, e.AllowedEffects, ctrl, shift) && (e.AllowedEffects & DragDropEffects.Move) != 0;
            if (!move && (e.AllowedEffects & DragDropEffects.Copy) == 0) return DragDropEffects.None;
            act = () => DeskCommands.Bring(this, files, target, move, folder == null ? spot : null);
            return move ? DragDropEffects.Move : DragDropEffects.Copy;
        }

        // Windows.

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (message)
            {
                case WmWindowPosChanging:
                    // Whatever wants it in front, a click and Win+D included, gets it at the back.
                    var place = (WindowPlace)Marshal.PtrToStructure(lParam, typeof(WindowPlace));
                    if ((place.Flags & NoZOrder) != 0) break;
                    place.After = AtTheBack;
                    Marshal.StructureToPtr(place, lParam, false);
                    break;
                case WmEnable when wParam == IntPtr.Zero && !DeskCommands.Asking:
                    // A window copying files turns off every other one in this program. The desktop stays usable meanwhile.
                    Dispatcher.BeginInvoke(new Action(() => { if (!DeskCommands.Asking) DesktopNative.EnableWindow(_handle, true); }));
                    break;
                case WmSettingChange:
                case WmSysColorChange:
                case WmDisplayChange:
                case WmDpiChanged:
                    Desks.Ask();
                    break;
            }
            if (message == TaskbarCreated) Desks.CoverChanged();   // a new Explorer shows its desktop again
            return IntPtr.Zero;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPlace { internal IntPtr Window, After; internal int X, Y, Width, Height, Flags; }

        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
    }
}
