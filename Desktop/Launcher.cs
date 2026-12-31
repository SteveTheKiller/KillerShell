using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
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
    internal sealed partial class Launcher : SearchPopup
    {
        private const double Wide = 640, High = 660, ListWidth = 290;
        private const int RowIcon = 20, TileIcon = 32;

        private readonly InstalledApps _apps;
        private readonly Func<string, string?> _saved;
        private readonly Action<string, string> _save;
        private readonly WindowIcons _icons = new();   // its own, so a long scroll can't hold up the bar's
        private readonly Dictionary<(string Id, int Pixels), ImageSource?> _found = [];

        private readonly StackPanel _right = new();
        private readonly StackPanel _buttons = new() { Orientation = Orientation.Horizontal };
        private IReadOnlyList<LauncherTool> _tools = [];
        private IReadOnlyList<InstalledApp> _connections = [];

        internal Launcher(InstalledApps apps, Func<string, string?> saved, Action<string, string> save, LauncherSources? sources = null) : base("Launcher")
        {
            _apps = apps;
            _saved = saved;
            _save = save;
            _sources = sources ?? new LauncherSources();

            Box.TextChanged += (_, _) => ShowRows();
            List.PreviewMouseLeftButtonDown += (_, e) =>
            {
                var row = RowUnder(e.OriginalSource) as Line;
                e.Handled = row != null;   // the box keeps the keyboard
                _pressedApp = row?.Row.App;
                _dragged = false;
                _pressedAt = e.GetPosition(this);
            };
            List.PreviewMouseMove += (_, e) => DragOut(e);
            List.PreviewMouseLeftButtonUp += (_, e) =>
            {
                bool dragged = _dragged;
                _pressedApp = null;
                _dragged = false;
                if (!dragged && RowUnder(e.OriginalSource) is Line row) Open(row.Row);
            };
            List.PreviewMouseRightButtonUp += (_, e) =>
            {
                if (RowUnder(e.OriginalSource) is not Line { Row.App: { } app }) return;
                OpenCard(app, List, keyboard: false, default);
                e.Handled = true;
            };

            var title = new DockPanel { Margin = new Thickness(Gap, Gap, Gap, 0) };
            DockPanel.SetDock(_buttons, Dock.Right);
            title.Children.Add(_buttons);
            BuildRail();
            DockPanel.SetDock(_rail, Dock.Right);
            title.Children.Add(_rail);
            title.Children.Add(new ContentControl { Focusable = false, VerticalAlignment = VerticalAlignment.Center, ContentTemplate = (DataTemplate)Resources["LauncherTitle"], Content = BarMenu.Artwork() });
            var right = new ScrollViewer { Content = _right, Focusable = false, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Margin = new Thickness(4) };
            KeyboardNavigation.SetDirectionalNavigation(_right, KeyboardNavigationMode.Contained);
            var left = new Grid { Margin = new Thickness(4) };
            left.Children.Add(List);
            var body = new DockPanel();
            DockPanel.SetDock(title, Dock.Top);
            DockPanel.SetDock(SearchBar, Dock.Top);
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
            body.Children.Add(SearchBar);
            body.Children.Add(panes);
            KeyboardNavigation.SetTabIndex(_buttons, 1);
            KeyboardNavigation.SetTabNavigation(_buttons, KeyboardNavigationMode.Local);
            KeyboardNavigation.SetTabNavigation(_rail, KeyboardNavigationMode.Local);   // after the tiles
            KeyboardNavigation.SetDirectionalNavigation(_rail, KeyboardNavigationMode.Contained);

            _apps.Changed += () => Dispatcher.BeginInvoke(new Action(() => { if (IsUp) { ShowRows(); ShowTiles(); } }));
            _seek.Tick += (_, _) => SeekFiles();
            LookForRecentFiles();

            Build(body);
            Closed += (_, _) => _icons.Dispose();
        }

        internal void Toggle(Button button, BarShape shape)
        {
            if (IsUp) Dismiss(giveBack: true);
            else if (Centers) OpenCenter(DesktopNative.ScreenOf(((BarWindow)GetWindow(button)).FullPlace));
            else Open(button, shape);
            if (!IsUp) return;
            OpenSign.SetLook(button, OpenSign.On);
            _opener = button;
        }

        private Button? _opener;   // the bar's button that shows this is up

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
            int gap = (int)Math.Round(Gap * Scale);
            int wide = Math.Min((int)Math.Round(Wide * Scale), screen.Width - 2 * gap - (shape.Upright ? bar.Width : 0));
            int high = Math.Min((int)Math.Round(High * Scale), screen.Height - 2 * gap - (shape.Upright ? 0 : bar.Height));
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

        /// <summary>Fills the menu and puts it on the screen, unseen.</summary>
        private void Prepare(DesktopNative.Rect screen, bool center)
        {
            _apps.Refresh();
            Bring(screen);
            Fill(screen, center);
        }

        /// <summary>Fills the menu for a screen, for its middle or beside its bar.</summary>
        internal void Fill(DesktopNative.Rect screen, bool center)
        {
            _screen = screen;
            _center = center;
            _allApps = false;
            _tools = ToolsNow();
            ShowPanes();
            Fill();
        }

        protected override void Emptied()
        {
            StopSeeking();
            if (_opener != null) OpenSign.SetLook(_opener, null);
            _opener = null;
        }

        private void Fill()
        {
            string search = Text(_center ? "Str_Launcher_SearchAll" : "Str_Launcher_Search");
            InputContentHost.SetHint(Box, search);
            AutomationProperties.SetName(Box, search);
            _buttons.Children.Clear();
            _allAppsButton = _center ? TopButton("LauncherAllApps", 0xE71D, "Str_Launcher_AllApps", _ => ShowAllApps(!_allApps)) : null;
            if (_allAppsButton != null) _buttons.Children.Add(_allAppsButton);
            var run = TopButton("LauncherRun", 0xE7AC, "Str_Run_Tile", _ => ShowRun(""));
            if (_saved(WinKeys.RunSetting) == "1") run.ToolTip += " (Win+R)";
            _buttons.Children.Add(run);
            _buttons.Children.Add(TopButton("LauncherPower", 0xE7E8, "Str_Launcher_Power", OpenPower));
            _connections = BarConnections.All(_saved);
            FillRail();
            ShowTiles();
            if (Box.Text.Length == 0) ShowRows();
            else Box.Text = "";   // which shows them
        }

        // ── The list ────────────────────────────────────────────────────────────────────────────

        private void ShowRows()
        {
            string query = Box.Text;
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
            List.ItemsSource = rows.Select(row => new Line(this, row)).ToList();
            if (rows.Count > 0) List.ScrollIntoView(List.Items[0]);
            if (searching) Select(0);
        }

        /// <summary>What typing finds besides the tools. The list of all apps leaves the connections out.</summary>
        private IReadOnlyList<InstalledApp> Findable => [.. _apps.Now, .. _connections];

        protected override bool Press(KeyEventArgs e)
        {
            if (e.Key == Key.Escape)
            {
                if (Box.Text.Length > 0) { Box.Text = ""; Box.Focus(); }
                else if (_allApps) ShowAllApps(false);
                else Dismiss(giveBack: true);
                return true;
            }
            if (AtHome && MoveToTiles(e.Key)) return true;
            if (!Box.IsKeyboardFocused) return false;
            switch (e.Key)
            {
                case Key.Enter:
                    if (List.SelectedItem is Line line) Open(line.Row, Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift));
                    return true;
                case Key.Apps when List.SelectedItem is Line { Row.App: { } app }:
                    OpenCard(app, List, keyboard: true, AtSelected());
                    return true;
                default: return Step(e.Key, 32);
            }
        }

        /// <summary>One row as the list shows it. Its icon is only looked for once the row is on screen.</summary>
        internal sealed class Line(Launcher owner, LauncherRow row) : INotifyPropertyChanged, IPopupRow
        {
            private bool _asked;
            private ImageSource? _icon;

            public event PropertyChangedEventHandler? PropertyChanged;
            public LauncherRow Row => row;
            public string Name => row.Name;
            public string? Label => BidiText.Isolate(row.Name);
            public string? Detail => row.Detail.Length == 0 ? "" : BidiText.Isolate(row.Detail);
            public bool Heading => row.Heading;
            public bool Worded => row.Heading && row.Name.Length > 1;
            public string Glyph => row.Tool?.Glyph.Text ?? "";
            public string? GlyphName => row.Tool?.Glyph.Name;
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
            var key = (app.Connection == null ? app.Id : target + "|" + IconCache.Look, (int)Math.Round(size * Scale));
            if (_found.TryGetValue(key, out var known)) { show(known); return; }
            _icons.Ask(IntPtr.Zero, new TaskApp(app.Id, app.Name, target), key.Item2, icon => Dispatcher.BeginInvoke(new Action(() => show(_found[key] = icon))));
        }

        // ── The tiles ───────────────────────────────────────────────────────────────────────────

        private void ShowTiles()
        {
            _right.Children.Clear();
            foreach (var gone in _starters.Keys.Where(button => !_rail.Children.Contains(button)).ToList()) _starters.Remove(gone);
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
            LauncherTool[] shown = [.. _tools.Where(tool => tool.Glyph.Code != 0 && !tool.Id.StartsWith("shell:", StringComparison.Ordinal))];
            var tools = Grid(shown.Select(tool => Starter(Tile("Launcher_" + tool.Id, Symbol(tool.Glyph, 18, 24), tool.Name, () => Open(new LauncherRow(tool.Name, Tool: tool))), Starts.OwnKey(tool.Arguments))));
            double longest = shown.Max(tool => LongestWord(tool.Name));
            tools.SizeChanged += (_, _) => tools.Columns = tools.ActualWidth / 3 < longest + 10 ? 2 : 3;   // with the tile's own edge
            _right.Children.Add(tools);
        }

        /// <summary>How wide the longest word on a tile is. On a tile that is narrower it would break anywhere.</summary>
        private double LongestWord(string name) => name.Split(' ', '-').Max(word =>
        {
            var alone = new TextBlock { Text = word, FontSize = 11, FontFamily = (FontFamily)FindResource("UiFont") };
            alone.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return alone.DesiredSize.Width;
        });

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

        // The tiles and rail buttons that start something, each with the name Starts knows it by.
        private readonly Dictionary<Button, string> _starters = [];

        private Button Starter(Button button, string key)
        {
            _starters[button] = key;
            StartSign.SetIsOn(button, Starts.Now.Has(key));
            return button;
        }

        /// <summary>Shows on each of them whether it is starting.</summary>
        internal void ShowStarts()
        {
            foreach (var one in _starters) StartSign.SetIsOn(one.Key, Starts.Now.Has(one.Value));
        }

        private Button AppTile(string id, InstalledApp app)
        {
            var tile = PictureTile(id, app.Name, picture => FindIcon(app, TileIcon, icon => picture.Source = icon), () => Open(new LauncherRow(app.Name, app)));
            if (app.Connection == null) Starter(tile, TaskGroups.KeyOf(app.OnBar));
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
            KillerFamily.Theming.Marker.SetEnabled(heading, true);
            return heading;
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

        // ── Cards ───────────────────────────────────────────────────────────────────────────────

        private void OpenCard(InstalledApp app, FrameworkElement over, bool keyboard, Rect place) => CardBuilder.Open(CardOf(app), over, keyboard, place);

        internal ContextMenu CardOf(InstalledApp app)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            var picture = new Controls.PixelImage { Width = 24, Height = 24 };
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
            CardTile Act(Controls.IconCode glyph, PowerAction action) => new(glyph.Text, Text("Str_Launcher_" + action), null, () => { Dismiss(giveBack: false); Power.Do(action); }) { Icon = glyph.Name };
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Power",
            [
                [Act(0xE72E, PowerAction.Lock), Act(0xF3B1, PowerAction.SignOut), Act(0xE708, PowerAction.Sleep)],
                [Act((0xE777, "restart"), PowerAction.Restart), Act(0xE7E8, PowerAction.ShutDown)],
            ]), new Thickness(0)));
            ShowOpen(card, button);
            CardBuilder.Open(card, button, keyboard: true, new Rect(0, button.ActualHeight, 0, 0));
        }

        /// <summary>The button looks on for as long as its card is open.</summary>
        private static void ShowOpen(ContextMenu card, Button button)
        {
            OpenSign.SetLook(button, OpenSign.On);
            card.Closed += (_, _) => OpenSign.SetLook(button, null);
        }

        // ── Opening things ──────────────────────────────────────────────────────────────────────

        private void Open(LauncherRow row, bool asAdministrator = false)
        {
            if (row.Tool?.Id == KillerSearch.Sum) { CopyAnswer(row.Tool.Arguments); return; }
            if (row.App?.Connection is { } to && BarConnections.Open(_saved, _save, to.Id, Handle) is { } why) { Refuse(row.App, why); return; }
            Dismiss(giveBack: false);
            if (row.App?.Connection != null) return;
            void NotOpened() => _sources.NotOpened(row.Name);
            if (row.File.Length > 0) TaskCard.OpenFile(row.File, NotOpened);
            else if (row.Tool?.Id.StartsWith(KillerSearch.Power, StringComparison.Ordinal) == true)
                Power.Do((PowerAction)Enum.Parse(typeof(PowerAction), row.Tool.Id.Substring(KillerSearch.Power.Length)));
            else if (row.App is { } app)
            {
                _save(LauncherList.RecentSetting, LauncherList.Remember(_saved(LauncherList.RecentSetting), app.Id));
                if (asAdministrator && app.IsProgramFile) TaskCard.StartAsAdministrator(app.OnBar, app.Target, NotOpened);
                else TaskCard.Start(app, NotOpened);
            }
            else if (row.Tool?.Id == "run") ShowRun(row.Tool.Arguments);
            else if (row.Tool?.Id == ClipboardTool) _sources.Clipboard?.Invoke()?.Invoke(_screen, Before);
            else if (row.Tool?.Id == "start") DesktopNative.PressWindowsKey();
            else if (row.Tool is { } tool) Starts.OpenOwn(tool.Arguments, fromMenu: true);
        }

        /// <summary>The menu stays, and a card on what was pressed says why it didn't open.</summary>
        private void Refuse(InstalledApp app, string why)
        {
            var over = Keyboard.FocusedElement is Button tile && _right.IsAncestorOf(tile) ? tile
                : List.ItemContainerGenerator.ContainerFromItem(List.SelectedItem) as FrameworkElement ?? Box;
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
        private const string ClipboardTool = "clipboard";

        /// <summary>KillerShell's tools, with the clipboard history while it is on. That one opens in this process.</summary>
        private IReadOnlyList<LauncherTool> ToolsNow()
        {
            var tools = Tools();
            if (_sources.Clipboard?.Invoke() == null) return tools;
            const string name = "Str_Clip_Title";
            var clipboard = new LauncherTool(ClipboardTool, Text(name), Shell.MainWindow.EnglishText(name), "copy copied paste", 0xF0E3, "");
            return [.. tools.TakeWhile(tool => tool.Id != "pcsettings"), clipboard, .. tools.SkipWhile(tool => tool.Id != "pcsettings")];
        }

        private static IReadOnlyList<LauncherTool> Tools()
        {
            static LauncherTool Tool(string id, Controls.IconCode glyph, string arguments, string? key = null)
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
                Tool("pcsettings", 0xF259, Shell.MainWindow.PcSettingsFlag),
                Tool("registry", 0xE74C, "--registry"),
                Tool("eventviewer", (0xE81C, "log-clock"), "--eventviewer"),
                Tool("settings", 0xE713, "--settings", "Str_Sys_Settings"),
                Tool("start", 0xE71D, "", "Str_Taskbar_WindowsStart"),
                .. shells,
            ];
        }

        /// <summary>One of those without the menu, for a shortcut of its own.</summary>
        internal static void StartTool(string id) => BarMenu.Start("--new-window " + Tools().First(tool => tool.Id == id).Arguments);
    }
}
