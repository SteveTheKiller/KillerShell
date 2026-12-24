using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerFamily.Controls;
using KillerShell.Services;

// The Remote connections tab (Shell/ConnectionsTabs.cs): a tile for each saved PC and server under its group, a search, and a
// form that adds one or changes one. It is the only place where the list can be changed.
//
// The tiles run on from group to group, so every row reaches both edges, and what the last row has left tells how connecting
// works. The form stands under them from the start. A short list has few columns, which uses the height there is, and a long
// one as many as fit, which saves scrolling.
//
// It never asks for a password, and it doesn't hold the list: every KillerShell window has its own page over the same
// setting, so each change is made to what is saved at that moment (Services/RemoteConnections.cs).
namespace KillerShell.Tools
{
    /// <summary>The saved connections, built from the parts of the Settings pages.</summary>
    internal sealed class ConnectionsControl : PcPage
    {
        // How narrow and how wide a tile gets, and the narrowest a field of the form does before there is one column less.
        private const double TileLeast = 250, TileMost = 470, FieldLeast = 420;
        private const double Side = 8, Half = 2;   // beside the page, and half of what is between two tiles
        private const int DesktopGlyph = 0xE8AF, SshGlyph = 0xE756;

        private readonly RemoteConnections _connections;
        private readonly TextBox _search = Field("ConnectionSearch");
        private readonly Button _add;
        private readonly ScrollViewer _view;
        private readonly Grid _list = new() { Margin = new Thickness(-Half, 0, -Half, 0) };
        private readonly List<(string Group, Border Tile)> _tiles = [];
        private readonly EvenColumns _howLines = new();
        private readonly Border _how;
        private int _across;
        private readonly PcRow _none = Line(DesktopGlyph, "Str_Remote_None"), _noMatch = Line(0xE721, "Str_Remote_NoMatch");
        private readonly PcRow _noDesktop = Named(new PcRow(0xE7BA, "WarnBrush"), "Str_Remote_NoDesktop");
        private readonly PcRow _noSsh = Named(new PcRow(0xE7BA, "WarnBrush", WindowsButton("ConnectionGetSsh", "Str_Pc_OpenWindows", 0xE713, "optionalfeatures")), "Str_Remote_NoSsh");
        private readonly Border _missing;
        private readonly Dictionary<string, Button> _buttons = [];
        private string? _shown;
        private (string Id, string Key)? _trouble;
        private Window? _window;

        // The form.
        private readonly TextBox _name = Typed("ConnectionName", RemoteConnections.LongestText), _address = Typed("ConnectionAddress", RemoteConnections.LongestAddress),
            _port = Typed("ConnectionPort", 5), _user = Typed("ConnectionUser", RemoteConnections.LongestUser), _group = Typed("ConnectionGroup", RemoteConnections.LongestText);
        private readonly ComboBox _kind, _show;
        private readonly Dictionary<RemoteField, (PcRow Row, TextBox Box, string Wrong)> _fields;
        private readonly PcRow _showRow, _adding = Head(0xE710, "Str_Btn_ArchiveAdd"), _changing = Head(0xE70F, "Str_Card_Edit");
        private readonly EvenColumns _fieldRows = new();
        private readonly Border _form;
        private readonly Button _cancel;
        private RemoteConnection _open = new();

