using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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
        private const int WmEnable = 0x0A, WmMouseActivate = 0x21, WmDpiChanged = 0x2E0, WmDisplayChange = 0x7E;
        private const int ToolWindowStyle = 0x80, NoActivateStyle = 0x8000000;
        private static readonly IntPtr AlwaysOnTop = new(-1);
        private static readonly int TaskbarCreated = DesktopNative.RegisterWindowMessage("TaskbarCreated");

        private readonly TaskStrip _tasks;
        private readonly BarMenu _menu;
        private readonly BarClock _clock;
        private readonly BarTray _tray;
        private readonly Launcher _launcher;
        private BarShape _shape = null!;
        private IntPtr _handle, _monitor, _before;
        private int _rows = 1;

        // A dock's gap to the edge of its screen and to the windows beside it, and the room inside its own ends. Its
        // length follows what is on it, but small losses are let go: a clock's digits aren't all one width, and the
        // whole dock would move with every second.
        private const double Float = 4, End = 4, Slack = 12;
        private readonly BarRow _row;
        private readonly Grid _layers = new();
        private double _length;

        // Hiding. The bar shrinks to a sliver instead of sliding off the edge, where the next screen would show it.
        private const double Sliver = 2;
        private readonly Border _face = new();
        private readonly DispatcherTimer _watch = new() { Interval = TimeSpan.FromMilliseconds(200) };
        private readonly Stopwatch _glide = new();
        private readonly Border _line = new() { IsHitTestVisible = false, FlowDirection = FlowDirection.LeftToRight };

        // Windows said an app fills the screen, and the bar is out of sight for one. The first timer runs meanwhile, and the
        // other one always: what else can put the bar away doesn't say so.
        private readonly DispatcherTimer _behind = new() { Interval = TimeSpan.FromMilliseconds(500) };
        private readonly DispatcherTimer _check = new() { Interval = TimeSpan.FromSeconds(2) };
        private bool _told, _under, _refused;
        private DesktopNative.Rect _put;   // where the window was put last
        private IntPtr _filler, _earlier;   // the app Windows named, and the one it named before
        private const int OnItsWay = 1500;   // what Windows names may not be in front yet
        private readonly Stopwatch _sinceTold = new();
        private DesktopNative.Rect _place;
        private double _out = 1, _from;
        private bool _wantOut = true;
        private int _idle;

        internal BarWindow(DesktopNative.Screen screen, BarShape shape, WindowIcons icons, TrayStatus status, Launcher launcher, Action<TaskGroup, TaskGroup, bool> move)
        {
            _launcher = launcher;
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

            _face.SetResourceReference(Border.BackgroundProperty, "FooterBackgroundBrush");
            ThemeMotif.SetPart(_face, MotifPart.Chrome);
            ThemeMotif.SetBaseBrush(_face, "FooterBackgroundBrush");
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            _menu = new BarMenu(launcher);
            _clock = new BarClock();
            _tray = new BarTray(status);
            _tray.Covered += Raise;
            _tasks = new TaskStrip(icons, move);
            _tasks.NeedsRows += rows =>
            {
                if (rows == _rows) return;
                _rows = _tasks.Rows = rows;
                Place();
            };
            _row = new BarRow(_tasks);
            _row.Wants += () => { if (_shape.Dock && Keep(_row.Wanted)) Fit(); };
            Take(shape);
            _layers.Children.Add(grain);
            _layers.Children.Add(_row);
            _line.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            _layers.Children.Add(_line);
            _face.Child = _layers;
            Content = _face;
            // The buttons that have a card of their own answer first.
            BarCard.OnRightClick(_face, at => OpenOptions(at is { } point ? (_shape.Upright ? point.Y : point.X) : 0));
            MouseEnter += (_, _) => Reveal();
            DragEnter += (_, _) => Reveal();
            Activated += (_, _) => Reveal();
            AllowDrop = true;
            // A file, folder or shortcut from anywhere, or an app from the KillerShell menu, dropped on the bar is
            // pinned there. A drop on a window's button stays that button's (TaskStrip).
            DragOver += (_, e) =>
            {
                e.Effects = TaskPins.CanTake(e.Data) ? DragDropEffects.Link : DragDropEffects.None;
                e.Handled = true;
            };
            Drop += (_, e) =>
            {
                var pins = DroppedPins(e.Data);
                if (pins.Count > 0) App.SetSetting(TaskPins.Setting, TaskPins.Add(App.GetSetting(TaskPins.Setting), pins));
                e.Handled = true;
            };
            _watch.Tick += (_, _) => Watch();
            _behind.Tick += (_, _) => MakeWay();
            _check.Tick += (_, _) => StayOnTop();

            // The arrows and Tab go round the bar, and Escape goes back to where the keyboard was.
            KeyboardNavigation.SetDirectionalNavigation(_row, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabNavigation(_row, KeyboardNavigationMode.Cycle);
            PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape) return;
                DesktopNative.SetForegroundWindow(_before);
                e.Handled = true;
            };

            SourceInitialized += (_, _) => Claim();
            Closing += (_, e) => e.Cancel = !_leaving;   // Alt+F4 would leave the screen without its taskbar
            Closed += (_, _) => { _watch.Stop(); _behind.Stop(); _check.Stop(); CompositionTarget.Rendering -= Glide; var data = Data(); DesktopNative.SHAppBarMessage(DesktopNative.AbmRemove, ref data); };
        }

        internal string ScreenId { get; }

        private bool _leaving;

        /// <summary>Closes the bar for good, as when its screen is gone.</summary>
        internal void Leave()
        {
            _leaving = true;
            Close();
        }

        /// <summary>Puts the keyboard on the bar. Its buttons only take it while the bar has it
        /// (BarStyles.xaml), so a click never pulls it out of the window being typed in.</summary>
        internal void TakeKeyboard()
        {
            IntPtr front = DesktopNative.GetForegroundWindow();
            if (front != _handle) _before = front;
            if (_under) OutOfSight(false);   // it can't be used unseen
            DesktopNative.SetForegroundWindow(_handle);
            Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() => _menu.Focus()));
        }

        /// <summary>The whole bar, also while it is put away or on its way.</summary>
        internal DesktopNative.Rect FullPlace
            => _shape.Dock ? _shape.Segment(_place, (int)Math.Ceiling((_length + 2 * End) * DesktopNative.ScaleOf(_handle)), Gap) : _place;

        private int Gap => (int)Math.Round(Float * DesktopNative.ScaleOf(_handle));

        /// <summary>From the screen's edges to the bar's start and its end, the way it reads. Nothing, unless it is a dock.</summary>
        internal (double Before, double After) RoomAround
        {
            get
            {
                var bar = FullPlace;
                var screen = DesktopNative.ScreenOf(bar);
                double scale = DesktopNative.ScaleOf(_handle);
                if (_shape.Upright) return ((bar.Top - screen.Top) / scale, (screen.Bottom - bar.Bottom) / scale);
                double left = (bar.Left - screen.Left) / scale, right = (screen.Right - bar.Right) / scale;
                return FlowDirection == FlowDirection.RightToLeft ? (right, left) : (left, right);
            }
        }

        /// <summary>Takes the length a dock asked for. True when that changes it.</summary>
        private bool Keep(double wanted)
        {
            if (wanted <= _length && wanted >= _length - Slack) return false;
            _length = wanted;
            return true;
        }

        /// <summary>Measures a dock now, so it is its new length before it is drawn with a new button on it.</summary>
        private bool Settle()
        {
            if (!_shape.Dock || _handle == IntPtr.Zero) return false;
            double across = _shape.Size * _rows;
            _row.Most = Math.Max(0, (_shape.Upright ? _place.Height : _place.Width) - 2 * Gap) / DesktopNative.ScaleOf(_handle) - 2 * End;
            _row.InvalidateMeasure();
            _row.Measure(_shape.Upright ? new Size(across, double.PositiveInfinity) : new Size(double.PositiveInfinity, across));
            _layers.InvalidateMeasure();   // which measures the row again, for the length it gets
            return Keep(_row.Wanted);
        }

        internal void ToggleMenu()
        {
            Reveal();
            _menu.Toggle();
        }

        internal void ShowStarts()
        {
            _tasks.ShowStarts();
            StartSign.SetIsOn(_menu, Starts.Now.FromMenu);
        }

        /// <summary>Says that something from the KillerShell menu couldn't be opened, on the button of that menu.</summary>
        internal void NotOpened(string name)
        {
            Reveal();
            BarCard.Open(_menu, _shape, _ => TaskCard.NotOpened(name, null));
        }

        /// <summary>The bar's own card, starting this far along it.</summary>
        internal void OpenOptions(double along)
            => BarCard.Open(_face, _shape, opened => TrayMenus.Taskbar(opened, _shape, (setting, value) => App.SetSetting(BarShape.SavedAs(App.GetSetting, setting, ScreenId), value)),
                along: Math.Max(0, Math.Min(_shape.Upright ? _face.ActualHeight : _face.ActualWidth, along)));

        /// <param name="opensMenu">The Windows key opens the menu, which its button says.</param>
        internal void ShowKeys(bool opensMenu) => _menu.ToolTip = opensMenu ? "KillerShell (Win)" : "KillerShell";

        internal void ShowTray(bool shown)
        {
            _tray.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
            _tray.Refresh();
        }

        /// <summary>The windows on this bar's screen, or on every one, and the pinned programs.</summary>
        /// <summary>What a drag would pin: the KillerShell menu's app, or each file and folder that is there.</summary>
        private static IReadOnlyList<TaskApp> DroppedPins(IDataObject data)
        {
            try
            {
                if (data.GetDataPresent(TaskPins.DragFormat) && data.GetData(TaskPins.DragFormat) is string pin) return TaskPins.Load(pin);
                if (data.GetData(DataFormats.FileDrop) is not string[] files) return [];
                return [.. files.Where(file => System.IO.File.Exists(file) || System.IO.Directory.Exists(file))
                    .Select(file => TaskPins.FromFile(file, System.IO.Directory.Exists(file), Services.ShortcutTarget.RawPath, Described))];
            }
            catch (Exception error) when (error is COMException or System.IO.IOException or UnauthorizedAccessException) { return []; }
        }

        private static string Described(string program)
        {
            try { return FileVersionInfo.GetVersionInfo(program).FileDescription?.Trim() ?? ""; }
            catch (System.IO.IOException) { return ""; }
        }

        internal void ShowWindows(IOpenWindows open, bool everywhere, bool grouped, IReadOnlyList<TaskApp> pins, IReadOnlyList<string> order)
        {
            _tasks.Show(TaskOrder.Apply(TaskGroups.Of([.. open.Windows.Where(w => everywhere || w.Screen == _monitor)], grouped, pins), order), open.InFront);
            if (Settle()) Fit();
            if (_shape.Hides && _tasks.Busy) Reveal();   // a window wants attention
        }

        private void Claim()
        {
            _handle = new WindowInteropHelper(this).Handle;
            DesktopNative.AddExtendedStyle(_handle, ToolWindowStyle | NoActivateStyle);
            HwndSource.FromHwnd(_handle)!.AddHook(Hook);
            Register();
            _check.Start();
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

        internal void RefreshIcons() => _tasks.RefreshIcons();

        private void Take(BarShape shape)
        {
            _shape = shape;
            SetValue(UprightProperty, shape.Upright);
            _line.BorderThickness = shape.Edge switch   // on the side the windows are on, or all around a dock
            {
                _ when shape.Dock => new Thickness(1),
                BarEdge.Left => new Thickness(0, 0, 1, 0),
                BarEdge.Top => new Thickness(0, 0, 0, 1),
                BarEdge.Right => new Thickness(1, 0, 0, 0),
                _ => new Thickness(0, 1, 0, 0),
            };
            _row.Put(shape.Parts.Select(part => part switch
            {
                BarPart.Start => (UIElement)_menu,
                BarPart.Tray => _tray,
                BarPart.Clock => _clock,
                _ => _tasks,
            }).ToList(), shape.Upright);
            _row.Margin = !shape.Dock ? new Thickness() : shape.Upright ? new Thickness(0, End, 0, End) : new Thickness(End, 0, End, 0);
            _row.Most = double.NaN;   // until Settle knows the screen
            _length = 0;
            _menu.Shape = _tasks.Shape = _tray.Shape = _clock.Shape = shape;
            _wantOut = true;
            _out = 1;
            _idle = 0;
            CompositionTarget.Rendering -= Glide;
            _watch.IsEnabled = shape.Hides;
        }

        /// <summary>Puts the bar where it belongs after another window came to the front, and every other second besides: out
        /// of the way of an app that fills the screen, and else above all windows, the Windows taskbar included.</summary>
        internal void StayOnTop()
        {
            MakeWay();
            Mend();
            _tasks.KeepPreviewsAway();
            if (BarOrder.IsUnderWindowsTaskbar(_handle)) Raise();
        }

        /// <summary>Puts the bar right when something hid it, moved it or put it behind the other windows, and writes down
        /// what was wrong. Windows can take the call that raises it and still leave it where it is. Then the bar can at least
        /// be in front of KillerShell's desktop, which covers all of the screen.</summary>
        private void Mend()
        {
            if (_under) return;
            if (!DesktopNative.IsShown(_handle))
            {
                BarLog.Note("something hid the bar", _handle);
                DesktopNative.ShowWindow(_handle, 4);   // SW_SHOWNOACTIVATE
            }
            if (!DesktopNative.BoundsOf(_handle).Equals(_put))
            {
                BarLog.Note("something moved the bar", _handle);
                Fit();
            }
            if (!DesktopNative.IsOnTop(_handle))
            {
                bool first = !_refused;
                if (first) BarLog.Note("something put the bar behind other windows", _handle);
                string raised = TryToRaise();
                if (_refused && first)
                {
                    DesktopNative.TakeTurn();
                    raised += ", and as the program in use " + TryToRaise();
                }
                if (_refused) Desks.GoBehind(_handle);
                if (first) BarLog.Note("raising it was " + raised, _handle);
            }
            else if (_refused)
            {
                _refused = false;
                BarLog.Note("the bar is on top again", _handle);
            }
        }

        private string TryToRaise()
        {
            bool taken = DesktopNative.SetWindowPos(_handle, AlwaysOnTop, 0, 0, 0, 0, 0x13);
            int error = Marshal.GetLastWin32Error();
            _refused = !DesktopNative.IsOnTop(_handle);
            return (taken ? "accepted" : "refused with error " + error) + (_refused ? " without effect" : "");
        }

        private void Raise()
        {
            if (!_under) DesktopNative.SetWindowPos(_handle, AlwaysOnTop, 0, 0, 0, 0, 0x13);
        }

        /// <summary>Goes out of sight while the app in front fills the screen, and comes back after. It keeps its place above all
        /// windows meanwhile, because a bar that gives it up doesn't always get it back.</summary>
        private void MakeWay()
        {
            var screen = DesktopNative.ScreenOf(_place);
            var filler = _told ? BarOrder.Filler(screen) : IntPtr.Zero;
            // Windows doesn't always say when the app it named is gone. Once its window no longer fills the screen it is,
            // even if another window such as a remote desktop covers the screen as well. The app named before it may still be there.
            if (_filler != IntPtr.Zero && !BarOrder.Fills(_filler, screen))
            {
                _filler = _earlier != IntPtr.Zero && BarOrder.Fills(_earlier, screen) ? _earlier : IntPtr.Zero;
                _earlier = IntPtr.Zero;
                _told = _filler != IntPtr.Zero;
            }
            else if (filler != IntPtr.Zero && (_filler == IntPtr.Zero || _sinceTold.ElapsedMilliseconds < OnItsWay)) _filler = filler;
            if (!_told) _filler = _earlier = IntPtr.Zero;
            bool under = _told && filler != IntPtr.Zero;
            _behind.IsEnabled = under;
            bool changed = under != _under, unseen = under && !IsActive;   // with the keyboard on it, it is in use
            _under = under;
            if (unseen != DesktopNative.IsCloaked(_handle)) OutOfSight(unseen);
            if (changed) BarLog.Note(under ? "out of the way of an app that fills the screen" : "back", _handle, filler);
        }

        /// <summary>Puts the bar out of sight with its previews, or brings it back. Its closed previews are put away once more
        /// then, because taskbar.log has them in sight each time the bar came back.</summary>
        internal void OutOfSight(bool away)
        {
            if (away) _tasks.ClosePreviews();
            DesktopNative.Cloak(_handle, away);
            if (!away) _tasks.KeepPreviewsAway();
        }

        private void Reveal()
        {
            _idle = 0;
            if (!_shape.Hides) return;
            _watch.Start();
            Go(true);
        }

        /// <summary>Puts the bar away once nothing has needed it for a moment.</summary>
        private void Watch()
        {
            if (IsMouseOver || InGap() || IsActive || _tasks.Busy || _launcher.IsUp) { _idle = 0; return; }
            if (++_idle < 3) return;
            _watch.Stop();
            Go(false);
        }

        /// <summary>The pointer is against the edge of the screen, where it brought a dock out, and in the gap under it.</summary>
        private bool InGap() => _shape.Dock && DesktopNative.PointerIn(ToEdge(FullPlace, Gap, keep: true));

        /// <summary>A dock's place moved this much nearer the edge it is on, or reaching that much further to it.</summary>
        private DesktopNative.Rect ToEdge(DesktopNative.Rect place, int by, bool keep)
        {
            switch (_shape.Edge)
            {
                case BarEdge.Left: place.Left -= by; if (!keep) place.Right -= by; break;
                case BarEdge.Top: place.Top -= by; if (!keep) place.Bottom -= by; break;
                case BarEdge.Right: place.Right += by; if (!keep) place.Left += by; break;
                default: place.Bottom += by; if (!keep) place.Top += by; break;
            }
            return place;
        }

        private void Go(bool wantOut)
        {
            if (_wantOut == wantOut) return;
            _wantOut = wantOut;
            _from = _out;
            _glide.Restart();
            CompositionTarget.Rendering -= Glide;
            CompositionTarget.Rendering += Glide;
        }

        private void Glide(object? sender, EventArgs e)
        {
            double done = Services.Motion.Slides ? Math.Min(1, _glide.Elapsed.TotalMilliseconds * Controls.Anim.Speed / Controls.Anim.SlideMs) : 1;
            double target = _wantOut ? 1 : 0;
            _out = _from + (target - _from) * (1 - Math.Pow(1 - done, 3));
            if (done >= 1) { _out = target; CompositionTarget.Rendering -= Glide; }
            Fit();
        }

        /// <summary>The window at as much of the bar's thickness as is out. The bar itself keeps its size and stays at
        /// the side that moves, so it comes in from the edge.</summary>
        private void Fit()
        {
            double scale = DesktopNative.ScaleOf(_handle);
            var place = FullPlace;
            int full = _shape.Upright ? place.Width : place.Height, sliver = (int)Math.Round(Sliver * scale);
            if (_shape.Dock) place = ToEdge(place, (int)Math.Round(Gap * (1 - _out)), keep: false);   // put away, it is at the edge
            var bounds = _shape.Strip(place, (int)Math.Round(sliver + (full - sliver) * _out));
            bool away = _shape.Hides && _out < 1;
            _face.Width = away && _shape.Upright ? full / scale : double.NaN;
            _face.Height = away && !_shape.Upright ? full / scale : double.NaN;
            bool mirrored = FlowDirection == FlowDirection.RightToLeft;
            _face.HorizontalAlignment = !away || !_shape.Upright ? HorizontalAlignment.Stretch
                : _shape.Edge == BarEdge.Left == mirrored ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            _face.VerticalAlignment = !away || _shape.Upright ? VerticalAlignment.Stretch
                : _shape.Edge == BarEdge.Top ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, bounds.Left, bounds.Top, bounds.Width, bounds.Height, 0x14);   // order kept
            _put = DesktopNative.BoundsOf(_handle);
            if (!OwnCorners) return;
            int radius = (int)Math.Round(Radius * scale);
            if (radius == 0 && !_cut) return;
            DesktopNative.CutCorners(_handle, bounds.Width, bounds.Height, radius);
            _cut = radius > 0;
        }

        // A dock's corners are the theme's. Windows rounds them where it can, with an edge of its own (DwmChrome.cs).
        private static readonly bool OwnCorners = Launcher.DrawsOwnFrame(GraphicsHardware.Present, DesktopNative.IsWindows11);
        private bool _cut;

        private double Radius => _shape.Dock && TryFindResource("FlyoutCornerRadius") is CornerRadius corner ? corner.TopLeft : 0;

        private void DrawEdge()
        {
            bool rounded = Radius > 0;
            _line.CornerRadius = new CornerRadius(OwnCorners ? Radius : 0);
            _line.Visibility = rounded && !OwnCorners ? Visibility.Collapsed : Visibility.Visible;
            if (OwnCorners) return;
            DwmChrome.SetRoundedCorners(this, rounded);
            if (rounded) DwmChrome.SetThemeBorder(this);
        }

        /// <summary>Asks Windows for the edge and moves there. Windows moves the bar in past its own
        /// taskbar when both are on one edge. Asking for another edge gives the old one back.</summary>
        private void Place()
        {
            var screen = DesktopNative.Screens().FirstOrDefault(s => s.Id == ScreenId);
            if (screen == null || _handle == IntPtr.Zero) return;   // unplugged; Bars.cs is about to close this one
            _monitor = screen.Handle;
            int thickness = (int)Math.Round(_shape.Size * _rows * DesktopNative.ScaleOf(_handle)) + (_shape.Dock ? 2 * Gap : 0);
            var data = Data();
            data.Bounds = _shape.Strip(screen.Bounds, thickness);
            DesktopNative.SHAppBarMessage(DesktopNative.AbmQueryPos, ref data);
            _place = data.Bounds = _shape.Strip(data.Bounds, thickness);
            if (_shape.Hides) data.Bounds = _shape.Strip(data.Bounds, 0);   // claims nothing, but still hears about full screen
            DesktopNative.SHAppBarMessage(DesktopNative.AbmSetPos, ref data);
            if (!_shape.Hides) _place = data.Bounds;
            Raise();
            Settle();
            DrawEdge();
            Fit();
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            switch (message)
            {
                case WmMouseActivate:
                    handled = true;
                    return new IntPtr(3);   // MA_NOACTIVATE: the click still arrives
                case WmEnable when wParam == IntPtr.Zero:
                    // A dialog of the desktop turns off every other window in this program, and the taskbar has to go on working.
                    Dispatcher.BeginInvoke(new Action(() => DesktopNative.EnableWindow(_handle, true)));
                    break;
                case WmDpiChanged:
                case WmDisplayChange:
                    Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() => { Place(); _tasks.RefreshIcons(); }));
                    break;
                case AppBarMessage when wParam.ToInt32() == DesktopNative.AbnPosChanged:
                    Place();
                    break;
                case AppBarMessage when wParam.ToInt32() == DesktopNative.AbnFullScreenApp:
                    _told = lParam != IntPtr.Zero;
                    if (_filler != IntPtr.Zero) _earlier = _filler;
                    _filler = IntPtr.Zero;   // a new app, or none
                    _sinceTold.Restart();
                    MakeWay();
                    if (_told) _behind.Start();   // the app may still be on its way to the front
                    else Raise();
                    break;
            }
            if (message == TaskbarCreated)
            {
                Register();   // Explorer restarted and forgot every claimed edge
                Bars.FollowWindowsTaskbar();
                BarOrder.FollowExplorer();
            }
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
