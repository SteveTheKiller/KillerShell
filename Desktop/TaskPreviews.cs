using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// When a taskbar button shows live pictures of its windows. Resting on a button opens them, and so does clicking one that
    /// has several windows. They are on a see-through window (PreviewSurface.cs). There are two of those: from one button to the
    /// next, the last pictures fade out while the new ones fade in.
    /// </summary>
    internal sealed class TaskPreviews
    {
        private readonly WindowIcons _icons;
        private readonly Func<string, string?> _saved;
        private readonly DispatcherTimer _wait = new(), _look = new() { Interval = TimeSpan.FromMilliseconds(PreviewWatch.Every) };
        private readonly PreviewWatch _watch = new();
        private readonly List<PreviewSurface> _surfaces = [];
        private readonly IntPtr _bar;
        private PreviewSurface? _up;
        private Button? _button;
        private Action? _next;
        private IReadOnlyList<OpenWindow> _windows = [];
        private BarShape _shape = null!;
        private IntPtr _before, _front;
        private bool _clicked;

        /// <param name="saved">The settings, for a test that has its own.</param>
        internal TaskPreviews(Window bar, WindowIcons icons, Func<string, string?>? saved = null)
        {
            _icons = icons;
            _saved = saved ?? App.GetSetting;
            // The bar does not own the surfaces. Windows takes a window's own ones out of sight and back along with it, so each
            // time the bar came back after a full screen app, the closed previews came back too, empty, and stayed.
            _bar = new WindowInteropHelper(bar).Handle;
            _wait.Tick += (_, _) => { _wait.Stop(); _next?.Invoke(); };
            _look.Tick += (_, _) => Look();
        }

        private void Look()
        {
            if (_up is not { } up) { _look.Stop(); return; }
            if (up.IsBare) { Close(giveBack: false); return; }   // its windows have closed or lost their pictures
            if (up.IsReshaped)
            {
                if (up.IsActive) up.Redraw();   // new ones would take the keyboard's place away
                else if (!Fill(up, _windows, asked: _clicked)) { Close(giveBack: false); return; }
            }
            var front = DesktopNative.GetForegroundWindow();   // none for a moment while it changes
            bool on = _button is { } button && IsOn(button) || up.HasPointer;
            if (_watch.IsLeft(on, up.IsActive, elsewhere: front != IntPtr.Zero && front != _front && front != up.Handle)) Close(giveBack: false);
        }

        /// <summary>One that isn't in use. With both in use, the one that is fading out has faded enough.</summary>
        private PreviewSurface Free()
        {
            if (_surfaces.FirstOrDefault(surface => !surface.IsUp && !surface.IsFading) is { } free) return free;
            if (_surfaces.Count > 1)
            {
                var last = _surfaces.First(surface => !surface.IsUp);
                last.End();
                return last;
            }
            var made = new PreviewSurface(_icons);
            made.MouseEnter += (_, _) => _wait.Stop();
            made.MouseLeave += (_, _) => { if (made == _up) PointerLeft(); };
            made.Deactivated += (_, _) => { if (made == _up && !made.IsMouseOver) Close(giveBack: false); };
            made.Refused += () => { if (made == _up) Close(giveBack: true); };
            made.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || made != _up) return;
                Close(giveBack: true);
                e.Handled = true;
            };
            made.Box.Chosen += Go;
            made.Box.Closes += window => WindowControl.Close(window.Handle);
            made.Box.Dragged += window =>
            {
                if (window == null) PointerLeft();
                else After(400, () => Go(window));
            };
            _surfaces.Add(made);
            return made;
        }

        private void Go(OpenWindow window)
        {
            Close(giveBack: false);
            WindowControl.Show(window.Handle);
        }

        /// <summary>Closes them for good, along with the bar.</summary>
        internal void Leave()
        {
            _wait.Stop();
            _look.Stop();
            _up = null;
            foreach (var surface in _surfaces) surface.Leave();
            _surfaces.Clear();
        }

        internal bool IsUp => _up != null;

        /// <summary>The pointer came to rest on a button, or left it. Once one preview is open, the next opens at once.</summary>
        internal void Rest(Button button, TaskGroup group, BarShape shape)
        {
            if (IsFor(button)) { _wait.Stop(); return; }
            if (group.Windows.Count == 0 || !PreviewSize.OpensOnRest(_saved(PreviewSize.Setting))) { Dismiss(); return; }
            After(IsUp ? 80 : 400, () => { if (IsOn(button)) Open(button, group, shape, asked: false, keyboard: false); else Dismiss(); });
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
            if (_up?.IsActive == true) return;   // the keyboard is in it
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
            else Open(button, group, shape, asked: true, keyboard);
            _clicked = true;
        }

        internal void Dismiss()
        {
            _wait.Stop();
            if (_up is { } up) Close(giveBack: up.IsActive);
        }

        /// <summary>The windows behind a button have changed while its previews are up.</summary>
        internal void Follow(Button button, TaskGroup group)
        {
            if (!IsFor(button) || group.Windows.Select(w => (w.Handle, w.Title)).SequenceEqual(_windows.Select(w => (w.Handle, w.Title)))) return;
            if (group.Windows.Count == 0 || !Fill(_up!, group.Windows, asked: _clicked)) Dismiss();
        }

        internal bool IsFor(Button button) => IsUp && _button == button;

        private bool Fill(PreviewSurface surface, IReadOnlyList<OpenWindow> windows, bool asked)
        {
            _windows = windows;
            return surface.Fill(windows,_button!, _shape, _bar, PreviewSize.Widest(_saved(PreviewSize.Setting)), PreviewLook.Of(_saved), asked);
        }

        private void Open(Button button, TaskGroup group, BarShape shape, bool asked, bool keyboard)
        {
            _wait.Stop();
            if (!button.IsVisible || group.Windows.Count == 0) return;
            var surface = IsFor(button) ? _up! : Free();
            _button = button;
            _shape = shape;
            _clicked = false;
            _front = DesktopNative.GetForegroundWindow();
            if (!Fill(surface, group.Windows, asked)) { Close(giveBack: false); return; }
            if (_up != surface) _up?.Away();
            _up = surface;
            _watch.Start();
            _look.Start();
            if (!keyboard) return;
            _before = DesktopNative.GetForegroundWindow();
            DesktopNative.SetForegroundWindow(surface.Handle);
            surface.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => surface.Box.Cells.FirstOrDefault()?.Focus()));
        }

        private void Close(bool giveBack)
        {
            _wait.Stop();
            _look.Stop();
            _up?.Away();
            _up = null;
            _button = null;
            _windows = [];
            if (giveBack) DesktopNative.SetForegroundWindow(_before);
        }

        /// <summary>Out of sight once more, unless they are open. Every other second, whatever has brought them back.</summary>
        internal void KeepAway()
        {
            foreach (var surface in _surfaces) surface.KeepAway();
        }
    }
}
