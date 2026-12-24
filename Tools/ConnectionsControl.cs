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

// The Remote connections tab (Shell/ConnectionsTabs.cs): the saved PCs and servers under their groups, a search, and a card
// that adds one or changes one. It is the only place where the list can be changed.
//
// It never asks for a password, and it doesn't hold the list: every KillerShell window has its own page over the same
// setting, so each change is made to what is saved at that moment (Services/RemoteConnections.cs).
namespace KillerShell.Tools
{
    /// <summary>The saved connections, built from the parts of the Settings pages.</summary>
    internal sealed class ConnectionsControl : PcPage
    {
        // The narrowest a row gets before there is one column less.
        private const double RowLeast = 420;
        private const int DesktopGlyph = 0xE8AF, SshGlyph = 0xE756;

        private readonly RemoteConnections _connections;
        private readonly TextBox _search = Field("ConnectionSearch");
        private readonly Button _add;
        private readonly ScrollViewer _view;
        private readonly StackPanel _list = new();
        private readonly List<EvenColumns> _rows = [];
        private readonly PcRow _none = Line(DesktopGlyph, "Str_Remote_None"), _noMatch = Line(0xE721, "Str_Remote_NoMatch");
        private readonly PcRow _noDesktop = Named(new PcRow(0xE7BA, "WarnBrush"), "Str_Remote_NoDesktop");
        private readonly PcRow _noSsh = Named(new PcRow(0xE7BA, "WarnBrush", WindowsButton("ConnectionGetSsh", "Str_Pc_OpenWindows", 0xE713, "optionalfeatures")), "Str_Remote_NoSsh");
        private readonly Border _missing;
        private readonly Dictionary<string, Button> _buttons = [];
        private string? _shown;
        private (string Id, string Key)? _trouble;
        private Window? _window;

        // The card.
        private readonly TextBox _name = Typed("ConnectionName", RemoteConnections.LongestText), _address = Typed("ConnectionAddress", RemoteConnections.LongestAddress),
            _port = Typed("ConnectionPort", 5), _user = Typed("ConnectionUser", RemoteConnections.LongestUser), _group = Typed("ConnectionGroup", RemoteConnections.LongestText);
        private readonly ComboBox _kind, _show;
        private readonly Dictionary<RemoteField, (PcRow Row, TextBox Box, string Wrong)> _fields;
        private readonly PcRow _showRow, _adding = Head(0xE710, "Str_Btn_ArchiveAdd"), _changing = Head(0xE70F, "Str_Card_Edit");
        private readonly EvenColumns _fieldRows = new();
        private readonly Border _card;
        private RemoteConnection? _open;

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

            _add = Action("ConnectionAdd", "Str_Btn_ArchiveAdd", 0xE710, () => Edit(new RemoteConnection()));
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
            _card = Card(_adding, _changing, _fieldRows, Buttons(Action("ConnectionSave", "Str_Btn_Save", 0xE74E, Save), Action("ConnectionCancel", "Str_Btn_Cancel", 0xE711, Cancel)));
            _card.PreviewKeyDown += OnCardKey;
            _missing = Card(_noDesktop, _noSsh);
            _card.Visibility = _missing.Visibility = Visibility.Collapsed;

            _view = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"), Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = Stack(_card, _missing, _none, _noMatch, _list),
            };
            ((StackPanel)_view.Content).Margin = new Thickness(8, 8, 8, 4);
            SetRow(_view, 1);
            Children.Add(_view);
            _list.SizeChanged += (_, _) => Spread();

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
        /// <summary>Reads the list again. A card that is open keeps what was typed.</summary>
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

            // The rows stay when nothing about them changed, and with them the keyboard's place.
            string state = string.Join("\n", RemoteConnections.Serialize(entries), words, _trouble?.Id, _trouble == null ? null : Loc(_trouble.Value.Key));
            if (state == _shown) return;
            _shown = state;
            string? focused = _list.IsKeyboardFocusWithin && Keyboard.FocusedElement is DependencyObject on ? AutomationProperties.GetAutomationId(on) : null;

            _list.Children.Clear();
            _rows.Clear();
            _buttons.Clear();
            var found = RemoteConnections.Sorted(entries.Where(entry => RemoteConnections.Matches(entry, words))).ToList();
            _none.Visibility = Shown(entries.Count == 0);
            _noMatch.Visibility = Shown(entries.Count > 0 && found.Count == 0);
            foreach (var group in found.GroupBy(entry => entry.Group, StringComparer.CurrentCultureIgnoreCase))
            {
                if (group.Key.Length > 0) _list.Children.Add(TitleFor(group.Key));
                var rows = new EvenColumns();
                foreach (var entry in group) rows.Children.Add(RowFor(entry));
                _rows.Add(rows);
                _list.Children.Add(Card(rows));
            }
            Spread();
            if (focused != null) FocusOn(focused);

