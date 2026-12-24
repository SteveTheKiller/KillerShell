using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Threading;
using KillerFamily.Controls;
using KillerShell.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The KillerShell menu: every app on the computer, the pinned ones, KillerShell's own tools, and one box that
    /// searches them. The keyboard stays in the box while the arrows move through the list. What is listed and how it
    /// ranks is LauncherList. It opens beside the bar, or in the middle of the screen (LauncherCenter.cs).
    /// </summary>
    internal sealed partial class Launcher : Window
    {
        private const double Gap = 8, Wide = 640, High = 660, ListWidth = 290;
        private const int RowIcon = 20, TileIcon = 32;
        private static readonly IntPtr AlwaysOnTop = new(-1);

        private readonly InstalledApps _apps;
        private readonly Func<string, string?> _saved;
        private readonly Action<string, string> _save;
        private readonly WindowIcons _icons = new();   // its own, so a long scroll can't hold up the bar's
        private readonly Dictionary<(string Id, int Pixels), ImageSource?> _found = [];
        private readonly IntPtr _handle;

        private readonly Border _root = new() { BorderThickness = new Thickness(1) };
        private readonly TextBox _box = new();
        private readonly TextBlock _announcer = new() { Width = 0, Height = 0, Opacity = 0, IsHitTestVisible = false };
        private readonly ListBox _list = new();
        private readonly StackPanel _right = new();
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal };
        private IReadOnlyList<LauncherTool> _tools = [];
        private IReadOnlyList<InstalledApp> _connections = [];
        private IntPtr _before;
        private double _scale = 1;

        internal Launcher(InstalledApps apps, Func<string, string?> saved, Action<string, string> save, LauncherSources? sources = null)
        {
            _apps = apps;
            _saved = saved;
            _save = save;
            _sources = sources ?? new LauncherSources();
            Title = "KillerShell";
            Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("pack://application:,,,/Desktop/LauncherStyles.xaml") });
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            ShowActivated = false;
            UseLayoutRounding = true;
            SnapsToDevicePixels = true;
            AutomationProperties.SetAutomationId(this, "Launcher");

            // The family dialog's look, as App Settings: the wordmark over the window's background, and panes on it.
            SetResourceReference(BackgroundProperty, "BackgroundBrush");
            _root.SetResourceReference(Border.BackgroundProperty, "BackgroundBrush");
            _root.SetResourceReference(Border.BorderBrushProperty, "MenuBorderBrush");
            ThemeMotif.SetBaseBrush(_root, "BackgroundBrush");
            ThemeMotif.SetPart(_root, MotifPart.Popup);
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");

            _box.FontSize = 13;
            _box.Height = 32;
            _box.SetResourceReference(Control.FontFamilyProperty, "UiFont");
            AutomationProperties.SetAutomationId(_box, "LauncherSearch");
            AutomationProperties.SetLiveSetting(_announcer, AutomationLiveSetting.Polite);
            _box.TextChanged += (_, _) => ShowRows();
            _list.SetResourceReference(StyleProperty, "LauncherList");
            AutomationProperties.SetAutomationId(_list, "LauncherList");
            _list.PreviewMouseMove += (_, e) => { if (RowUnder(e.OriginalSource) is { } row) _list.SelectedItem = row; };
            _list.PreviewMouseLeftButtonDown += (_, e) =>
            {
                e.Handled = RowUnder(e.OriginalSource) != null;   // the box keeps the keyboard
                _pressedApp = RowUnder(e.OriginalSource)?.Row.App;
                _dragged = false;
                _pressedAt = e.GetPosition(this);
            };
            _list.PreviewMouseMove += (_, e) => DragOut(e);
            _list.PreviewMouseLeftButtonUp += (_, e) =>
            {
                bool dragged = _dragged;
                _pressedApp = null;
                _dragged = false;
                if (!dragged && RowUnder(e.OriginalSource) is { } row) Open(row.Row);
            };
            _list.PreviewMouseRightButtonUp += (_, e) =>
            {
                if (RowUnder(e.OriginalSource) is not { Row.App: { } app }) return;
                OpenCard(app, _list, keyboard: false, default);
                e.Handled = true;
            };

            var title = new DockPanel { Margin = new Thickness(Gap, Gap, Gap, 0) };
            DockPanel.SetDock(_buttons, Dock.Right);
            title.Children.Add(_buttons);
            BuildRail();
            DockPanel.SetDock(_rail, Dock.Right);
            title.Children.Add(_rail);
            title.Children.Add(new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center, ContentTemplate = (DataTemplate)Resources["LauncherTitle"], Content = BarMenu.Artwork() });
            var top = new Grid { Margin = new Thickness(Gap, Gap, Gap, 0) };
            top.Children.Add(_announcer);
            top.Children.Add(_box);
            var right = new ScrollViewer { Content = _right, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(4) };
            KeyboardNavigation.SetDirectionalNavigation(_right, KeyboardNavigationMode.Contained);
            var left = new Grid { Margin = new Thickness(4) };
            left.Children.Add(_list);
            var body = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            DockPanel.SetDock(top, Dock.Top);
            _listPane = Pane(left);
            _tilePane = Pane(right);
            _tilePane.Margin = new Thickness(Gap);
            var panes = new Grid();
            panes.ColumnDefinitions.Add(_listColumn);
            panes.ColumnDefinitions.Add(_tileColumn);
            System.Windows.Controls.Grid.SetColumn(_tilePane, 1);
            panes.Children.Add(_listPane);
            panes.Children.Add(_tilePane);
            ShowPanes();
            body.Children.Add(title);
            body.Children.Add(top);
            body.Children.Add(panes);
            KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetTabIndex(_box, 0);
            KeyboardNavigation.SetTabIndex(_buttons, 1);
            KeyboardNavigation.SetTabNavigation(_buttons, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabNavigation(_rail, KeyboardNavigationMode.Local);   // after the tiles
            KeyboardNavigation.SetDirectionalNavigation(_rail, KeyboardNavigationMode.Contained);
            var layers = new Grid();
            layers.Children.Add(grain);
            layers.Children.Add(body);
            _root.Child = layers;
            Content = _root;
            if (_ownFrame)
            {
                // Windows won't round or shade this window here, so it draws both itself: a see-through
                // window with the menu inset by the shadow's room, its corners clipped to the theme's.
                AllowsTransparency = true;
                Background = Brushes.Transparent;
                _root.Margin = new Thickness(Shade);
                _root.Effect = new DropShadowEffect { BlurRadius = 16, ShadowDepth = 3, Direction = 270, Opacity = 0.55, Color = Colors.Black };
            }
            layers.SizeChanged += (_, _) => ClipCorners(layers);

            PreviewKeyDown += (_, e) => e.Handled = Press(e);
            PreviewTextInput += (_, e) =>
            {
                // Typing on a tile searches, as it does everywhere else here.
                if (_box.IsKeyboardFocused || string.IsNullOrWhiteSpace(e.Text) || char.IsControl(e.Text[0])) return;
                _box.Focus();
                _box.Text += e.Text;
                _box.CaretIndex = _box.Text.Length;
                e.Handled = true;
            };
            Deactivated += (_, _) => Dismiss(giveBack: false);
            // Alt+F4 puts it away. It is made once and opened again and again.
            Closing += (_, e) => { if (!_leaving) { e.Cancel = true; Dismiss(giveBack: true); } };
            _apps.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsUp) { ShowRows(); ShowTiles(); } }));
            _seek.Tick += (_, _) => SeekFiles();
            LookForRecentFiles();

            _handle = new WindowInteropHelper(this).EnsureHandle();
            DesktopNative.AddExtendedStyle(_handle, 0x80);   // no button of its own, and not in Alt+Tab
            DesktopNative.Cloak(_handle, true);
            Closed += (_, _) => _icons.Dispose();
        }

        /// <summary>The room the drawn shadow takes around the menu, in device-independent pixels.</summary>
        private const double Shade = 12;

        private readonly bool _ownFrame = DrawsOwnFrame(GraphicsHardware.Present, DesktopNative.IsWindows11);

        /// <summary>Windows rounds a window and shades it only on Windows 11 with graphics hardware. In a
        /// virtual machine or on Windows 10 the menu would be a flat square box, so it draws its own.</summary>
        internal static bool DrawsOwnFrame(bool graphicsHardware, bool windows11) => !graphicsHardware || !windows11;

        /// <summary>The window around a menu that draws its own shadow: the shadow's room on each side, cut back at the
        /// edges of the free area (the screen beside the bar) so the window never runs off the screen or over the bar.
        /// Room gives what is left on each side, in pixels.</summary>
        internal static (DesktopNative.Rect Window, DesktopNative.Rect Room) ShadowRoom(DesktopNative.Rect menu, int shade, DesktopNative.Rect free)
        {
            var window = new DesktopNative.Rect
            {
                Left = Math.Max(free.Left, menu.Left - shade), Top = Math.Max(free.Top, menu.Top - shade),
                Right = Math.Min(free.Right, menu.Right + shade), Bottom = Math.Min(free.Bottom, menu.Bottom + shade),
            };
            var room = new DesktopNative.Rect
            {
                Left = menu.Left - window.Left, Top = menu.Top - window.Top,
                Right = window.Right - menu.Right, Bottom = window.Bottom - menu.Bottom,
            };
            return (window, room);
        }

        private double Radius => TryFindResource("FlyoutCornerRadius") is CornerRadius r ? CornerFor(r.TopLeft) : 0;

        /// <summary>The corner Windows gives a window. The theme only says whether there is one, because its own is for
        /// small cards, and on something as big as the menu that looks square.</summary>
        internal static double CornerFor(double theme) => theme > 0 ? 8 : 0;

        private void ClipCorners(FrameworkElement layers)
        {
            double inner = Math.Max(0, Radius - 1);
            layers.Clip = new RectangleGeometry(new Rect(0, 0, layers.ActualWidth, layers.ActualHeight), inner, inner);
        }

        /// <summary>One of the dialog's panes: its face, edge and shadow, with the grain and ink on it.</summary>
        private static Border Pane(UIElement content)
        {
            var grain = new Border { IsHitTestVisible = false };
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            var face = new Grid();
            face.SetResourceReference(System.Windows.Controls.Panel.BackgroundProperty, "ContentPaneBrush");
            ThemeMotif.SetPart(face, MotifPart.Window);
            ThemeMotif.SetBaseBrush(face, "ContentPaneBrush");
            face.Children.Add(grain);
            face.Children.Add(content);
            var pane = new Border { BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(6), Child = face };
            pane.SetResourceReference(Border.BorderBrushProperty, "PaneEdgeBrush");
            pane.SetResourceReference(EffectProperty, "PaneShadowEffect");
            return pane;
        }

        internal bool IsUp { get; private set; }

        private bool _leaving;

        /// <summary>Closes it for good.</summary>
        internal void Leave()
        {
            _leaving = true;
            Close();
        }

        internal void Toggle(Button button, BarShape shape)
        {
            if (IsUp) Dismiss(giveBack: true);
            else if (Centers) OpenCenter(DesktopNative.ScreenOf(((BarWindow)GetWindow(button)).FullPlace));
            else Open(button, shape);
        }

        /// <summary>Where the menu starts along the bar: where its button does, or ending there when the button comes after
        /// the apps, and always a gap inside the room it has.</summary>
        internal static int Along(int start, int end, int length, bool atEnd, int from, int to, int gap)
            => Math.Max(from + gap, Math.Min(to - gap - length, atEnd ? end - length : start));

        /// <summary>Opens beside the bar, starting where its KillerShell button does.</summary>
        internal void Open(Button button, BarShape shape)
        {
            var bar = ((BarWindow)GetWindow(button)).FullPlace;
            var screen = DesktopNative.ScreenOf(bar);
            Prepare(screen, center: false);
            int gap = (int)Math.Round(Gap * _scale);
            int wide = Math.Min((int)Math.Round(Wide * _scale), screen.Width - 2 * gap - (shape.Upright ? bar.Width : 0));
            int high = Math.Min((int)Math.Round(High * _scale), screen.Height - 2 * gap - (shape.Upright ? 0 : bar.Height));
            // A mirrored button's own start is its right side. A dock can be shorter than the menu, which has the whole screen then.
            Point one = button.PointToScreen(new Point()), two = button.PointToScreen(new Point(button.ActualWidth, button.ActualHeight));
            bool atEnd = shape.AtEnd(BarPart.Start), mirrored = button.FlowDirection == FlowDirection.RightToLeft;
            var along = shape.Dock ? screen : bar;
            int x = shape.Edge == BarEdge.Left ? bar.Right + gap : shape.Edge == BarEdge.Right ? bar.Left - gap - wide
                : Along((int)Math.Min(one.X, two.X), (int)Math.Max(one.X, two.X), wide, atEnd != mirrored, along.Left, along.Right, gap);
            int y = shape.Edge == BarEdge.Top ? bar.Bottom + gap : shape.Edge == BarEdge.Bottom ? bar.Top - gap - high
                : Along((int)one.Y, (int)two.Y, high, atEnd, along.Top, along.Bottom, gap);
            // A drawn shadow's room stays on the screen and off the bar.
            var free = screen;
            if (shape.Edge == BarEdge.Left) free.Left = bar.Right;
            else if (shape.Edge == BarEdge.Right) free.Right = bar.Left;
            else if (shape.Edge == BarEdge.Top) free.Top = bar.Bottom;
            else free.Bottom = bar.Top;
            // It rises out of the bar it belongs to, from whichever edge that is.
            Appear(new DesktopNative.Rect { Left = x, Top = y, Right = x + wide, Bottom = y + high }, free, shape.Edge);
        }

        /// <summary>Fills the menu and puts it on the screen, unseen, so it has that screen's scaling before it is measured.</summary>
        private void Prepare(DesktopNative.Rect screen, bool center)
        {
            _before = DesktopNative.GetForegroundWindow();
            _apps.Refresh();
            if (!IsVisible) Show();
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, screen.Left, screen.Top, 0, 0, 0x11);
            _scale = DesktopNative.ScaleOf(_handle);
            DwmChrome.SetRoundedCorners(this, Radius > 0);
            Fill(screen, center);
        }

        /// <summary>Fills the menu for a screen, for its middle or beside its bar.</summary>
        internal void Fill(DesktopNative.Rect screen, bool center)
        {
            _screen = screen;
            _center = center;
            _allApps = false;
            _tools = Tools();
            ShowPanes();
            Fill();
        }

        /// <summary>Shows the menu in its place with the keyboard in the search box, sliding in from an edge.</summary>
        private void Appear(DesktopNative.Rect place, DesktopNative.Rect free, BarEdge from)
        {
            // Also where Windows cuts the corners, or the edge would stop short of each one.
            _root.CornerRadius = new CornerRadius(Radius);
            if (_root.Child is FrameworkElement layers) ClipCorners(layers);
            Settle(place, free);
            IsUp = true;
            DesktopNative.GiveKeyboardTo(_handle);
            _box.Focus();
            _root.Opacity = 0;
            Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>   // once it is drawn
            {
                if (!IsUp) return;
                DesktopNative.Cloak(_handle, false);
                const double rise = 16;
                switch (from)
                {
                    case BarEdge.Left: Controls.Anim.SlideInX(_root, -rise); break;
                    case BarEdge.Right: Controls.Anim.SlideInX(_root, rise); break;
                    case BarEdge.Top: Controls.Anim.SlideInY(_root, -rise); break;
                    default: Controls.Anim.SlideInY(_root, rise); break;
                }
            }));
        }

        /// <summary>Gives the menu its place and size, with the shadow's room around it when it draws its own.</summary>
        private void Settle(DesktopNative.Rect place, DesktopNative.Rect free)
        {
            if (_ownFrame)
            {
                DesktopNative.Rect room;
                (place, room) = ShadowRoom(place, (int)Math.Round(Shade * _scale), free);
                _root.Margin = new Thickness(room.Left / _scale, room.Top / _scale, room.Right / _scale, room.Bottom / _scale);
            }
            DesktopNative.SetWindowPos(_handle, AlwaysOnTop, place.Left, place.Top, place.Width, place.Height, 0x10);
            UpdateLayout();
        }

        /// <summary>Out of sight. The window is kept, as the previews are (TaskPreviews.cs).</summary>
        internal void Dismiss(bool giveBack)
        {
            if (!IsUp) return;
            IsUp = false;
            DesktopNative.Cloak(_handle, true);
            StopSeeking();
            _list.ItemsSource = null;
            if (giveBack) DesktopNative.SetForegroundWindow(_before);
        }

        private void Fill()
        {
            string search = Text(_center ? "Str_Launcher_SearchAll" : "Str_Launcher_Search");
            InputContentHost.SetHint(_box, search);
            AutomationProperties.SetName(_box, search);
            _buttons.Children.Clear();
            if (_center) _buttons.Children.Add(TopButton("LauncherAllApps", 0xE71D, "Str_Launcher_AllApps", _ => ShowAllApps(!_allApps)));
            var run = TopButton("LauncherRun", 0xE7AC, "Str_Run_Tile", _ => ShowRun(""));
            if (_saved(WinKeys.RunSetting) == "1") run.ToolTip += " (Win+R)";
            _buttons.Children.Add(run);
            _buttons.Children.Add(TopButton("LauncherPower", 0xE7E8, "Str_Launcher_Power", OpenPower));
            _connections = BarConnections.All(_saved);
            FillRail();
            ShowTiles();
            if (_box.Text.Length == 0) ShowRows();
            else _box.Text = "";   // which shows them
        }

        // ── The list ────────────────────────────────────────────────────────────────────────────

        private void ShowRows()
        {
            string query = _box.Text;
            IReadOnlyList<string> recent = [.. LauncherList.Recent(_saved(LauncherList.RecentSetting)), .. BarConnections.Recent(_saved)];
            bool searching = !string.IsNullOrWhiteSpace(query);
            StopSeeking();
            if (_center)
            {
                ShowPanes();
                ShowCenterRows(query, recent, searching);
                Refit();
                return;
            }
            var rows = searching ? LauncherList.Find(query, Findable, _tools, recent).ToList()
                : LauncherList.All(_apps.Now, recent, Text("Str_Launcher_Recent")).ToList();
            // Anything else may be a file, a folder or an address, which is what the Run box is for.
            if (searching && rows.Count == 0) rows.Add(KillerSearch.RunRow(Text("Str_Run_Tile"), query));
            _list.ItemsSource = rows.Select(row => new Line(this, row)).ToList();
            if (rows.Count > 0) _list.ScrollIntoView(_list.Items[0]);
            if (searching) Select(0);
        }

        /// <summary>What typing finds besides the tools. The list of all apps leaves the connections out.</summary>
        private IReadOnlyList<InstalledApp> Findable => [.. _apps.Now, .. _connections];

        /// <summary>The next row that isn't a heading, counted from here in the way the step goes.</summary>
        private void Select(int index, int step = 1)
        {
            int last = _list.Items.Count - 1;
            if (last < 0) return;
            index = Math.Max(0, Math.Min(last, index));
            while (index >= 0 && index <= last && ((Line)_list.Items[index]).Heading) index += step;
            if (index < 0 || index > last) return;
            _list.SelectedIndex = index;
            _list.ScrollIntoView(index == 1 && ((Line)_list.Items[0]).Heading ? _list.Items[0] : _list.SelectedItem);
            AutomationProperties.SetName(_announcer, ((Line)_list.SelectedItem).Name);
            (UIElementAutomationPeer.FromElement(_announcer) ?? UIElementAutomationPeer.CreatePeerForElement(_announcer))?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }

        private bool Press(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (_box.Text.Length > 0) { _box.Text = ""; _box.Focus(); }
                else if (_allApps) ShowAllApps(false);
                else Dismiss(giveBack: true);
                return true;
            }
            if (AtHome && MoveToTiles(e.Key)) return true;
            if (!_box.IsKeyboardFocused) return false;
            int page = Math.Max(1, (int)(_list.ActualHeight / 32) - 1);
            switch (e.Key)
            {
                case Key.Down: Select(_list.SelectedIndex + 1); return true;
                case Key.Up: Select(_list.SelectedIndex - 1, -1); return true;
                case Key.PageDown: Select(_list.SelectedIndex + page); return true;
                case Key.PageUp: Select(_list.SelectedIndex - page, -1); return true;
                case Key.Enter:
                    if (_list.SelectedItem is Line line) Open(line.Row, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
                    return true;
                case Key.Apps when _list.SelectedItem is Line { Row.App: { } app }:
                    var place = (_list.ItemContainerGenerator.ContainerFromItem(_list.SelectedItem) as FrameworkElement)?.TranslatePoint(new Point(40, 24), _list) ?? new Point();
                    OpenCard(app, _list, keyboard: true, new Rect(place, new Size(0, 0)));
                    return true;
            }
            return false;
        }

        private static Line? RowUnder(object source)
        {
            for (var part = source as DependencyObject; part != null; part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part))
                if (part is ListBoxItem item) return item.DataContext is Line { Heading: false } line ? line : null;
            return null;
        }

        /// <summary>One row as the list shows it. Its icon is only looked for once the row is on screen.</summary>
        internal sealed class Line(Launcher owner, LauncherRow row) : INotifyPropertyChanged
        {
            private bool _asked;
            private ImageSource? _icon;

            public event PropertyChangedEventHandler? PropertyChanged;
            public LauncherRow Row => row;
            public string Name => row.Name;
            public string? Label => BidiText.Isolate(row.Name);
            public string? Detail => row.Detail.Length == 0 ? "" : BidiText.Isolate(row.Detail);
            public bool Heading => row.Heading;
            public string Glyph => row.Tool == null ? "" : char.ConvertFromUtf32(row.Tool.Glyph);
            public ImageSource? Icon
            {
                get
                {
                    if (_asked || row.App == null && row.File.Length == 0) return _icon;
                    _asked = true;
                    if (row.App != null) owner.FindIcon(row.App, RowIcon, Found);
                    else owner.FindFileIcon(row.File, RowIcon, Found);
                    return _icon;
                }
            }

            private void Found(ImageSource? found)
            {
                _icon = found;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Icon)));
            }
        }

        private void FindIcon(InstalledApp app, int size, Action<ImageSource?> show)
        {
            // A connection has the icon of what it opens in, and the terminal has another one in 98SE.
            string target = app.Connection is { } to ? RemoteConnections.Program(to.Kind) : app.Target;
            var key = (app.Connection == null ? app.Id : target + "|" + IconCache.Look, (int)Math.Round(size * _scale));
            if (_found.TryGetValue(key, out var known)) { show(known); return; }
            _icons.Ask(IntPtr.Zero, new TaskApp(app.Id, app.Name, target), key.Item2, icon => Dispatcher.BeginInvoke(new Action(() => show(_found[key] = icon))));
        }

        // ── The tiles ───────────────────────────────────────────────────────────────────────────

        private void ShowTiles()
        {
            _right.Children.Clear();
            var pins = TaskPins.Load(_saved(LauncherList.PinsSetting))
                .Select(pin => BarConnections.OfPin(pin, _connections) ?? _apps.Now.FirstOrDefault(app => app.Id == pin.Id)).OfType<InstalledApp>().ToList();
            var family = LauncherList.Family(_apps.Now);
            if (_center) ShowWindowTiles(pins.Count, family.Count);
            var pinned = Group("Str_Launcher_Pinned");
            if (pins.Count == 0)
            {
                var hint = new TextBlock { Text = Text("Str_Launcher_PinHint"), FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(8, 4, 8, 8) };
                hint.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
                hint.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
                pinned.Children.Add(hint);
            }
            else
                pinned.Children.Add(Grid(pins.Select(app => AppTile("LauncherPin", app))));
            if (_center) ShowFileTiles();
            var connections = BarConnections.Recent(_saved).Where(id => pins.All(pin => pin.Id != id)).Select(id => _connections.FirstOrDefault(app => app.Id == id)).OfType<InstalledApp>();
            ShowGroupsBelow([.. _center ? connections : connections.Take(3)], family);   // beside the bar the pane holds three across
            if (_center)
            {
                Refit();
                return;   // the tools are along the top, and typing finds them
            }
            _right.Children.Add(Heading("KillerShell"));
            _right.Children.Add(Grid(_tools.Where(tool => tool.Glyph != 0 && !tool.Id.StartsWith("shell:", StringComparison.Ordinal))
                .Select(tool => Tile("Launcher_" + tool.Id, Symbol(tool.Glyph, 18), tool.Name, () => Open(new LauncherRow(tool.Name, Tool: tool))))));
        }

        /// <summary>The connections used last and the other Killer apps, each in one row under the rest. In the middle of the screen
        /// they stand side by side where both fit into it, under the columns above them.</summary>
        private void ShowGroupsBelow(IReadOnlyList<InstalledApp> connections, IReadOnlyList<InstalledApp> family)
        {
            (string Heading, IReadOnlyList<Button> Tiles)[] groups =
                [("Str_TabTitle_Connections", [.. connections.Select(app => AppTile("LauncherConnection", app))]), ("Killer Tools", [.. family.Select(app => AppTile("LauncherKiller", app))])];
            groups = [.. groups.Where(group => group.Tiles.Count > 0)];
            if (!_center)
            {
                foreach (var (heading, tiles) in groups) { _right.Children.Add(Heading(heading)); _right.Children.Add(Grid(tiles)); }
                return;
            }
            int above = _shares.Sum();
            int[] needed = [.. groups.Select(group => Math.Max(group.Tiles.Count, HeadingTiles(group.Heading)))];
            bool together = needed.Sum() <= Math.Max(above, KillerSearch.Narrowest);
            var rows = new Grid();
            for (int i = 0; i < groups.Length; i++)
            {
                bool last = i == groups.Length - 1;
                int wide = !together ? Math.Max(needed[i], above) : last ? Math.Max(needed.Sum(), above) - needed.Take(i).Sum() : needed[i];
                var tiles = Grid(groups[i].Tiles);
                tiles.Columns = wide;
                var group = new StackPanel { Children = { Heading(groups[i].Heading), tiles } };
                if (together) rows.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(wide, GridUnitType.Star) });
                else rows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                System.Windows.Controls.Grid.SetColumn(group, together ? i : 0);
                System.Windows.Controls.Grid.SetRow(group, together ? 0 : i);
                rows.Children.Add(group);
            }
            _right.Children.Add(rows);
        }

        private Button AppTile(string id, InstalledApp app)
        {
            var tile = PictureTile(id, app.Name, picture => FindIcon(app, TileIcon, icon => picture.Source = icon), () => Open(new LauncherRow(app.Name, app)));
            if (app.Connection is { Place.Length: > 0 } to) tile.ToolTip = to.Place;   // a removed one has none
            tile.MouseRightButtonUp += (_, e) => { OpenCard(app, tile, keyboard: false, default); e.Handled = true; };
            tile.PreviewMouseLeftButtonDown += (_, e) => { _pressedApp = app; _dragged = false; _pressedAt = e.GetPosition(this); };
            tile.PreviewMouseMove += (_, e) => DragOut(e);
            tile.PreviewMouseLeftButtonUp += (_, e) => { e.Handled = _dragged; _pressedApp = null; _dragged = false; };
            tile.KeyDown += (_, e) =>
            {
                if (e.Key != Key.Apps) return;
                OpenCard(app, tile, keyboard: true, new Rect(tile.ActualWidth / 2, tile.ActualHeight / 2, 0, 0));
                e.Handled = true;
            };
            return tile;
        }

        // An app held under the pointer, ready to drag onto the bar, and whether it went.
        private InstalledApp? _pressedApp;
        private Point _pressedAt;
        private bool _dragged;

        /// <summary>An app from the list or the tiles, pulled out far enough, drags onto the bar to pin it, and as a
        /// file into anything else that takes one.</summary>
        private void DragOut(MouseEventArgs e)
        {
            if (_pressedApp is not { } app || e.LeftButton != MouseButtonState.Pressed || _dragged) return;
            var at = e.GetPosition(this);
            if (Math.Abs(at.X - _pressedAt.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(at.Y - _pressedAt.Y) < SystemParameters.MinimumVerticalDragDistance) return;
            _dragged = true;
            var data = new DataObject(TaskPins.DragFormat, TaskPins.Save([app.OnBar]));
            if (app.Target.Length > 2 && app.Target[1] == ':' && System.IO.File.Exists(app.Target)) data.SetFileDropList(new System.Collections.Specialized.StringCollection { app.Target });
            DragDrop.DoDragDrop((DependencyObject)e.Source, data, DragDropEffects.Link | DragDropEffects.Copy);
            _pressedApp = null;
        }

        private UniformGrid Grid(IEnumerable<Button> tiles)
        {
            var grid = new UniformGrid();
            foreach (var tile in tiles) grid.Children.Add(tile);
            grid.Columns = _center ? Math.Min(_columns, grid.Children.Count) : 3;   // a long heading can be wider than its tiles
            return grid;
        }

        private static TextBlock Heading(string key)
        {
            var heading = new TextBlock { Text = key.StartsWith("Str_", StringComparison.Ordinal) ? Text(key) : key, FontSize = 11, FontWeight = FontWeights.Bold, Margin = new Thickness(8, 6, 8, 4) };
            heading.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            heading.SetResourceReference(TextBlock.ForegroundProperty, "PrimaryBrush");
            return heading;
        }

        private static TextBlock Symbol(int glyph, double size)
        {
            var symbol = new TextBlock { Text = char.ConvertFromUtf32(glyph), FontSize = size };
            symbol.SetResourceReference(StyleProperty, "LauncherGlyph");
            return symbol;
        }

        private static Button Tile(string id, FrameworkElement picture, string name, Action run)
        {
            var words = new TextBlock { Text = BidiText.Isolate(name), TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap, TextTrimming = TextTrimming.CharacterEllipsis, LineHeight = 15, LineStackingStrategy = LineStackingStrategy.BlockLineHeight, MaxHeight = 32, Margin = new Thickness(0, 6, 0, 0) };
            var content = new StackPanel();
            content.Children.Add(picture);
            content.Children.Add(words);
            var tile = new Button { Content = content, ToolTip = name, VerticalContentAlignment = VerticalAlignment.Top };
            tile.SetResourceReference(StyleProperty, "LauncherTile");
            AutomationProperties.SetName(tile, name);
            AutomationProperties.SetAutomationId(tile, id);
            tile.Click += (_, _) => run();
            return tile;
        }

        private static Button TopButton(string id, int glyph, string key, Action<Button> run)
        {
            var button = new Button { Content = Symbol(glyph, 16), ToolTip = Text(key), Width = 36, Height = 32, Padding = new Thickness(0), Margin = new Thickness(Gap / 2, 0, 0, 0), VerticalContentAlignment = VerticalAlignment.Center };
            button.SetResourceReference(StyleProperty, "LauncherTile");
            AutomationProperties.SetName(button, Text(key));
            AutomationProperties.SetAutomationId(button, id);
            button.Click += (_, _) => run(button);
            return button;
        }

        // ── Cards ───────────────────────────────────────────────────────────────────────────────

        private void OpenCard(InstalledApp app, FrameworkElement over, bool keyboard, Rect place) => CardBuilder.Open(CardOf(app), over, keyboard, place);

        internal ContextMenu CardOf(InstalledApp app)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            var picture = new Image { Width = 24, Height = 24 };
            FindIcon(app, TileIcon, icon => picture.Source = icon);
            card.Items.Add(CardBuilder.Header(app.Name, null, picture));
            CardTile Act(int glyph, string key, bool enabled, Action run, string? keys = null) => new(char.ConvertFromUtf32(glyph), Text(key), keys, run) { Enabled = enabled };
            CardTile Pin(string setting, TaskApp pinned, string pin, string unpin)
            {
                bool on = TaskPins.Load(_saved(setting)).Any(other => other.Id == pinned.Id), gone = app.Connection != null && _connections.All(one => one.Id != app.Id);
                return Act(on ? 0xE77A : 0xE718, on ? unpin : pin, on || !gone, () =>
                {
                    _save(setting, TaskPins.Toggle(_saved(setting), pinned));
                    ShowTiles();
                });
            }
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Launcher",
            [
                app.Connection != null ? [Act(0xE71B, "Str_Pc_Connect", true, () => Open(new LauncherRow(app.Name, app)), "Enter"), BarConnections.Page(() => OpenTool("connections"))] :
                [
                    Act(0xE8A7, "Str_Btn_Open", true, () => Open(new LauncherRow(app.Name, app)), "Enter"),
                    Act(0xE7EF, "Str_Menu_OpenAdmin", app.IsProgramFile, () => Open(new LauncherRow(app.Name, app), asAdministrator: true), "Ctrl+Shift+Enter"),
                    Act(0xE838, "Str_Menu_ProcOpenLocation", File.Exists(app.Target), () => OpenFolder(Path.GetDirectoryName(app.Target)!)),
                ],
                [
                    Pin(LauncherList.PinsSetting, app.InMenu, "Str_Launcher_Pin", "Str_Launcher_Unpin"),
                    Pin(TaskPins.Setting, app.OnBar, "Str_Taskbar_Pin", "Str_Taskbar_Unpin"),
                ],
            ]), new Thickness(0)));
            return card;
        }

        private void OpenPower(Button button)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            card.Items.Add(CardBuilder.Header(Text("Str_Launcher_Power")));
            CardTile Act(int glyph, PowerAction action) => new(char.ConvertFromUtf32(glyph), Text("Str_Launcher_" + action), null, () => { Dismiss(giveBack: false); Power.Do(action); });
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Power",
            [
                [Act(0xE72E, PowerAction.Lock), Act(0xF3B1, PowerAction.SignOut), Act(0xE708, PowerAction.Sleep)],
                [Act(0xE777, PowerAction.Restart), Act(0xE7E8, PowerAction.ShutDown)],
            ]), new Thickness(0)));
            CardBuilder.Open(card, button, keyboard: true, new Rect(0, button.ActualHeight, 0, 0));
        }

        // ── Opening things ──────────────────────────────────────────────────────────────────────

        private void Open(LauncherRow row, bool asAdministrator = false)
        {
            if (row.Tool?.Id == KillerSearch.Sum) { CopyAnswer(row.Tool.Arguments); return; }
            if (row.App?.Connection is { } to && BarConnections.Open(_saved, _save, to.Id, _handle) is { } why) { Refuse(row.App, why); return; }
            Dismiss(giveBack: false);
            if (row.App?.Connection != null) return;
            if (row.File.Length > 0) TaskCard.OpenFile(row.File);
            else if (row.Tool?.Id.StartsWith(KillerSearch.Power, StringComparison.Ordinal) == true)
                Power.Do((PowerAction)Enum.Parse(typeof(PowerAction), row.Tool.Id.Substring(KillerSearch.Power.Length)));
            else if (row.App is { } app)
            {
                _save(LauncherList.RecentSetting, LauncherList.Remember(_saved(LauncherList.RecentSetting), app.Id));
                if (asAdministrator && app.IsProgramFile) TaskCard.StartAsAdministrator(app.Target);
                else TaskCard.Start(new TaskApp(app.Id, app.Name, app.Target));
            }
            else if (row.Tool?.Id == "run") ShowRun(row.Tool.Arguments);
            else if (row.Tool?.Id == "start") DesktopNative.PressWindowsKey();
            else if (row.Tool is { } tool) BarMenu.Start("--new-window " + tool.Arguments);
        }

        /// <summary>The menu stays, and a card on what was pressed says why it didn't open.</summary>
        private void Refuse(InstalledApp app, string why)
        {
            var over = Keyboard.FocusedElement is Button tile && _right.IsAncestorOf(tile) ? tile
                : _list.ItemContainerGenerator.ContainerFromItem(_list.SelectedItem) as FrameworkElement ?? _box;
            CardBuilder.Open(RefusedCard(app, why), over, keyboard: true, new Rect(over.ActualWidth / 2, over.ActualHeight / 2, 0, 0));
        }

        internal ContextMenu RefusedCard(InstalledApp app, string why)
        {
            bool pinned = TaskPins.Load(_saved(LauncherList.PinsSetting)).Any(pin => pin.Id == app.Id);
            var unpin = BarConnections.Unpin("Str_Launcher_Unpin", () => { _save(LauncherList.PinsSetting, TaskPins.Toggle(_saved(LauncherList.PinsSetting), app.InMenu)); ShowTiles(); });
            return BarConnections.Refused(app.Name, why, () => OpenTool("connections"), pinned ? unpin : null);
        }

        private RunDialog? _run;

        /// <summary>The Run box, or the one that is open already.</summary>
        internal void ShowRun(string command)
        {
            Dismiss(giveBack: false);
            if (_run == null)
            {
                _run = new RunDialog(null, command) { Save = _save, WindowStartupLocation = WindowStartupLocation.CenterScreen, Topmost = true };
                _run.Closed += (_, _) => _run = null;
                _run.Show();
            }
            DesktopNative.GiveKeyboardTo(new WindowInteropHelper(_run).Handle);
        }

        /// <summary>The tools that open in a window of their own, under the names and other names the title bar's
        /// search has for them, and every terminal.</summary>
        private static IReadOnlyList<LauncherTool> Tools()
        {
            static LauncherTool Tool(string id, int glyph, string arguments, string? key = null)
            {
                var item = ToolSearchCatalog.Items.FirstOrDefault(known => known.Id == id);
                key ??= item!.LabelKey;
                return new LauncherTool(id, Text(key), Shell.MainWindow.EnglishText(key), item?.Keywords ?? "", glyph, arguments);
            }
            var shells = global::KillerShell.Terminal.TerminalProfileStore.Load().Where(profile => !profile.Hidden && !profile.Elevated)
                .Select(profile => new LauncherTool("shell:" + profile.Id, profile.Name, "Terminal " + profile.Name, "terminal console shell prompt", 0xE756,
                    "--terminal-profile " + profile.Resolve().HandoffToken()));
            return
            [
                Tool("newwindow", 0xE78B, "", "Str_Sys_NewWindow"),
                Tool("terminal", 0xE756, "--terminal-profile " + global::KillerShell.Terminal.TerminalProfileStore.Default().HandoffToken(), "Str_Ks_ScopeTerminal"),
                Tool("processes", 0xE8FD, "--processes", "Str_TabTitle_Processes"),
                Tool("performance", 0xE9D9, "--performance"),
                Tool("storage", 0xEDA2, "--storage"),
                Tool("connections", 0xE8AF, "--connections"),
                Tool("pcsettings", 0xE7F4, Shell.MainWindow.PcSettingsFlag),
                Tool("registry", 0xE74C, "--registry"),
                Tool("eventviewer", 0xE81C, "--eventviewer"),
                Tool("settings", 0xE713, "--settings", "Str_Sys_Settings"),
                Tool("start", 0xE71D, "", "Str_Taskbar_WindowsStart"),
                .. shells,
            ];
        }

        /// <summary>One of those without the menu, for a shortcut of its own.</summary>
        internal static void StartTool(string id) => BarMenu.Start("--new-window " + Tools().First(tool => tool.Id == id).Arguments);

        private static string Text(string key) => Shell.MainWindow.LocStatic(key);
    }
}