        internal ConnectionsControl(RemoteConnections connections)
        {
            _connections = connections;
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            ToolTabChrome.SetBarRows(this, 1);   // the search bar follows bottom tabs (ToolTabChrome.PlaceBars)
            SetResourceReference(BackgroundProperty, "PaneBrush");
            ToolTabChrome.Ink(this);
            var grain = ToolTabChrome.Grain();
            SetRowSpan(grain, 2);
            Children.Add(grain);

            _add = Action("ConnectionAdd", "Str_Btn_ArchiveAdd", 0xE710, () =>
            {
                if (Changing) Blank();   // what was typed for a new one stays
                ToForm();
            });
            _add.Margin = new Thickness(4, 0, 0, 0);
            _search.SetResourceReference(InputContentHost.HintProperty, "Str_Card_Search");
            _search.SetResourceReference(AutomationProperties.NameProperty, "Str_Card_Search");
            _search.TextChanged += (_, _) => Refresh();
            var bar = new DockPanel();
            DockPanel.SetDock(_add, Dock.Right);
            bar.Children.Add(_add);
            bar.Children.Add(_search);
            var barHost = ToolTabChrome.WrapBar(bar);
            ToolTabChrome.SetBarFoot(barHost, 4);
            Children.Add(barHost);

            _kind = Box<RemoteKind>("ConnectionKind", _ => FitKind());
            _show = Box<RemoteView>("ConnectionView", _ => { });
            _showRow = Set(0xE7F4, "Str_Pc_DisplayPage", _show);
            _fields = new()
            {
                [RemoteField.Name] = (Set(0xE8AC, "Str_Card_Name", _name), _name, "Str_Remote_BadText"),
                [RemoteField.Address] = (Set(0xE774, "Str_Remote_Address", _address), _address, "Str_Remote_BadAddress"),
                [RemoteField.Port] = (Set(0xE968, "Str_Remote_Port", _port), _port, "Str_Remote_BadPort"),
                [RemoteField.User] = (Set(0xE77B, "Str_Remote_User", _user), _user, "Str_Remote_BadUser"),
                [RemoteField.Group] = (Set(0xE8B7, "Str_Remote_Group", _group), _group, "Str_Remote_BadText"),
            };
            foreach (var row in new[]
            {
                _fields[RemoteField.Name].Row, Set(0xE71D, "Str_Col_RegType", _kind), _fields[RemoteField.Address].Row, _fields[RemoteField.Port].Row,
                _fields[RemoteField.User].Row, _showRow, _fields[RemoteField.Group].Row,
            }) _fieldRows.Children.Add(row);
            _group.PreviewTextInput += CompleteGroup;
            _cancel = Action("ConnectionCancel", "Str_Btn_Cancel", 0xE711, Cancel);
            _form = Card(_adding, _changing, _fieldRows, Buttons(Action("ConnectionSave", "Str_Btn_Save", 0xE74E, Save), _cancel));
            _form.PreviewKeyDown += OnFormKey;
            _missing = Card(_noDesktop, _noSsh);
            _missing.Visibility = Visibility.Collapsed;
            foreach (var (glyph, key) in new[] { (DesktopGlyph, "Str_Remote_HowDesktop"), (SshGlyph, "Str_Remote_HowSsh"), (0xE72E, "Str_Remote_HowPassword") })
            {
                var line = new DockPanel { Margin = new Thickness(0, 1, 0, 1), Children = { Icon(glyph, 14, "MutedTextBrush"), Note(key) } };
                _howLines.Children.Add(line);
            }
            _howLines.VerticalAlignment = VerticalAlignment.Center;
            _how = Around(_howLines);
            _how.Margin = new Thickness(Half, 0, Half, 4);
            AutomationProperties.SetAutomationId(_how, "ConnectionsHow");

            _view = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"), Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = Stack(_missing, _none, _noMatch, _list, _form),
            };
            ((StackPanel)_view.Content).Margin = new Thickness(Side, Side, Side, 4);
            SetRow(_view, 1);
            Children.Add(_view);
            // Neither depends on how many columns there are, so this comes to rest.
            _view.SizeChanged += (_, _) => Spread();
            _form.SizeChanged += (_, _) => Spread();
            Blank();

            Loaded += (_, _) => { Watch(Window.GetWindow(this)); Refresh(); };
            Unloaded += (_, _) => Watch(null);
        }

        internal override string Id => "connections";
        internal override string NameKey => "Str_TabTitle_Connections";
        internal override int Glyph => DesktopGlyph;
        internal override string WindowsPage => "optionalfeatures";

        /// <summary>Connects to an entry by its number. Returns the key of the text that says why it couldn't, or null.</summary>
        internal Func<string, string?> Connect { get; set; } = _ => null;

        internal void FocusSearch() => _search.Focus();

        internal override void Shutdown()
        {
            base.Shutdown();
            Watch(null);
        }

        // Another window may have changed the list, and OpenSSH may have been added in Windows Settings.
        private void Watch(Window? window)
        {
            if (_window != null) _window.Activated -= CameBack;
            _window = window;
            if (_window != null) _window.Activated += CameBack;
        }