            bool Uses(RemoteKind kind) => entries.Any(entry => entry.Kind == kind) || (_open != null && Kind == kind);
        }

        private static bool Installed(RemoteKind kind) => RemoteConnections.Installed(RemoteConnections.Program(kind));

        private PcRow RowFor(RemoteConnection entry)
        {
            Button[] buttons =
            [
                Action("Connect:" + entry.Id, "Str_Pc_Connect", 0xE71B, () => Open(entry)),
                Small("Change:" + entry.Id, "Str_Card_Edit", 0xE70F, () => Edit(_connections.Find(entry.Id) ?? entry)),
                Small("Remove:" + entry.Id, "Str_Pc_Remove", 0xE74D, () => Remove(entry)),
            ];
            foreach (var button in buttons)
            {
                AutomationProperties.SetHelpText(button, entry.Title);   // every row has the same ones
                _buttons[AutomationProperties.GetAutomationId(button)] = button;
            }
            var row = Called(new PcRow(entry.Kind == RemoteKind.Ssh ? SshGlyph : DesktopGlyph, "TextBrush", buttons), entry.Title);
            if (_trouble?.Id == entry.Id) row.Warn(Loc(_trouble.Value.Key));
            else if (entry.Place != entry.Title) row.Under = BidiText.Isolate(entry.Place) ?? entry.Place;
            return row;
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
            if (_open?.Id == entry.Id) Close();
            Refresh();
            _add.Focus();
        }

        private void FocusOn(string id) { if (_buttons.TryGetValue(id, out var button)) button.Focus(); else _add.Focus(); }

        // ═══════════════════════════════════════════════════════════
        //  COLUMNS
        // ═══════════════════════════════════════════════════════════
        /// <summary>As many columns as there is room for, the same in every card, so the rows line up down the page.</summary>
        private void Spread()
        {
            int across = Math.Max(1, (int)(_list.ActualWidth / RowLeast));
            _fieldRows.Columns = Math.Min(2, across);
            foreach (var rows in _rows) rows.Columns = across;
        }

        // ═══════════════════════════════════════════════════════════
        //  THE CARD
        // ═══════════════════════════════════════════════════════════
        private RemoteKind Kind => (_kind.SelectedItem as ComboBoxItem)?.Tag is RemoteKind kind ? kind : RemoteKind.Desktop;

        private static TextBox Typed(string id, int most)
        {
            var box = Field(id);
            box.MaxLength = most;
            return box;
        }

        private void Edit(RemoteConnection entry)
        {
            bool known = _connections.Find(entry.Id) != null;
            _adding.Visibility = Shown(!known);
            _changing.Visibility = Shown(known);
            _open = entry;
            (_name.Text, _address.Text, _user.Text, _group.Text) = (entry.Name, entry.Address, entry.User, entry.Group);
            _port.Text = entry.Port > 0 ? entry.Port.ToString(System.Globalization.CultureInfo.InvariantCulture) : string.Empty;
            foreach (var (row, _, _) in _fields.Values) row.Warn(string.Empty);
            _card.Visibility = Visibility.Visible;
            FillChoices(entry.Kind, entry.View);
            FitKind();
            _view.ScrollToTop();
            _name.Focus();
        }

        // The choices are text, so they are filled again in case the language changed.
        private void FillChoices(RemoteKind? kind = null, RemoteView? view = null)
        {
            if (_open == null) return;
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

        private void OnCardKey(object sender, KeyEventArgs e)
        {
            if (_kind.IsDropDownOpen || _show.IsDropDownOpen) return;
            if (e.Key == Key.Enter && e.OriginalSource is TextBox) Save();
            else if (e.Key == Key.Escape) Cancel();
            else return;
            e.Handled = true;
        }

        private IEnumerable<string> Groups() => _connections.Load().Where(entry => entry.Id != _open?.Id && entry.Group.Length > 0).Select(entry => entry.Group);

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
            if (_open == null) return;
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
            Close();
            Refresh();
            FocusOn("Connect:" + entry.Id);
        }

        private void Cancel()
        {
            string? id = _open?.Id;
            Close();
            Refresh();
            FocusOn("Change:" + id);
        }

        private void Close()
        {
            _open = null;
            _card.Visibility = Visibility.Collapsed;
        }
    }
}
