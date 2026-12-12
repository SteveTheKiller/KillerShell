using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using KillerShell.Controls;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The taskbar on one screen. It claims an edge of the screen, so maximized windows stop at it, and
    /// it never takes the focus from the window being typed in.
    /// </summary>
    internal sealed class BarWindow : Window
    {
        /// <summary>True on the left and right edges. BarStyles.xaml turns the buttons by it.</summary>
        internal static readonly DependencyProperty UprightProperty =
            DependencyProperty.Register("Upright", typeof(bool), typeof(BarWindow), new PropertyMetadata(false));

        private const int AppBarMessage = 0x8001;   // WM_APP + 1
        private const int WmMouseActivate = 0x21, WmDpiChanged = 0x2E0, WmDisplayChange = 0x7E;
        private const int ToolWindowStyle = 0x80, NoActivateStyle = 0x8000000;
        private static readonly IntPtr AlwaysOnTop = new(-1), AtTheBack = new(1);
        private static readonly int TaskbarCreated = DesktopNative.RegisterWindowMessage("TaskbarCreated");

        private readonly TaskStrip _tasks;
        private readonly BarMenu _menu;
        private readonly BarClock _clock;
        private BarShape _shape = null!;
        private IntPtr _handle, _monitor, _before;
        private int _rows = 1;

        internal BarWindow(DesktopNative.Screen screen, BarShape shape, WindowIcons icons)
        {
            ScreenId = screen.Id;
            _monitor = screen.Handle;
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/BarStyles.xaml") });
            Title = "KillerShell";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            Topmost = true;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            WindowStartupLocation = WindowStartupLocation.Manual;
            var start = shape.Strip(screen.Bounds, shape.Size);   // until Place has asked Windows
            Left = start.Left;
            Top = start.Top;
            Width = start.Width;
            Height = start.Height;
            SetResourceReference(BackgroundProperty, "BackgroundBrush");

            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "FooterBackgroundBrush");
            ThemeMotif.SetPart(face, MotifPart.Chrome);
            ThemeMotif.SetBaseBrush(face, "FooterBackgroundBrush");
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            _menu = new BarMenu();
            _clock = new BarClock();
            _tasks = new TaskStrip(icons);
            _tasks.NeedsRows += rows =>
            {
                if (rows == _rows) return;
                _rows = _tasks.Rows = rows;
                Place();
            };
            Take(shape);
            var row = new DockPanel();
            row.Children.Add(_menu);
            row.Children.Add(_clock);
            row.Children.Add(_tasks);
            var layers = new Grid();
            layers.Children.Add(grain);
            layers.Children.Add(row);
            face.Child = layers;
            Content = face;

            // The arrows and Tab go round the bar, and Escape goes back to where the keyboard was.
            KeyboardNavigation.SetDirectionalNavigation(row, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(row, KeyboardNavigationMode.Cycle);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                DesktopNative.SetForegroundWindow(_before);
                e.Handled = true;
            };

            SourceInitialized += (_, _) => Claim();
            Closed += (_, _) => { var data = Data(); DesktopNative.SHAppBarMessage(DesktopNative.AbmRemove, ref data); };
        }

        internal string ScreenId { get; }

        /// <summary>Puts the keyboard on the bar. Its buttons only take it while the bar has it
        /// (BarStyles.xaml), so a click never pulls it out of the window being typed in.</summary>
        internal void TakeKeyboard()
        {
            IntPtr front = DesktopNative.GetForegroundWindow();
            if (front != _handle) _before = front;
            DesktopNative.SetForegroundWindow(_handle);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _menu.Focus()));
        }

        /// <summary>The windows on this bar's screen.</summary>
        internal void ShowWindows(IOpenWindows open)
            => _tasks.Show([.. open.Windows.Where(w => w.Screen == _monitor)], open.InFront);

        private void Claim()
        {
            _handle = new WindowInteropHelper(this).Handle;
            DesktopNative.AddExtendedStyle(_handle, ToolWindowStyle | NoActivateStyle);
            HwndSource.FromHwnd(_handle)!.AddHook(Hook);
            Register();
        }

        private void Register()
        {
            var data = Data();
            DesktopNative.SHAppBarMessage(DesktopNative.AbmNew, ref data);
            Place();
        }

        /// <summary>Takes a size and edge chosen in App Settings, and moves there.</summary>
        internal void Place(BarShape shape)
        {
            if (shape != _shape) Take(shape);
            Place();
        }

        private void Take(BarShape shape)
        {
            _shape = shape;
            SetValue(UprightProperty, shape.Upright);
            DockPanel.SetDock(_menu, shape.Upright ? Dock.Top : Dock.Left);
            DockPanel.SetDock(_clock, shape.Upright ? Dock.Bottom : Dock.Right);
            _menu.Shape = _tasks.Shape = _clock.Shape = shape;
        }

        /// <summary>Asks Windows for the edge and moves there. Windows moves the bar in past its own
        /// taskbar when both are on one edge. Asking for another edge gives the old one back.</summary>
        private void Place()
        {
            var screen = DesktopNative.Screens().FirstOrDefault(s => s.Id == ScreenId);
            if (screen == null || _handle == IntPtr.Zero) return;   // unplugged; Bars.cs is about to close this one
            _monitor = screen.Handle;
            int thickness = (int)Math.Round(_shape.Size * _rows * DesktopNative.ScaleOf(_handle));
            var data = Data();
            data.Bounds = _shape.Strip(screen.Bounds, thickness);
            DesktopNative.SHAppBarMessage(DesktopNative.AbmQueryPos, ref data);
            data.Bounds = _shape.Strip(data.Bounds, thickness);
            DesktopNative.SHAppBarMessage(DesktopNative.AbmSetPos, ref data);
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, data.Bounds.Left, data.Bounds.Top, data.Bounds.Width, data.Bounds.Height, 0x10);
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (message)
            {
                case WmMouseActivate:
                    handled = true;
                    return new IntPtr(3);   // MA_NOACTIVATE: the click still arrives
                case WmDpiChanged:
                case WmDisplayChange:
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { Place(); _tasks.RefreshIcons(); }));
                    break;
                case AppBarMessage when wParam.ToInt32() == DesktopNative.AbnPosChanged:
                    Place();
                    break;
                case AppBarMessage when wParam.ToInt32() == DesktopNative.AbnFullScreenApp:
                    // Behind everything while an app fills the screen, back on top after.
                    DesktopNative.SetWindowPos(_handle, lParam != IntPtr.Zero ? AtTheBack : AlwaysOnTop, 0, 0, 0, 0, 0x13);
                    break;
            }
            if (message == TaskbarCreated) Register();   // Explorer restarted and forgot every claimed edge
            return IntPtr.Zero;
        }

        private DesktopNative.AppBarData Data() => new()
        {
            Size = Marshal.SizeOf(typeof(DesktopNative.AppBarData)),
            Window = _handle,
            Callback = AppBarMessage,
            Edge = (int)_shape.Edge,
        };
    }
}
