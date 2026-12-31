using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The open windows in the middle of the screen, the last used first, to switch between. Alt+Tab shows them for as
    /// long as Alt is held, and they never take the keyboard, so the keys come from KeyHook.cs. Win+Tab leaves them open
    /// and gives them the keyboard. Each has its own look: live pictures in a grid, or an album flow of still ones.
    /// </summary>
    internal sealed class Switcher : Window
    {
        internal const string Flow = "Flow", InGrid = "Grid";
        private const double Gap = 8, TitleHeight = 30, TallestFlow = 440;
        private const int FlowIcon = 64;
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly WindowIcons _icons;
        private readonly IOpenWindows _open;
        private readonly Func<string, string?> _saved;
        private readonly Func<bool> _altIsDown;
        private readonly WindowPictures _stills;
        private readonly LivePictures _pictures;
        private readonly IntPtr _handle;
        private readonly Grid _cells = new() { Margin = new Thickness(Gap / 2) };
        private readonly AlbumFlow _flow = new();
        private readonly Image _captionIcon = Picture();
        private readonly TextBlock _caption = new() { FontSize = 14, TextTrimming = TextTrimming.CharacterEllipsis, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(Gap, 0, 0, 0) };
        private readonly StackPanel _album = new() { Margin = new Thickness(1, Gap, 1, Gap) };   // the pictures at the sides run on to the edge
        private readonly TextBlock _announcer = new() { IsHitTestVisible = false };
        private readonly List<Border> _rings = [];
        private readonly DispatcherTimer _soon = new() { Interval = TimeSpan.FromMilliseconds(120) }, _watch = new() { Interval = TimeSpan.FromMilliseconds(100) };
        private IReadOnlyList<OpenWindow> _windows = [];
        private DesktopNative.Rect _screen;
        private IntPtr _before;
        private double _scale = 1;
        private int _selected, _columns = 1, _first;
        private bool _held, _shown, _leaving;
        private string _look = InGrid;

        internal Switcher(IOpenWindows open, WindowIcons icons, Func<string, string?> saved, Func<bool>? altIsDown = null)
        {
            _open = open;
            _icons = icons;
            _saved = saved;
            _altIsDown = altIsDown ?? (() => KeyHook.AltIsDown);
            _stills = new WindowPictures(Dispatcher);
            Title = "KillerShell";
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/BarStyles.xaml") });
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Focusable = true;
            FocusVisualStyle = null;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
            SetResourceReference(FontFamilyProperty, "UiFont");

            AutomationProperties.SetLiveSetting(_announcer, AutomationLiveSetting.Assertive);
            _caption.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            var line = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center, Height = TitleHeight };
            line.Children.Add(_captionIcon);
            line.Children.Add(_caption);
            _album.Children.Add(_flow);
            _album.Children.Add(line);
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            var edge = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
            edge.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            var layers = new Grid();
            layers.SetResourceReference(Panel.BackgroundProperty, "MenuBackgroundBrush");
            foreach (UIElement layer in new UIElement[] { grain, _announcer, _cells, _album, edge }) layers.Children.Add(layer);
            Content = layers;

            _soon.Tick += (_, _) => { _soon.Stop(); Appear(); };
            // An Alt that came up on the lock screen or in an administrator's window is never heard of.
            _watch.Tick += (_, _) => { if (_held && !_altIsDown()) PutAway(giveBack: true); };
            _flow.Clicked += index => { _selected = index; Choose(); };
            MouseWheel += (_, e) => { if (_shown) Press(e.Delta < 0 ? KeyAnswer.Right : KeyAnswer.Left, turned: true); };
            PreviewKeyDown += (_, e) =>
            {
                var answer = e.Key switch
                {
                    Key.Tab => (Keyboard.Modifiers & ModifierKeys.Shift) != 0 ? KeyAnswer.Back : KeyAnswer.Tasks,
                    Key.Left => KeyAnswer.Left, Key.Right => KeyAnswer.Right, Key.Up => KeyAnswer.Up, Key.Down => KeyAnswer.Down,
                    Key.Enter or Key.Space => KeyAnswer.Choose, Key.Escape => KeyAnswer.Cancel, _ => KeyAnswer.Pass,
                };
                if (answer == KeyAnswer.Pass) return;
                e.Handled = true;
                if (IsUp) Move(answer);
            };
            Deactivated += (_, _) => { if (IsUp && !_held) PutAway(giveBack: false); };
            Closing += (_, e) => { if (!_leaving) { e.Cancel = true; PutAway(giveBack: true); } };   // Alt+F4 puts it away, to be shown again
            _open.Changed += Follow;
            Closed += (_, _) => _open.Changed -= Follow;

            _handle = new WindowInteropHelper(this).EnsureHandle();
            _pictures = new LivePictures(_handle);
            DesktopNative.AddExtendedStyle(_handle, 0x80 | 0x8000000);   // no button of its own, and a click never takes the focus
            HwndSource.FromHwnd(_handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (message != 0x21) return IntPtr.Zero;
                handled = true;
                return new IntPtr(3);   // MA_NOACTIVATE
            });
            DesktopNative.Cloak(_handle, true);
        }

        /// <summary>The look chosen for Alt+Tab or Win+Tab, or null while Windows has that shortcut.</summary>
        internal static string? LookOf(string? saved) => saved is Flow or InGrid ? saved : null;

        internal bool IsUp { get; private set; }

        /// <summary>The window that would be switched to.</summary>
        internal IntPtr Chosen => IsUp ? _windows[_selected].Handle : IntPtr.Zero;

        internal void Leave()
        {
            _leaving = true;
            Close();
        }

        /// <summary>What the keyboard asks for, as KeyHook.cs hears it.</summary>
        internal void Press(KeyAnswer answer) => Press(answer, turned: false);

        private void Press(KeyAnswer answer, bool turned)
        {
            if (answer == KeyAnswer.LetGo) { if (IsUp && _held) Choose(); }
            else if (IsUp)
            {
                // Alt+Tab over windows that Win+Tab left open takes them over, so letting go of Alt switches.
                if (answer is KeyAnswer.Next or KeyAnswer.Back && !_held) { _held = true; _watch.Start(); }
                // The wheel goes along the windows, whichever way the language does.
                if (turned) answer = answer == KeyAnswer.Right ? KeyAnswer.Tasks : KeyAnswer.Back;
                Move(answer);
            }
            else if (answer is KeyAnswer.Next or KeyAnswer.Back or KeyAnswer.Tasks) Open(answer);
        }

        private void Move(KeyAnswer answer)
        {
            if (answer == KeyAnswer.Choose) Choose();
            else if (answer == KeyAnswer.Cancel) PutAway(giveBack: true);
            else Select(SwitchMoves.Step(_selected, _windows.Count, _look == Flow ? _windows.Count : _columns, answer, LayoutDirection.Current == FlowDirection.RightToLeft));
        }

        private void Open(KeyAnswer answer)
        {
            _windows = _open.Recent;
            if (_windows.Count == 0) return;
            _held = answer != KeyAnswer.Tasks;
            _look = LookOf(_saved(_held ? SwitchKeys.AltTabSetting : SwitchKeys.WinTabSetting)) ?? InGrid;
            // The first is the window in front, unless the desktop is, and the one to switch to comes after it.
            _selected = answer == KeyAnswer.Back ? _windows.Count - 1 : _open.InFront == IntPtr.Zero ? 0 : 1 % _windows.Count;
            _before = DesktopNative.GetForegroundWindow();
            _screen = DesktopNative.ScreenOf(DesktopNative.BoundsOf(_before));
            IsUp = true;
            _stills.Keep(_windows.Select(window => window.Handle));
            if (!_held) { Appear(); return; }
            // A quick Alt+Tab switches without a flash of this on the way.
            _soon.Start();
            _watch.Start();
        }

        private void Choose()
        {
            var window = _windows[_selected].Handle;
            PutAway(giveBack: false);
            DesktopNative.TakeTurn();
            WindowControl.Show(window);
        }

        private void PutAway(bool giveBack)
        {
            if (!IsUp) return;
            IsUp = _shown = false;
            _soon.Stop();
            _watch.Stop();
            DesktopNative.Cloak(_handle, true);
            Clear();
            _windows = [];
            if (giveBack) GiveBack();
        }

        /// <summary>The keyboard goes back to the window that had it, or the last used one if that has closed. Alt+Tab never
        /// takes it, unless it took over from Win+Tab.</summary>
        private void GiveBack()
        {
            foreach (var window in new[] { _before }.Concat(_open.Recent.Select(one => one.Handle)))
            {
                if (DesktopNative.GetForegroundWindow() != _handle) return;
                DesktopNative.SetForegroundWindow(window);
            }
        }

        private void Clear()
        {
            _pictures.Clear();
            _cells.Children.Clear();
            _rings.Clear();
            _flow.Show([], 0);
        }

        /// <summary>A window has closed while these are up. A new one waits for the next time.</summary>
        private void Follow()
        {
            if (!IsUp) return;
            var chosen = _windows[_selected].Handle;
            OpenWindow[] left = [.. _windows.Where(window => _open.Windows.Any(now => now.Handle == window.Handle))];
            if (left.Length == _windows.Count) return;
            if (left.Length == 0) { PutAway(giveBack: true); return; }
            _windows = left;
            int at = Array.FindIndex(left, window => window.Handle == chosen);
            _selected = at >= 0 ? at : Math.Min(_selected, left.Length - 1);
            if (_shown) Fill();
        }

        // ── Showing ─────────────────────────────────────────────────────────────────────────────

        private void Appear()
        {
            if (!IsVisible) Show();
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, _screen.Left, _screen.Top, 0, 0, 0x11);   // so it has that screen's scaling
            _scale = DesktopNative.ScaleOf(_handle);
            DwmChrome.SetRoundedCorners(this, false);
            AutomationProperties.SetName(this, Shell.MainWindow.LocStatic("Str_Launcher_Windows"));
            _shown = true;
            // Not before, because a quick Alt+Tab never shows them and every window would draw itself for nothing.
            if (_look == Flow) foreach (var window in _windows) _stills.Ask(window.Handle, picture => Show(window.Handle, picture));
            Fill();
            if (!_held)
            {
                DesktopNative.GiveKeyboardTo(_handle);
                Focus();
            }
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>   // once it is drawn
            {
                if (!_shown) return;
                DesktopNative.Cloak(_handle, false);
                if (_look == Flow) Anim.FadeIn(_album);   // Windows draws the grid's pictures, and they can't fade along
            }));
        }

        private void Fill()
        {
            Clear();
            bool flow = _look == Flow;
            _album.Visibility = flow ? Visibility.Visible : Visibility.Collapsed;
            _cells.Visibility = flow ? Visibility.Collapsed : Visibility.Visible;
            double across = _screen.Width / _scale * 0.92, down = _screen.Height / _scale * 0.9;
            if (flow) FillFlow(across, down);
            else FillGrid(across, down);

            FrameworkElement body = flow ? _album : _cells;
            body.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int wide = (int)Math.Ceiling(body.DesiredSize.Width * _scale), high = (int)Math.Ceiling(body.DesiredSize.Height * _scale);
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, (_screen.Left + _screen.Right - wide) / 2, (_screen.Top + _screen.Bottom - high) / 2, wide, high, 0x10);
            UpdateLayout();
            _pictures.Draw((FrameworkElement)Content, _scale);
            ShowSelected();
        }

        private void Select(int index)
        {
            if (index == _selected) return;
            _selected = index;
            if (!_shown) return;
            if (_look != Flow && (index < _first || index >= _first + _rings.Count)) Fill();   // on another page
            else ShowSelected();
        }

        private void ShowSelected()
        {
            var window = _windows[_selected];
            if (_look == Flow)
            {
                _flow.Selected = _selected;
                _caption.Text = BidiText.Isolate(window.Title);
                _captionIcon.Source = null;
                FindIcon(window, 16, icon => { if (Chosen == window.Handle) _captionIcon.Source = icon; });
            }
            else ShowPicked();

            AutomationProperties.SetName(_announcer, window.Title);
            (UIElementAutomationPeer.FromElement(_announcer) ?? UIElementAutomationPeer.CreatePeerForElement(_announcer))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        /// <summary>The picked window lies on paper in the selection's color. 98SE and a contrast theme have a ring around it.</summary>
        private void ShowPicked()
        {
            bool paper = TryFindResource("CutPaper") is true;
            for (int i = 0; i < _rings.Count; i++)
            {
                bool picked = _first + i == _selected;
                _rings[i].Visibility = picked && !paper ? Visibility.Visible : Visibility.Hidden;
                OpenSign.SetLook(((Panel)_rings[i].Parent).Children[0], picked ? OpenSign.On : null);
            }
        }

        private void FindIcon(OpenWindow window, int size, Action<ImageSource?> show)
            => _icons.Ask(window.Handle, window.App, (int)Math.Round(size * _scale), icon => Dispatcher.BeginInvoke(new Action(() => show(icon))));

        // ── The album flow ──────────────────────────────────────────────────────────────────────

        private void FillFlow(double across, double down)
        {
            _flow.Height = Math.Min(TallestFlow, down - TitleHeight - 2 * Gap);
            _flow.Width = Math.Min(across, _flow.Height * AlbumFlow.Proportion(_windows.Count));
            _caption.MaxWidth = _flow.Width - 16 - 3 * Gap;
            _flow.Mirrored = LayoutDirection.Current == FlowDirection.RightToLeft;
            _flow.Show(_windows.Select(window => new AlbumFlow.Card(_stills.Last(window.Handle), null)), _selected);
            foreach (var window in _windows)
                FindIcon(window, FlowIcon, icon => _flow.Replace(IndexOf(window.Handle), card => card with { Icon = icon }));
        }

        private void Show(IntPtr window, ImageSource picture)
        {
            if (_shown && _look == Flow) _flow.Replace(IndexOf(window), card => card with { Picture = picture });
        }

        private int IndexOf(IntPtr window)
        {
            for (int i = 0; i < _windows.Count; i++)
                if (_windows[i].Handle == window) return i;
            return -1;
        }

        // ── The grid ────────────────────────────────────────────────────────────────────────────

        private void FillGrid(double across, double down)
        {
            var (width, columns, rows) = SwitchMoves.Fit(_windows.Count, across - Gap, down - Gap, 3 * Gap, TitleHeight + 3 * Gap);
            // More windows than the screen has room for come a page at a time.
            _columns = columns;
            _first = _selected / (columns * rows) * (columns * rows);
            OpenWindow[] page = [.. _windows.Skip(_first).Take(columns * rows)];
            rows = (page.Length + columns - 1) / columns;
            _cells.ColumnDefinitions.Clear();
            _cells.RowDefinitions.Clear();
            for (int i = 0; i < Math.Min(columns, page.Length); i++) _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < rows; i++) _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < page.Length; i++)
            {
                var cell = Cell(page[i], _first + i, width);
                Grid.SetColumn(cell, i % columns);
                Grid.SetRow(cell, i / columns);
                _cells.Children.Add(cell);
            }
            double tall = _pictures.HeightFor(width, _scale);
            foreach (var place in _pictures.Places) place.Height = tall;
        }

        private FrameworkElement Cell(OpenWindow window, int index, double width)
        {
            var icon = Picture();
            FindIcon(window, 16, found => icon.Source = found);
            var title = new TextBlock
            {
                Text = BidiText.Isolate(window.Title), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(Gap, 0, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var head = new DockPanel { Height = TitleHeight };
            DockPanel.SetDock(icon, Dock.Left);
            head.Children.Add(icon);
            head.Children.Add(title);
            var place = new Border { Width = width, Height = width / 4 };
            if (!_pictures.Add(window.Handle, place))
            {
                var large = Picture(double.NaN);   // smaller than its 48 where the place is
                large.MaxWidth = large.MaxHeight = 48;
                FindIcon(window, 48, found => large.Source = found);
                place.Child = large;
            }
            var body = new StackPanel { Width = width };
            body.Children.Add(head);
            body.Children.Add(place);
            var button = new Button { Content = body, Padding = new Thickness(Gap), Margin = new Thickness(Gap / 2), Focusable = false };
            button.SetResourceReference(StyleProperty, "BarButton");
            TaskButton.SetStaysDown(button, true);
            EscalatedMark.SetIsOn(button, window.App.Escalated);
            AutomationProperties.SetName(button, window.Title);
            button.Click += (_, _) => { _selected = index; Choose(); };

            // Around the picture, since nothing can be drawn over it.
            var ring = new Border { BorderThickness = new Thickness(2), Margin = button.Margin, IsHitTestVisible = false, Visibility = Visibility.Hidden };
            ring.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush");
            ring.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            _rings.Add(ring);
            var cell = new Grid();
            cell.Children.Add(button);
            cell.Children.Add(ring);
            return cell;
        }

        private static Image Picture(double size = 16)
        {
            var icon = new Controls.PixelImage { Width = size, Height = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            return icon;
        }
    }
}
