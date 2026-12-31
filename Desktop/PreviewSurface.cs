using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Controls;

namespace KillerShell.Desktop
{
    /// <summary>
    /// One see-through window with a taskbar button's previews (TaskPreviews.cs has two, so the next ones can come while the
    /// last ones go). It fades in and out at the app's animation settings. However a fade ends, or doesn't, the window is empty
    /// and out of sight after it.
    /// </summary>
    internal sealed class PreviewSurface : Window
    {
        private const double Gap = 8;   // from the bar and the screen's edges
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly Grid _sheet = new();
        private readonly LivePictures _pictures;
        private readonly DispatcherTimer _over = new();
        private readonly DependencyPropertyDescriptor _opacity = DependencyPropertyDescriptor.FromProperty(OpacityProperty, typeof(PreviewBox));
        private readonly WindowIcons _icons;
        private DesktopNative.Rect _area;
        private double _scale = 1;
        private bool _names, _leaving, _fresh;
        private int _turn;

        internal PreviewSurface(WindowIcons icons)
        {
            _icons = icons;
            Title = "KillerShell";
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            Content = _sheet;
            _sheet.Children.Add(Box);
            Box.CornerNeeded += (place, needed) =>
            {
                if (!IsUp) return;
                _pictures!.Cut(place, needed);
                _pictures.Draw(_sheet, _scale);
            };
            _over.Tick += (_, _) => End();

            Handle = new WindowInteropHelper(this).EnsureHandle();
            _pictures = new LivePictures(Handle, PreviewBox.Corner);
            _opacity.AddValueChanged(Box, Faded);
            DesktopNative.AddExtendedStyle(Handle, 0x80 | 0x8000000);   // no button of its own, and a click never takes the focus
            HwndSource.FromHwnd(Handle)!.AddHook((IntPtr _, int message, IntPtr _, IntPtr where, ref bool handled) =>
            {
                if (message == 0x84 && !Holds((short)where.ToInt64(), (short)(where.ToInt64() >> 16)))
                {
                    handled = true;
                    return new IntPtr(-1);   // HTTRANSPARENT: a click on the shadow is the bar's
                }
                if (message != 0x21) return IntPtr.Zero;
                handled = true;
                return new IntPtr(3);   // MA_NOACTIVATE
            });
            Closing += (_, e) =>
            {
                if (_leaving) return;
                e.Cancel = true;   // Alt+F4 puts it away, to be shown again
                Refused?.Invoke();
            };
            DesktopNative.Cloak(Handle, true);
        }

        /// <summary>Alt+F4.</summary>
        internal event Action? Refused;

        internal PreviewBox Box { get; } = new();
        internal IntPtr Handle { get; }

        /// <summary>Open, or on its way in. Not while it fades out.</summary>
        internal bool IsUp { get; private set; }
        internal bool IsFading => _over.IsEnabled;

        /// <summary>The pictures and what is painted around them, without the shadow.</summary>
        internal DesktopNative.Rect Area => _area;
        internal bool HasPointer => DesktopNative.PointerIn(_area);

        /// <summary>Its pictures are gone, and there is no list of names either.</summary>
        internal bool IsBare => !_names && !_pictures.Any;

        /// <summary>One of its windows has another size now, so its picture has the wrong shape.</summary>
        internal bool IsReshaped => _pictures.Reshaped;

        /// <summary>The pictures again where they are, each of its whole window.</summary>
        internal void Redraw() => _pictures.Draw(_sheet, _scale);

        private bool Holds(int x, int y) => x >= _area.Left && x < _area.Right && y >= _area.Top && y < _area.Bottom;

