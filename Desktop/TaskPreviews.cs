using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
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
    /// The live pictures of a button's windows. Windows draws them straight onto this window, so it can't be a
    /// see-through popup. Resting on a button opens it, and so does clicking one that has several windows.
    /// </summary>
    internal sealed class TaskPreviews : Window
    {
        /// <summary>Gap is what stays free around the whole of it, Inset what stays free around each picture.</summary>
        private const double Gap = 8, Inset = 4, TitleHeight = 30;
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly WindowIcons _icons;
        private readonly DispatcherTimer _wait = new(), _look = new() { Interval = TimeSpan.FromMilliseconds(PreviewWatch.Every) };
        private readonly PreviewWatch _watch = new();
        private readonly Grid _cells = new() { Margin = new Thickness(Inset / 2) };
        private readonly LivePictures _pictures;
        private readonly IntPtr _handle, _bar;
        private Button? _button;
        private Action? _next;
        private IReadOnlyList<OpenWindow> _windows = [];
        private BarShape _shape = null!;
        private IntPtr _before, _front;
        private bool _clicked, _leaving;

        internal TaskPreviews(Window bar, WindowIcons icons)
        {
            _icons = icons;
            // The bar is not its owner. Windows takes a window's own ones out of sight and back along with it, so each time the
            // bar came back after a full screen app, the closed previews came back too, empty, and stayed.
            _bar = new WindowInteropHelper(bar).Handle;
            Title = "KillerShell";
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/BarStyles.xaml") });
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            SetResourceReference(BackgroundProperty, "MenuBackgroundBrush");
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            var edge = new Border { BorderThickness = new Thickness(1), IsHitTestVisible = false };
            edge.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            var layers = new Grid();
            layers.Children.Add(grain);
            layers.Children.Add(_cells);
            layers.Children.Add(edge);
            Content = layers;

            _wait.Tick += (_, _) => { _wait.Stop(); _next?.Invoke(); };
            _look.Tick += (_, _) =>
            {
                var front = DesktopNative.GetForegroundWindow();   // none for a moment while it changes
                bool on = _button is { } button && IsOn(button) || DesktopNative.PointerIn(DesktopNative.BoundsOf(_handle));
                if (_watch.IsLeft(on, IsActive, elsewhere: front != IntPtr.Zero && front != _front && front != _handle)) Close(giveBack: false);
            };
            MouseEnter += (_, _) => _wait.Stop();
            MouseLeave += (_, _) => PointerLeft();
            Deactivated += (_, _) => { if (IsUp && !IsMouseOver) Close(giveBack: false); };
            KeyboardNavigation.SetDirectionalNavigation(_cells, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(_cells, KeyboardNavigationMode.Cycle);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                Close(giveBack: true);
                e.Handled = true;
            };

            _handle = new WindowInteropHelper(this).EnsureHandle();
            _pictures = new LivePictures(_handle);
            DesktopNative.AddExtendedStyle(_handle, 0x80 | 0x8000000);   // no button of its own, and a click never takes the focus
            HwndSource.FromHwnd(_handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (message != 0x21) return IntPtr.Zero;
                handled = true;
                return new IntPtr(3);   // MA_NOACTIVATE
            });
            Closing += (_, e) => { if (!_leaving) { e.Cancel = true; Close(giveBack: true); } };   // Alt+F4 puts it away, to be shown again
            Closed += (_, _) => Clear();
            Cloak(true);
        }

        /// <summary>Closes them for good, along with the bar.</summary>
        internal void Leave()
        {
            _wait.Stop();
            _look.Stop();
            IsUp = false;
            _leaving = true;
            Close();
        }

        internal bool IsUp { get; private set; }

        /// <summary>The pointer came to rest on a button, or left it. Once one preview is open, the next opens at once.</summary>
        internal void Rest(Button button, TaskGroup group, BarShape shape)
        {
            if (IsFor(button)) { _wait.Stop(); return; }
            if (group.Windows.Count == 0 || !PreviewSize.OpensOnRest(App.GetSetting(PreviewSize.Setting))) { Dismiss(); return; }
            After(IsUp ? 80 : 400, () => { if (IsOn(button)) Open(button, group, shape, keyboard: false); else Dismiss(); });
        }

        /// <summary>The pointer is on the button now, whatever Windows has or hasn't said about it.</summary>
        private static bool IsOn(Button button)
        {
            if (!button.IsVisible || PresentationSource.FromVisual(button) == null) return false;
            Point one = button.PointToScreen(new Point()), two = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
            return DesktopNative.PointerIn(new DesktopNative.Rect
            {
                // One pixel more, for rounding. Right to left, the button's start is on the right.
                Left = (int)Math.Min(one.X, two.X) - 1, Top = (int)one.Y - 1, Right = (int)Math.Max(one.X, two.X) + 1, Bottom = (int)two.Y + 1,
            });
        }

        internal void PointerLeft()
        {
            if (IsActive) return;   // the keyboard is in it
            After(300, () => Close(giveBack: false));
        }

        private void After(int milliseconds, Action next)
        {
            _wait.Stop();
            _next = next;
            _wait.Interval = TimeSpan.FromMilliseconds(milliseconds);
            _wait.Start();
        }

        /// <summary>A click on a button with several windows opens them, or puts them away again.</summary>
        internal void Toggle(Button button, TaskGroup group, BarShape shape, bool keyboard)
        {
            if (IsFor(button) && _clicked) { Dismiss(); return; }
            if (IsFor(button) && !keyboard) _wait.Stop();   // resting had just opened them, and the click asks for the same
            else Open(button, group, shape, keyboard);
            _clicked = true;
        }

        internal void Dismiss()
        {
            _wait.Stop();
            if (IsUp) Close(giveBack: IsActive);
        }

        /// <summary>The windows behind a button have changed while its previews are up.</summary>
        internal void Follow(Button button, TaskGroup group)
        {
            if (!IsFor(button) || group.Windows.Select(w => (w.Handle, w.Title)).SequenceEqual(_windows.Select(w => (w.Handle, w.Title)))) return;
            if (group.Windows.Count == 0) Dismiss();
            else Fill(group);
        }

        internal bool IsFor(Button button) => IsUp && _button == button;

        private void Open(Button button, TaskGroup group, BarShape shape, bool keyboard)
        {
            _wait.Stop();
            if (!button.IsVisible || group.Windows.Count == 0) return;
            _button = button;
            _shape = shape;
            _clicked = false;
            _front = DesktopNative.GetForegroundWindow();
            Fill(group);
            _watch.Start();
            _look.Start();
            if (!keyboard) return;
            _before = DesktopNative.GetForegroundWindow();
            DesktopNative.SetForegroundWindow(_handle);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _cells.Children.OfType<Button>().FirstOrDefault()?.Focus()));
        }

        private void Close(bool giveBack)
        {
            _wait.Stop();
            _look.Stop();
            IsUp = false;
            Cloak(true);
            Clear();
            _button = null;
            if (giveBack) DesktopNative.SetForegroundWindow(_before);
        }

        /// <summary>Out of sight once more, unless it is open. Every other second, whatever has brought it back.</summary>
        internal void KeepAway()
        {
            if (!IsUp && !DesktopNative.IsCloaked(_handle)) Cloak(true);
        }

        private void Clear()
        {
            _pictures.Clear();
            _cells.Children.Clear();
            _windows = [];
        }

        private void Fill(TaskGroup group)
        {
            Clear();
            _windows = group.Windows;
            DwmChrome.SetRoundedCorners(this, TryFindResource("FlyoutCornerRadius") is CornerRadius { TopLeft: > 0 });
            double scale = DesktopNative.ScaleOf(_bar);
            DesktopNative.Rect bar = DesktopNative.BoundsOf(_bar), screen = DesktopNative.ScreenOf(bar);
            double roomAcross = (screen.Width - (_shape.Upright ? bar.Width : 0)) / scale - 3 * Gap, roomDown = (screen.Height - (_shape.Upright ? 0 : bar.Height)) / scale - 3 * Gap;

            double widest = PreviewSize.Widest(App.GetSetting(PreviewSize.Setting));
            var cells = group.Windows.Select(window => Cell(window, scale, picture: widest > 0)).ToList();
            var windows = cells.Select(cell => _pictures.WindowIn(cell.Place, scale)).ToList();

            // As large as fits: across the screen first, then in more rows, then smaller. Each box is as wide as its window's
            // picture, and all are as high as the highest one.
            var boxes = new List<double>();
            double tall = 0;
            int columns = 1, rows = 1;
            foreach (double width in PreviewSize.ToTry(widest))
            {
                var pictures = windows.Select(window => PreviewSize.Picture(window, width)).ToList();
                boxes = [.. pictures.Select(picture => widest > 0 ? PreviewSize.Box(picture, width) : width)];
                tall = Math.Ceiling(pictures.Max(picture => picture.Height));
                double cellWidth = boxes.Max() + 3 * Inset, cellHeight = tall + TitleHeight + 3 * Inset;
                int most = Math.Max(1, (int)(roomAcross / cellWidth)), deep = Math.Max(1, (int)(roomDown / cellHeight));
                columns = _shape.Upright ? Math.Max(1, (group.Windows.Count + deep - 1) / deep) : Math.Min(most, group.Windows.Count);
                rows = (group.Windows.Count + columns - 1) / columns;
                if (columns <= most && rows <= deep) break;
            }

            _cells.ColumnDefinitions.Clear();
            _cells.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < rows; i++) _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < cells.Count; i++)
            {
                var (cell, place) = cells[i];
                ((FrameworkElement)cell.Content).Width = Math.Ceiling(boxes[i]);
                place.Height = tall;
                Grid.SetColumn(cell, i % columns);
                Grid.SetRow(cell, i / columns);
                _cells.Children.Add(cell);
            }

            _cells.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int wide = (int)Math.Ceiling(_cells.DesiredSize.Width * scale), high = (int)Math.Ceiling(_cells.DesiredSize.Height * scale), gap = (int)Math.Round(Gap * scale);
            var button = new Point(_button!.ActualWidth / 2, _button.ActualHeight / 2);
            button = _button.PointToScreen(button);
            int x = _shape.Edge == BarEdge.Left ? bar.Right + gap : _shape.Edge == BarEdge.Right ? bar.Left - gap - wide
                : Math.Max(screen.Left + gap, Math.Min(screen.Right - gap - wide, (int)button.X - wide / 2));
            int y = _shape.Edge == BarEdge.Top ? bar.Bottom + gap : _shape.Edge == BarEdge.Bottom ? bar.Top - gap - high
                : Math.Max(screen.Top + gap, Math.Min(screen.Bottom - gap - high, (int)button.Y - high / 2));
            KeepAway();   // until it is drawn
            if (!IsVisible) Show();
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, x, y, wide, high, 0x10);
            UpdateLayout();
            _pictures.Draw((FrameworkElement)Content, scale);
            IsUp = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (IsUp) Cloak(false); }));   // once it is drawn
        }

        private void Cloak(bool away) => DesktopNative.Cloak(_handle, away);

        /// <summary>A window's button, and the place in it for its picture.</summary>
        private (Button Cell, Border Place) Cell(OpenWindow window, double scale, bool picture)
        {
            var icon = new PixelImage { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
            RenderOptions.SetBitmapScalingMode(icon, BitmapScalingMode.HighQuality);
            _icons.Ask(window.Handle, window.App, (int)Math.Round(16 * scale), found => Dispatcher.BeginInvoke(new Action(() => icon.Source = found)));
            var title = new TextBlock
            {
                Text = BidiText.Isolate(window.Title), FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(8, 0, 4, 0), TextTrimming = TextTrimming.CharacterEllipsis,
            };
            var close = new Button
            {
                Content = "", FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 10, Width = 24, Height = 24, Padding = new Thickness(0), Margin = new Thickness(0),
                HorizontalContentAlignment = HorizontalAlignment.Center,
            };
            close.SetResourceReference(StyleProperty, "BarButton");
            string closes = Shell.MainWindow.LocStatic("Str_Sys_Close");
            AutomationProperties.SetName(close, closes + ", " + window.Title);
            close.Click += (_, e) => { e.Handled = true; WindowControl.Close(window.Handle); };
            var head = new DockPanel { Height = TitleHeight };
            DockPanel.SetDock(icon, Dock.Left);
            DockPanel.SetDock(close, Dock.Right);
            head.Children.Add(icon);
            head.Children.Add(close);
            head.Children.Add(title);
            var place = new Border();
            var body = new StackPanel();
            body.Children.Add(head);
            body.Children.Add(place);

            var cell = new Button { Content = body, Padding = new Thickness(Inset), Margin = new Thickness(Inset / 2) };
            cell.SetResourceReference(StyleProperty, "BarButton");
            EscalatedMark.SetIsOn(cell, window.App.Escalated);
            AutomationProperties.SetName(cell, window.Title);
            cell.Click += (_, _) => { Close(giveBack: false); WindowControl.Show(window.Handle); };
            cell.MouseUp += (_, e) =>
            {
                if (e.ChangedButton != MouseButton.Middle) return;
                WindowControl.Close(window.Handle);
                e.Handled = true;
            };
            // A file dragged here can't be dropped on a picture. It brings the window forward instead.
            cell.AllowDrop = true;
            cell.DragEnter += (_, _) => After(400, () => { Close(giveBack: false); WindowControl.Show(window.Handle); });
            cell.DragLeave += (_, _) => PointerLeft();
            cell.DragOver += (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; };
            if (picture) _pictures.Add(window.Handle, place);
            return (cell, place);
        }
    }
}
