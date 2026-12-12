using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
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
        private const double Gap = 8, TitleHeight = 30;
        private static readonly double[] PictureWidths = [240, 200, 160, 120, 90];
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly WindowIcons _icons;
        private readonly DispatcherTimer _wait = new();
        private readonly Grid _cells = new() { Margin = new Thickness(Gap / 2) };
        private readonly List<(IntPtr Thumbnail, FrameworkElement Place)> _pictures = [];
        private readonly IntPtr _handle;
        private Button? _button;
        private Action? _next;
        private IReadOnlyList<OpenWindow> _windows = [];
        private BarShape _shape = null!;
        private IntPtr _before;
        private bool _clicked;

        internal TaskPreviews(Window bar, WindowIcons icons)
        {
            _icons = icons;
            Owner = bar;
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
            MouseEnter += (_, _) => _wait.Stop();
            MouseLeave += (_, _) => Leave();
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
            DesktopNative.AddExtendedStyle(_handle, 0x80 | 0x8000000);   // no button of its own, and a click never takes the focus
            HwndSource.FromHwnd(_handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr _, ref bool handled) =>
            {
                if (message != 0x21) return IntPtr.Zero;
                handled = true;
                return new IntPtr(3);   // MA_NOACTIVATE
            });
            Closed += (_, _) => Clear();
            Cloak(true);
        }

        internal bool IsUp { get; private set; }

        /// <summary>The pointer came to rest on a button, or left it. Once one preview is open, the next opens at once.</summary>
        internal void Rest(Button button, TaskGroup group, BarShape shape)
        {
            if (IsFor(button)) { _wait.Stop(); return; }
            if (group.Windows.Count == 0) { Dismiss(); return; }
            After(IsUp ? 80 : 400, () => Open(button, group, shape, keyboard: false));
        }

        internal void Leave()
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
            Fill(group);
            if (!keyboard) return;
            _before = DesktopNative.GetForegroundWindow();
            DesktopNative.SetForegroundWindow(_handle);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _cells.Children.OfType<Button>().FirstOrDefault()?.Focus()));
        }

        private void Close(bool giveBack)
        {
            _wait.Stop();
            IsUp = false;
            Cloak(true);
            Clear();
            _button = null;
            if (giveBack) DesktopNative.SetForegroundWindow(_before);
        }

        private void Clear()
        {
            foreach (var (thumbnail, _) in _pictures) DwmUnregisterThumbnail(thumbnail);
            _pictures.Clear();
            _cells.Children.Clear();
            _windows = [];
        }

        private void Fill(TaskGroup group)
        {
            Clear();
            _windows = group.Windows;
            DwmChrome.SetRoundedCorners(this, TryFindResource("FlyoutCornerRadius") is CornerRadius { TopLeft: > 0 });
            double scale = DesktopNative.ScaleOf(new WindowInteropHelper(Owner).Handle);
            DesktopNative.Rect bar = DesktopNative.BoundsOf(new WindowInteropHelper(Owner).Handle), screen = DesktopNative.ScreenOf(bar);
            double roomAcross = (screen.Width - (_shape.Upright ? bar.Width : 0)) / scale - 3 * Gap, roomDown = (screen.Height - (_shape.Upright ? 0 : bar.Height)) / scale - 3 * Gap;

            // As large as fits: across the screen first, then in more rows, then smaller.
            double picture = PictureWidths[PictureWidths.Length - 1];
            int columns = 1, rows = 1;
            foreach (double width in PictureWidths)
            {
                double cellWidth = width + 3 * Gap, cellHeight = width * 5 / 8 + TitleHeight + 3 * Gap;
                int most = Math.Max(1, (int)(roomAcross / cellWidth)), deep = Math.Max(1, (int)(roomDown / cellHeight));
                columns = _shape.Upright ? Math.Max(1, (group.Windows.Count + deep - 1) / deep) : Math.Min(most, group.Windows.Count);
                rows = (group.Windows.Count + columns - 1) / columns;
                picture = width;
                if (columns <= most && rows <= deep) break;
            }

            _cells.ColumnDefinitions.Clear();
            _cells.RowDefinitions.Clear();
            for (int i = 0; i < columns; i++) _cells.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            for (int i = 0; i < rows; i++) _cells.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            for (int i = 0; i < group.Windows.Count; i++)
            {
                var cell = Cell(group.Windows[i], picture, scale);
                Grid.SetColumn(cell, i % columns);
                Grid.SetRow(cell, i / columns);
                _cells.Children.Add(cell);
            }

            // Only as tall as the tallest picture, so wide windows don't sit in an empty band.
            double tallest = _pictures.Select(p => DwmQueryThumbnailSourceSize(p.Thumbnail, out var size) == 0 && size.Width > 0
                ? Math.Min(size.Height / scale, picture * size.Height / size.Width) : 0).DefaultIfEmpty(0).Max();
            foreach (var (_, place) in _pictures) place.Height = Math.Max(picture / 4, Math.Min(picture * 5 / 8, Math.Ceiling(tallest)));

            _cells.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int wide = (int)Math.Ceiling(_cells.DesiredSize.Width * scale), high = (int)Math.Ceiling(_cells.DesiredSize.Height * scale), gap = (int)Math.Round(Gap * scale);
            var button = new Point(_button!.ActualWidth / 2, _button.ActualHeight / 2);
            button = _button.PointToScreen(button);
            int x = _shape.Edge == BarEdge.Left ? bar.Right + gap : _shape.Edge == BarEdge.Right ? bar.Left - gap - wide
                : Math.Max(screen.Left + gap, Math.Min(screen.Right - gap - wide, (int)button.X - wide / 2));
            int y = _shape.Edge == BarEdge.Top ? bar.Bottom + gap : _shape.Edge == BarEdge.Bottom ? bar.Top - gap - high
                : Math.Max(screen.Top + gap, Math.Min(screen.Bottom - gap - high, (int)button.Y - high / 2));
            if (!IsVisible) Show();
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, x, y, wide, high, 0x10);
            UpdateLayout();
            foreach (var (thumbnail, place) in _pictures) Draw(thumbnail, place, scale);
            IsUp = true;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { if (IsUp) Cloak(false); }));   // once it is drawn
        }

        /// <summary>Out of sight, and out of the pointer's way. The window is never hidden, because WPF sometimes
        /// draws into one that Windows is still bringing back, and then it stays empty.</summary>
        private void Cloak(bool away)
        {
            int value = away ? 1 : 0;
            DwmSetWindowAttribute(_handle, 13, ref value, sizeof(int));   // DWMWA_CLOAK
        }

        private Button Cell(OpenWindow window, double width, double scale)
        {
            var icon = new Image { Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center };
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
            var place = new Border { Width = width, Height = width * 5 / 8 };
            var body = new StackPanel { Width = width };
            body.Children.Add(head);
            body.Children.Add(place);

            var cell = new Button { Content = body, Padding = new Thickness(Gap), Margin = new Thickness(Gap / 2) };
            cell.SetResourceReference(StyleProperty, "BarButton");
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
            cell.DragLeave += (_, _) => Leave();
            cell.DragOver += (_, e) => { e.Effects = DragDropEffects.None; e.Handled = true; };
            if (DwmRegisterThumbnail(_handle, window.Handle, out IntPtr thumbnail) == 0) _pictures.Add((thumbnail, place));
            return cell;
        }

        /// <summary>Fits the window's picture in its place, whole and in proportion, and never larger than life.</summary>
        private void Draw(IntPtr thumbnail, FrameworkElement place, double scale)
        {
            if (DwmQueryThumbnailSourceSize(thumbnail, out var source) != 0 || source.Width <= 0 || source.Height <= 0) return;
            var content = (FrameworkElement)Content;
            var at = place.TranslatePoint(new Point(), content);
            if (FlowDirection == FlowDirection.RightToLeft) at.X = content.ActualWidth - at.X - place.ActualWidth;
            double room = place.ActualWidth * scale, down = place.ActualHeight * scale;
            double fit = Math.Min(1, Math.Min(room / source.Width, down / source.Height));
            int width = (int)(source.Width * fit), height = (int)(source.Height * fit);
            int left = (int)Math.Round(at.X * scale + (room - width) / 2), top = (int)Math.Round(at.Y * scale + (down - height) / 2);
            var properties = new ThumbnailProperties
            {
                Flags = 1 | 4 | 8,   // where, how solid, and shown
                Destination = new DesktopNative.Rect { Left = left, Top = top, Right = left + width, Bottom = top + height },
                Opacity = 255, Visible = 1,
            };
            DwmUpdateThumbnailProperties(thumbnail, ref properties);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PictureSize { internal int Width, Height; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct ThumbnailProperties
        {
            internal int Flags;
            internal DesktopNative.Rect Destination, Source;
            internal byte Opacity;
            internal int Visible, ClientAreaOnly;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr onto, IntPtr of, out IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out PictureSize size);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
    }
}