        /// <summary>Shows a button's windows. False, with nothing shown, when Windows has a picture of none of them and nobody
        /// asked for their names.</summary>
        /// <param name="asked">The button was clicked, which has to offer its windows somehow.</param>
        internal bool Fill(IReadOnlyList<OpenWindow> windows, Button button, BarShape shape, IntPtr barWindow, double widest, PreviewLook look, bool asked)
        {
            _pictures.Clear();
            _scale = DesktopNative.ScaleOf(barWindow);
            var places = windows.Select(_ => new Border()).ToList();
            if (widest > 0) for (int i = 0; i < windows.Count; i++) _pictures.Add(windows[i].Handle, places[i]);
            var sizes = places.Select((place, i) => _pictures.WindowIn(place, _scale) is var size && DesktopNative.IsUnseen(windows[i].Handle, size.Width * _scale, size.Height * _scale)
                ? new Size(0, 0) : size).ToList();   // that one is there by name
            _names = sizes.All(size => size.Width <= 0 || size.Height <= 0);
            if (_names && widest > 0 && !asked)
            {
                _pictures.Clear();
                return false;
            }

            DesktopNative.Rect bar = DesktopNative.BoundsOf(barWindow), screen = DesktopNative.ScreenOf(bar);
            var room = new Size(Math.Max(0, (screen.Width - (shape.Upright ? bar.Width : 0)) / _scale - 3 * Gap),
                Math.Max(0, (screen.Height - (shape.Upright ? 0 : bar.Height)) / _scale - 3 * Gap));
            if (!IsFading && !IsUp) DesktopNative.Cloak(Handle, true);   // until it is drawn
            if (!IsVisible) Show();
            // Onto the bar's screen before anything is measured. Coming from one with another scale, WPF makes the window that
            // much larger or smaller as it arrives.
            if (DesktopNative.ScaleOf(Handle) != _scale) DesktopNative.SetWindowPos(Handle, AlwaysOnTop, bar.Left, bar.Top, 1, 1, 0x10);
            // A list of names is nothing without the frame and the names.
            Box.Fill(windows, places, sizes, _names ? new PreviewLook(true, true) : look, widest, shape, room, _scale,
                (window, image) => _icons.Ask(window.Handle, window.App, (int)Math.Round(16 * _scale), found => Dispatcher.BeginInvoke(new Action(() => image.Source = found))));

            Box.Margin = new Thickness();
            Box.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            int wide = (int)Math.Ceiling(Math.Round(Box.DesiredSize.Width * _scale, 3)), high = (int)Math.Ceiling(Math.Round(Box.DesiredSize.Height * _scale, 3)), gap = (int)Math.Round(Gap * _scale);
            var middle = button.PointToScreen(new Point(button.ActualWidth / 2, button.ActualHeight / 2));
            int x = shape.Edge == BarEdge.Left ? bar.Right + gap : shape.Edge == BarEdge.Right ? bar.Left - gap - wide
                : Math.Max(screen.Left + gap, Math.Min(screen.Right - gap - wide, (int)middle.X - wide / 2));
            int y = shape.Edge == BarEdge.Top ? bar.Bottom + gap : shape.Edge == BarEdge.Bottom ? bar.Top - gap - high
                : Math.Max(screen.Top + gap, Math.Min(screen.Bottom - gap - high, (int)middle.Y - high / 2));
            _area = new() { Left = x, Top = y, Right = x + wide, Bottom = y + high };

            // The shadow ends at the bar and at the screen's edges. Without one there is room for the line around a picture.
            int Halo(double much, int free) => Math.Max(0, Math.Min((int)Math.Ceiling(much * _scale), free));
            var halo = TryFindResource("FlyoutShadowOpacity") is double and > 0 ? PreviewBox.Halo : new Thickness(2);
            int left = Halo(halo.Left, x - (shape.Edge == BarEdge.Left ? bar.Right : screen.Left));
            int right = Halo(halo.Right, (shape.Edge == BarEdge.Right ? bar.Left : screen.Right) - _area.Right);
            int top = Halo(halo.Top, y - (shape.Edge == BarEdge.Top ? bar.Bottom : screen.Top));
            int bottom = Halo(halo.Bottom, (shape.Edge == BarEdge.Bottom ? bar.Top : screen.Bottom) - _area.Bottom);
            bool mirrored = FlowDirection == FlowDirection.RightToLeft;
            Box.Margin = new Thickness((mirrored ? right : left) / _scale, top / _scale, (mirrored ? left : right) / _scale, bottom / _scale);
            DesktopNative.SetWindowPos(Handle, AlwaysOnTop, x - left, y - top, wide + left + right, high + top + bottom, 0x10);
            UpdateLayout();
            Box.PaintUnder();
            UpdateLayout();
            Appear();
            _pictures.Draw(_sheet, _scale);
            return true;
        }

        private void Appear()
        {
            _over.Stop();
            _turn++;
            Box.IsHitTestVisible = true;
            DesktopNative.RemoveExtendedStyle(Handle, 0x20);
            if (IsUp) return;   // its windows have changed
            IsUp = _fresh = true;
            Solid(Anim.Enabled ? 0 : 1);
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>   // once it is drawn
            {
                if (!IsUp || !_fresh) return;
                _fresh = false;
                DesktopNative.Cloak(Handle, false);
                Anim.FadeIn(Box);
            }));
        }

        /// <summary>Fades out. From here on it is out of the pointer's way.</summary>
        internal void Away()
        {
            if (!IsUp) return;
            IsUp = false;
            Box.IsHitTestVisible = false;
            DesktopNative.AddExtendedStyle(Handle, 0x20);   // WS_EX_TRANSPARENT: clicks go to what is under it
            if (_fresh || !Anim.Enabled) { End(); return; }
            int turn = ++_turn;
            // The fade's own end can fail to come, as when the screen is locked meanwhile. The clock's can't.
            _over.Interval = Anim.Length().TimeSpan + TimeSpan.FromMilliseconds(100);
            _over.Start();
            Anim.FadeOut(Box, () => { if (turn == _turn) End(); });
        }

        /// <summary>Nothing left, at once.</summary>
        internal void End()
        {
            _over.Stop();
            _turn++;
            IsUp = _fresh = false;
            DesktopNative.Cloak(Handle, true);
            Solid(0);
            _pictures.Clear();
            Box.Clear();
            _area = default;
        }

        /// <summary>Out of sight once more, whatever has brought it back.</summary>
        internal void KeepAway()
        {
            if (!IsUp && !IsFading && !DesktopNative.IsCloaked(Handle)) End();
        }

        /// <summary>Closes it for good.</summary>
        internal void Leave()
        {
            End();
            _leaving = true;
            _opacity.RemoveValueChanged(Box, Faded);
            Close();
        }

        private void Solid(double opacity)
        {
            Box.BeginAnimation(OpacityProperty, null);
            Box.Opacity = opacity;
            _pictures.Fade(opacity);
        }

        private void Faded(object? sender, EventArgs e) => _pictures.Fade(Box.Opacity);
    }
}