        private void CameBack(object? sender, EventArgs e) => Refresh();

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            base.OnPreviewKeyDown(e);
            if (e.Handled) return;
            if (e.Key == Key.F && Keyboard.Modifiers == ModifierKeys.Control) FocusSearch();
            else if (e.Key == Key.Escape && e.OriginalSource == _search && _search.Text.Length > 0) _search.Clear();
            else return;
            e.Handled = true;
        }

        // ═══════════════════════════════════════════════════════════
        //  THE LIST
        // ═══════════════════════════════════════════════════════════
        /// <summary>Reads the list again. The form keeps what was typed.</summary>
        internal override void Refresh()
        {
            if (Closed) return;
            FillChoices();
            var entries = _connections.Load();
            string words = _search.Text;
            bool desktop = Installed(RemoteKind.Desktop), ssh = Installed(RemoteKind.Ssh);
            _noDesktop.Visibility = Shown(!desktop && Uses(RemoteKind.Desktop));
            _noSsh.Visibility = Shown(!ssh && Uses(RemoteKind.Ssh));
            _missing.Visibility = Shown(_noDesktop.Visibility == Visibility.Visible || _noSsh.Visibility == Visibility.Visible);

            // The tiles stay when nothing about them changed, and with them the keyboard's place.
            string state = string.Join("\n", RemoteConnections.Serialize(entries), words, Loc("Str_Remote_Desktop"), _trouble?.Id, _trouble == null ? null : Loc(_trouble.Value.Key));
            if (state == _shown) return;
            _shown = state;
            string? focused = Focused();

            _tiles.Clear();
            _buttons.Clear();
            var found = RemoteConnections.Sorted(entries.Where(entry => RemoteConnections.Matches(entry, words))).ToList();
            _none.Visibility = Shown(entries.Count == 0);
            _noMatch.Visibility = Shown(entries.Count > 0 && found.Count == 0);
            foreach (var entry in found) _tiles.Add((entry.Group, TileFor(entry)));
            _across = 0;
            Spread();
            if (focused != null) FocusOn(focused);

            bool Uses(RemoteKind kind) => entries.Any(entry => entry.Kind == kind) || Kind == kind;
        }

        private string? Focused() => _list.IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject on ? AutomationProperties.GetAutomationId(on) : null;

        private static bool Installed(RemoteKind kind) => RemoteConnections.Installed(RemoteConnections.Program(kind));

        /// <summary>What it is and its kind, where it goes, and under those what to press: Connect first, the rest at the far end.</summary>
        private Border TileFor(RemoteConnection entry)
        {
            Button connect = Action("Connect:" + entry.Id, "Str_Pc_Connect", 0xE71B, () => Open(entry)),
                change = Small("Change:" + entry.Id, "Str_Card_Edit", 0xE70F, () => Edit(_connections.Find(entry.Id) ?? entry)),
                remove = Small("Remove:" + entry.Id, "Str_Pc_Remove", 0xE74D, () => Remove(entry));
            foreach (var button in new[] { connect, change, remove })
            {
                AutomationProperties.SetHelpText(button, entry.Title);   // every tile has the same ones
                _buttons[AutomationProperties.GetAutomationId(button)] = button;
            }
            change.Margin = new Thickness(8, 0, 4, 0);
            var press = new Grid { Children = { connect, change, remove } };
            foreach (var width in new[] { new GridLength(1, GridUnitType.Star), GridLength.Auto, GridLength.Auto }) press.ColumnDefinitions.Add(new ColumnDefinition { Width = width });
            SetColumn(change, 1);
            SetColumn(remove, 2);

            var row = Called(new PcRow(entry.Kind == RemoteKind.Ssh ? SshGlyph : DesktopGlyph).Below(press), entry.Title);
            row.RowDefinitions[0].MinHeight = PcRow.High;   // also without a second line, so the buttons are level across a row
            row.Read = entry.Kind == RemoteKind.Ssh ? "SSH" : Loc("Str_Remote_Desktop");
            if (_trouble?.Id == entry.Id) row.Warn(Loc(_trouble.Value.Key));
            else if (entry.Place != entry.Title) row.Under = BidiText.Isolate(entry.Place) ?? entry.Place;
            var tile = Card(row);
            tile.Margin = new Thickness(Half, 0, Half, 4);
            AutomationProperties.SetAutomationId(tile, "Connection:" + entry.Id);
            return tile;
        }

        /// <summary>A button with a glyph alone, for what a row has beside its main one.</summary>
        private static Button Small(string id, string key, int glyph, Action click)
        {
            var button = new Button { Style = (Style)Application.Current.FindResource("BarButton"), Width = 26, Height = 26, Padding = new Thickness(0), FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 14, Content = ((char)glyph).ToString() };
            AutomationProperties.SetAutomationId(button, id);
            button.SetResourceReference(AutomationProperties.NameProperty, key);
            button.SetResourceReference(ToolTipProperty, key);
            button.Click += (_, _) => click();
            return button;
        }

        private void Open(RemoteConnection entry)
        {
            _trouble = Connect(entry.Id) is { } trouble ? (entry.Id, trouble) : null;
            Refresh();
            if (_trouble is { } told) Say(Loc(told.Key));
        }

        private void Remove(RemoteConnection entry)
        {
            if (!Agreed(string.Format(Loc("Str_Pc_RemoveAsk"), BidiText.Isolate(entry.Title)), "Str_Pc_Remove")) return;
            _connections.Remove(entry.Id);
            if (_open.Id == entry.Id) Blank();
            Refresh();
            _add.Focus();
        }

        private void FocusOn(string id) { if (_buttons.TryGetValue(id, out var button)) button.Focus(); else _add.Focus(); }

        // ═══════════════════════════════════════════════════════════
        //  ROWS AND COLUMNS
        // ═══════════════════════════════════════════════════════════
        /// <summary>The fewest columns with which everything can be seen without scrolling, or else as many as there is room for.</summary>
        private void Spread()
        {
            double wide = _view.ActualWidth - 2 * Side, high = _view.ActualHeight - Side;
            if (wide <= 0) return;
            _fieldRows.Columns = Math.Max(1, Math.Min(3, (int)(wide / FieldLeast)));
            int across = Math.Max(1, (int)Math.Ceiling(wide / TileMost)), most = Math.Max(across, (int)(wide / TileLeast));
            double tile = _tiles.Select(one => one.Tile.DesiredSize.Height).DefaultIfEmpty(0).Max();
            if (tile <= 0) tile = 98;   // before the first layout
            while (across < most && High(across) > high) across++;
            if (across == _across) return;
            _across = across;
            string? focused = Focused();
            Place();
            if (focused != null) FocusOn(focused);

            double High(int columns)
            {
                double all = _missing.DesiredSize.Height + _form.DesiredSize.Height + (_tiles.Count % columns == 0 ? 40 : 0);
                for (int first = 0; first < _tiles.Count; first += columns) all += tile + (HasNames(first, columns) ? 28 : 0);
                return all;
            }
        }

        private bool Begins(int at) => _tiles[at].Group.Length > 0 && (at == 0 || !string.Equals(_tiles[at].Group, _tiles[at - 1].Group, StringComparison.CurrentCultureIgnoreCase));

        /// <summary>A row names its groups when one begins in it. One that only goes on with the group over it needs no name.</summary>
        private bool HasNames(int first, int across) => Enumerable.Range(first, Math.Min(across, _tiles.Count - first)).Any(Begins);

        /// <summary>Puts the tiles into their rows under the names of their groups, and what tells how it works into the room that is left.</summary>
        private void Place()
        {
            _list.Children.Clear();
            _list.ColumnDefinitions.Clear();
            _list.RowDefinitions.Clear();
            for (int i = 0; i < _across; i++) _list.ColumnDefinitions.Add(new ColumnDefinition());
            for (int first = 0; first <= _tiles.Count; first += _across)
            {
                _list.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });   // the names
                _list.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                int row = _list.RowDefinitions.Count - 1, column = 0;
                bool names = HasNames(first, _across);
                TextBlock? name = null;
                for (; column < _across && first + column < _tiles.Count; column++)
                {
                    var (group, tile) = _tiles[first + column];
                    if (names && group.Length > 0 && (column == 0 || Begins(first + column)))
                    {
                        name = TitleFor(group);
                        name.Margin = new Thickness(Half + 1, 4, 12, 4);
                        Put(name, row - 1, column);
                    }
                    else if (name != null) SetColumnSpan(name, GetColumnSpan(name) + 1);
                    Put(tile, row, column);
                }
                if (column == _across) continue;
                SetColumnSpan(_how, _across - column);
                _howLines.Columns = column == 0 ? _howLines.Children.Count : 1;
                Put(_how, row, column);
            }

            void Put(UIElement what, int row, int column)
            {
                SetRow(what, row);
                SetColumn(what, column);
                _list.Children.Add(what);
            }
        }

        // ═══════════════════════════════════════════════════════════
        //  THE FORM
        // ═══════════════════════════════════════════════════════════
        private RemoteKind Kind => (_kind.SelectedItem as ComboBoxItem)?.Tag is RemoteKind kind ? kind : RemoteKind.Desktop;

        private static TextBox Typed(string id, int most)
        {
            var box = Field(id);
            box.MaxLength = most;
            return box;
        }

        /// <summary>Empties the form for the next one to add.</summary>
        private void Blank() => Show(new RemoteConnection(), known: false);

        private bool Changing => _cancel.Visibility == Visibility.Visible;

        private void Edit(RemoteConnection entry)
        {
            Show(entry, _connections.Find(entry.Id) != null);
            ToForm();
        }

        private void ToForm()
        {
            _form.BringIntoView();
            _name.Focus();
        }

        private void Show(RemoteConnection entry, bool known)
        {
            _adding.Visibility = Shown(!known);
            _changing.Visibility = _cancel.Visibility = Shown(known);
            _open = entry;
            (_name.Text, _address.Text, _user.Text, _group.Text) = (entry.Name, entry.Address, entry.User, entry.Group);
            _port.Text = entry.Port > 0 ? entry.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            foreach (var (row, _, _) in _fields.Values) row.Warn(string.Empty);
            FillChoices(entry.Kind, entry.View);
            FitKind();
        }

        // The choices are text, so they are filled again in case the language changed.
        private void FillChoices(RemoteKind? kind = null, RemoteView? view = null)
        {
            object now = kind ?? Kind, show = view ?? ((_show.SelectedItem as ComboBoxItem)?.Tag is RemoteView seen ? seen : RemoteView.Full);
            Quietly(() =>
            {
                Fill(_kind, [(Loc("Str_Remote_Desktop"), RemoteKind.Desktop), ("SSH", RemoteKind.Ssh)], now);
                Fill(_show, [(Loc("Str_Remote_Full"), RemoteView.Full), (Loc("Str_Pc_EveryMonitor"), RemoteView.AllMonitors), (Loc("Str_Remote_Window"), RemoteView.Window)], show);
            });
        }

        /// <summary>SSH has a user name, and Remote Desktop a way to show the other screen.</summary>
        private void FitKind()
        {
            bool ssh = Kind == RemoteKind.Ssh;
            _fields[RemoteField.User].Row.Visibility = Shown(ssh);
            _showRow.Visibility = Shown(!ssh);
            InputContentHost.SetHint(_port, ssh ? "22" : "3389");
            Refresh();
        }

        private void OnFormKey(object sender, KeyEventArgs e)
        {
            if (_kind.IsDropDownOpen || _show.IsDropDownOpen) return;
            if (e.Key == Key.Enter && e.OriginalSource is TextBox) Save();
            else if (e.Key == Key.Escape) Cancel();
            else return;
            e.Handled = true;
        }

        private IEnumerable<string> Groups() => _connections.Load().Where(entry => entry.Id != _open.Id && entry.Group.Length > 0).Select(entry => entry.Group);

        /// <summary>Finishes the name of a group that is there already while it is typed.</summary>
        private void CompleteGroup(object sender, TextCompositionEventArgs e)
        {
            if (e.Text.Length == 0 || char.IsControl(e.Text[0]) || _group.SelectionStart + _group.SelectionLength < _group.Text.Length) return;
            string typed = _group.Text.Substring(0, _group.SelectionStart) + e.Text;
            if (Groups().FirstOrDefault(name => name.Length > typed.Length && name.StartsWith(typed, StringComparison.OrdinalIgnoreCase)) is not { } group) return;
            _group.Text = typed + group.Substring(typed.Length);
            _group.Select(typed.Length, group.Length - typed.Length);
            e.Handled = true;
        }

        private void Save()
        {
            foreach (var (row, _, _) in _fields.Values) row.Warn(string.Empty);
            string group = _group.Text.Trim(' ');
            var entry = _open with
            {
                Name = _name.Text, Kind = Kind, Address = _address.Text, User = _user.Text,
                Port = RemoteConnections.TryPort(_port.Text, out int port) ? port : -1,
                Group = Groups().FirstOrDefault(name => string.Equals(name, group, StringComparison.CurrentCultureIgnoreCase)) ?? group,
                View = (_show.SelectedItem as ComboBoxItem)?.Tag is RemoteView view ? view : RemoteView.Full,
            };
            var problem = _connections.Put(entry);
            if (problem != RemoteField.None)
            {
                var (row, box, wrong) = _fields[problem];
                row.Warn(Loc(wrong));
                box.Focus();
                Say(Loc(wrong));
                return;
            }
            Blank();
            Refresh();
            FocusOn("Connect:" + entry.Id);
        }

        /// <summary>Leaves an entry as it was, or empties a form that adds one.</summary>
        private void Cancel()
        {
            string id = _open.Id;
            bool known = Changing;
            Blank();
            if (known) FocusOn("Change:" + id);
        }
    }
}
