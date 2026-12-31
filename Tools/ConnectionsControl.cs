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
// Each group is a block: its name once, its tiles under it, and what its last row has left adds one to it, so every row
// reaches both edges. The form stands under them from the start, and under that what can be imported (Services/RemoteImport.cs).
// A short list has few columns, which uses the height there is, and a long one as many as fit, which saves scrolling.
//
// It never asks for a password, and it doesn't hold the list: every KillerShell window has its own page over the same
// setting, so each change is made to what is saved at that moment (Services/RemoteConnections.cs).
namespace KillerShell.Tools
{
    /// <summary>The saved connections, built from the parts of the Settings pages.</summary>
    internal sealed class ConnectionsControl : PcPage
    {
        // How narrow and how wide a tile gets, and how narrow a field of the form and a source of the import.
        private const double TileLeast = 250, TileMost = 470, FieldLeast = 420, SourceLeast = 350;
        private const double Side = 8, Foot = 4, Half = 2;   // around the page, under it, and half of what is between two tiles
        private const int DesktopGlyph = 0xE8AF, SshGlyph = 0xE756, ImportGlyph = 0xE8B5;
        private static readonly Controls.IconCode FileGlyph = (0xE8A5, "document");

        private readonly RemoteConnections _connections;
        private readonly TextBox _search = Field("ConnectionSearch");
        private readonly Button _add;
        private readonly ScrollViewer _view;
        private readonly Grid _list = new() { Margin = new Thickness(-Half, 0, -Half, 0) };
        private readonly List<(TextBlock? Name, List<Border> Tiles, Border Add)> _groups = [];
        private int _across;
        private double _below;
        private readonly PcRow _none = Line(DesktopGlyph, "Str_Remote_None"), _noMatch = Line(0xE721, "Str_Remote_NoMatch");
        private readonly PcRow _noDesktop = Named(new PcRow(0xE7BA, "WarnBrush"), "Str_Remote_NoDesktop");
        private readonly PcRow _noSsh = Named(new PcRow(0xE7BA, "WarnBrush", WindowsButton("ConnectionGetSsh", "Str_Pc_OpenWindows", 0xE713, "optionalfeatures")), "Str_Remote_NoSsh");
        private readonly Border _missing;
        private readonly Dictionary<string, Button> _buttons = [];
        private string? _shown;
        private (string Id, string Key, bool Checked)? _trouble;
        private Window? _window;

        // The form.
        private readonly TextBox _name = Typed("ConnectionName", RemoteConnections.LongestText), _address = Typed("ConnectionAddress", RemoteConnections.LongestAddress),
            _port = Typed("ConnectionPort", 5), _user = Typed("ConnectionUser", RemoteConnections.LongestUser), _group = Typed("ConnectionGroup", RemoteConnections.LongestText),
            _file = Value(string.Empty);
        private readonly ComboBox _kind, _show;
        private readonly Dictionary<RemoteField, (PcRow Row, TextBox Box, string Wrong)> _fields;
        private readonly PcRow _kindRow, _showRow, _adding = Head(0xE710, "Str_Btn_ArchiveAdd"), _changing = Head(0xE70F, "Str_Card_Edit");
        private readonly EvenColumns _fieldRows = new(), _how = new() { Margin = new Thickness(8, 4, 0, 4), VerticalAlignment = VerticalAlignment.Center };
        private readonly Border _form;
        private readonly Button _cancel;
        private RemoteConnection _open = new();

        // The import.
        private readonly Border _import;
        private readonly EvenColumns _sources = new(), _offers = new();
        private readonly PcRow _fromDesktop, _fromFiles, _fromSsh;
        private readonly PcRow _nothingNew = Line(0xE946, "Str_Remote_NothingNew"), _leftOut = new(0xE7BA, "WarnBrush");
        private readonly CheckBox _all = Tick();
        private readonly Button _take;
        private readonly StackPanel _found;
        private readonly WrapPanel _choose;
        private readonly List<(CheckBox Box, RemoteConnection Entry)> _offered = [];
        private readonly Dictionary<string, Button> _asking = [];
        private string _asked = string.Empty;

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

            _add = Action("ConnectionAdd", "Str_Btn_ArchiveAdd", 0xE710, () => AddOne(null), main: true);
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

            _missing = Card(_noDesktop, _noSsh);
            _missing.Visibility = Visibility.Collapsed;

            _kind = Box<RemoteKind>("ConnectionKind", _ => FitKind());
            _show = Box<RemoteView>("ConnectionView", _ => { });
            _kindRow = Set(0xE71D, "Str_Col_RegType", _kind);
            _showRow = Set(0xE7F4, "Str_Pc_DisplayPage", _show);
            AutomationProperties.SetAutomationId(_file, "ConnectionFile");
            _fields = new()
            {
                [RemoteField.Name] = (Set(0xE8AC, "Str_Card_Name", _name), _name, "Str_Remote_BadText"),
                [RemoteField.Address] = (Set(0xE774, "Str_Remote_Address", _address), _address, "Str_Remote_BadAddress"),
                [RemoteField.Port] = (Set(0xE968, "Str_Remote_Port", _port), _port, "Str_Remote_BadPort"),
                [RemoteField.User] = (Set(0xE77B, "Str_Remote_User", _user), _user, "Str_Remote_BadUser"),
                [RemoteField.Group] = (Set(0xE8B7, "Str_Remote_Group", _group), _group, "Str_Remote_BadText"),
                [RemoteField.File] = (Fact(FileGlyph, "Str_Details_NoExt", _file), _file, "Str_Remote_Unusable"),
            };
            foreach (var row in new[]
            {
                _fields[RemoteField.Name].Row, _kindRow, _fields[RemoteField.Address].Row, _fields[RemoteField.Port].Row,
                _fields[RemoteField.User].Row, _showRow, _fields[RemoteField.Group].Row, _fields[RemoteField.File].Row,
            }) _fieldRows.Children.Add(row);
            _group.PreviewTextInput += CompleteGroup;
            foreach (var (glyph, key) in new[] { (DesktopGlyph, "Str_Remote_HowDesktop"), (SshGlyph, "Str_Remote_HowSsh"), (0xE72E, "Str_Remote_HowPassword") })
                _how.Children.Add(new DockPanel { VerticalAlignment = VerticalAlignment.Center, Children = { Icon(glyph, 14, "MutedTextBrush"), Note(key) } });
            _cancel = Action("ConnectionCancel", "Str_Btn_Cancel", 0xE711, Cancel);
            var press = Buttons(Action("ConnectionSave", "Str_Btn_Save", 0xE74E, Save, main: true), _cancel);
            DockPanel.SetDock(press, Dock.Left);
            _form = Card(_adding, _changing, _fieldRows, new DockPanel { Children = { press, _how } });
            _form.PreviewKeyDown += OnFormKey;

            _fromDesktop = Named(Source(DesktopGlyph, "ImportDesktop", "Str_Remote_Import", ImportGlyph, () => Sources.Desktop()), "Str_Remote_Desktop");
            _fromFiles = Source(FileGlyph, "ImportFiles", "Str_Run_Browse", 0xE838, PickFiles);
            _fromSsh = Called(Source(SshGlyph, "ImportSsh", "Str_Remote_Import", ImportGlyph, () => Sources.Ssh()), @".ssh\config");
            foreach (var source in new[] { _fromDesktop, _fromFiles, _fromSsh }) _sources.Children.Add(source);
            _all.SetResourceReference(ContentControl.ContentProperty, "Str_Card_SelectAll");
            AutomationProperties.SetAutomationId(_all, "ImportAll");
            _all.Click += (_, _) =>
            {
                foreach (var (box, _) in _offered) box.IsChecked = _all.IsChecked;
                Chosen();
            };
            _take = Action("ImportAdd", "Str_Btn_ArchiveAdd", 0xE710, Take, main: true);
            _choose = Buttons(_take, Action("ImportCancel", "Str_Btn_Cancel", 0xE711, CallOff));
            _nothingNew.Margin = new Thickness(0);
            _found = Stack(_nothingNew, _leftOut, _all, _offers, _choose);
            _found.Visibility = Visibility.Collapsed;
            _import = Card(Head(ImportGlyph, "Str_Remote_Import"), _sources, _found);
            _import.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Escape || !Offering) return;
                CallOff();
                e.Handled = true;
            };

            _view = new ScrollViewer
            {
                Style = (Style)Application.Current.FindResource("ShadowScrollViewer"), Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
                Content = Stack(_missing, _none, _noMatch, _list, _form, _import),
            };
            ((StackPanel)_view.Content).Margin = new Thickness(Side, Side, Side, Foot);
            SetRow(_view, 1);
            Children.Add(_view);
            // The cards also change when a scroll bar comes or goes, which comes to rest because Spread knows the height exactly.
            foreach (var part in new FrameworkElement[] { _view, _form, _import }) part.SizeChanged += (_, _) => Spread();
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

        /// <summary>Where an import looks. Nothing asks them before their button is pressed.</summary>
        internal RemoteSources Sources { get; set; } = RemoteSources.Shared;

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
            _fromDesktop.Under = Loc("Str_Remote_FromDesktop");
            (_fromFiles.Title.Text, _fromFiles.Under) = (string.Format(Loc("Str_FD_FilesOfType"), BidiText.Isolate(RemoteConnections.Ending)), Loc("Str_Remote_FromFiles"));
            _fromSsh.Under = Loc("Str_Remote_FromSsh");
            var entries = _connections.Load();
            // A warning goes once its reason is gone, such as a file that is back. What Windows said stays, since only connecting tells.
            if (_trouble is { Checked: true } told && RemoteConnections.Trouble(entries.Find(entry => entry.Id == told.Id)) == null) _trouble = null;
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

            _groups.Clear();
            _buttons.Clear();
            var found = RemoteConnections.Sorted(entries.Where(entry => RemoteConnections.Matches(entry, words))).ToList();
            _none.Visibility = Shown(entries.Count == 0);
            _noMatch.Visibility = Shown(entries.Count > 0 && found.Count == 0);
            foreach (var group in found.GroupBy(entry => entry.Group, StringComparer.CurrentCultureIgnoreCase))
            {
                var name = group.Key.Length > 0 ? TitleFor(group.Key) : null;
                if (name != null) name.Margin = new Thickness(Half + 1, 4, 12, 4);
                _groups.Add((name, [.. group.Select(TileFor)], AddTo(group.Key)));
            }
            if (_offered.Count == 0) CloseOffer();   // that there was nothing new is old news now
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
            string under = entry.ShortPlace;
            if (_trouble?.Id == entry.Id) row.Warn(Loc(_trouble.Value.Key));
            else if (under != entry.Title) row.Under = BidiText.Isolate(under) ?? under;
            if (entry.File.Length > 0) row.Tip = entry.File;
            return Tile(Card(row), "Connection:" + entry.Id);
        }

        /// <summary>What a group's last row has left: it adds one to the group. Its glyph and word stand where the next one will have
        /// them, however wide it is.</summary>
        private Border AddTo(string group)
        {
            var add = new Button
            {
                Style = (Style)Application.Current.FindResource("BarButton"), HorizontalContentAlignment = HorizontalAlignment.Left,
                Margin = new Thickness(-1, 0, -1, 0),   // the button's own edge
                Content = Named(new PcRow(0xE710), "Str_Btn_ArchiveAdd"),
            };
            AutomationProperties.SetAutomationId(add, "AddTo:" + group);
            add.SetResourceReference(AutomationProperties.NameProperty, "Str_Btn_ArchiveAdd");
            AutomationProperties.SetHelpText(add, group);
            add.Click += (_, _) => AddOne(group);
            return Tile(Boxed(add),"GroupAdd:" + group);
        }

        /// <summary>A box around rows. Each connection is a thing of its own here, so it has one, unlike a group of settings.</summary>
        private static new Border Card(params UIElement[] rows) => Boxed(Stack(rows));

        private static Border Boxed(FrameworkElement body)
        {
            var card = ToolTabChrome.Card(body, new Thickness(8));
            card.Margin = new Thickness(0, 0, 0, 4);
            // 98SE's cell color is the Performance graphs' black, which its black labels disappear into, so there the box takes
            // the pane's face.
            var style = new Style(typeof(Border));
            style.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("MonitorCellBrush")));
            var retro = new Trigger { Property = TagProperty, Value = Visibility.Visible };
            retro.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension("ContentPaneBrush")));
            style.Triggers.Add(retro);
            card.ClearValue(Border.BackgroundProperty);
            card.SetResourceReference(TagProperty, "RetroTabJoinVisibility");   // visible on 98SE alone
            card.Style = style;
            return card;
        }

        private static Border Tile(Border card, string id)
        {
            card.Margin = new Thickness(Half, 0, Half, 4);
            AutomationProperties.SetAutomationId(card, id);
            return card;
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
            _trouble = Connect(entry.Id) is { } trouble ? (entry.Id, trouble, RemoteConnections.Trouble(_connections.Find(entry.Id)) == trouble) : null;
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
        /// <summary>The fewest columns with which everything can be seen without scrolling, or else with which there is the least of it.</summary>
        private void Spread()
        {
            double wide = _view.ActualWidth - 2 * Side, high = _view.ActualHeight - Side - Foot;
            if (wide <= 0) return;
            // Its scroll bar was decided on before these columns, and it doesn't look again by itself when they make the page lower.
            _view.InvalidateMeasure();
            _fieldRows.Columns = Math.Max(1, Math.Min(3, (int)(wide / FieldLeast)));
            _how.Columns = _fieldRows.Columns > 1 ? _how.Children.Count : 1;
            _sources.Columns = wide >= _sources.Children.Count * SourceLeast ? _sources.Children.Count : 1;
            _offers.Columns = Math.Max(1, (int)(wide / TileLeast));
            // At rest only: the tiles mustn't move under the pointer when the form says what is wrong or an import opens.
            if (!Changing && !Offering && _fields.Values.All(field => field.Row.Under.Length == 0)) _below = _form.DesiredSize.Height + _import.DesiredSize.Height;

            int least = Math.Max(1, (int)Math.Ceiling(wide / TileMost)), most = Math.Max(least, (int)(wide / TileLeast));
            double tile = _groups.SelectMany(group => group.Tiles).Select(one => one.DesiredSize.Height).DefaultIfEmpty(0).Max();
            double names = _groups.Sum(group => group.Name?.DesiredSize.Height ?? 0);
            if (tile <= 0) (tile, names) = (98, 27 * _groups.Count(group => group.Name != null));   // before the first layout
            int across = Enumerable.Range(least, most - least + 1).OrderBy(columns => High(columns) is var all && all > high ? all : 0).First();
            if (across == _across) return;
            _across = across;
            string? focused = Focused();
            Place();
            if (focused != null) FocusOn(focused);

            double High(int columns) => _missing.DesiredSize.Height + _below + names + _groups.Sum(group => (group.Tiles.Count + columns - 1) / columns * tile);
        }

        /// <summary>Puts each group into rows of its own under its name.</summary>
        private void Place()
        {
            _list.Children.Clear();
            _list.ColumnDefinitions.Clear();
            _list.RowDefinitions.Clear();
            for (int i = 0; i < _across; i++) _list.ColumnDefinitions.Add(new ColumnDefinition());
            foreach (var (name, tiles, add) in _groups)
            {
                if (name != null) Put(name, 0, _across);
                for (int i = 0; i < tiles.Count; i++) Put(tiles[i], i % _across, 1);
                int used = tiles.Count % _across;
                if (used > 0) Put(add, used, _across - used);
            }

            void Put(UIElement what, int column, int columns)
            {
                if (column == 0) _list.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                SetRow(what, _list.RowDefinitions.Count - 1);
                SetColumn(what, column);
                SetColumnSpan(what, columns);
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

        /// <summary>Goes to the form for a new one. What was typed for it already stays.</summary>
        /// <param name="group">Null for the one that is typed there.</param>
        private void AddOne(string? group)
        {
            if (Changing) Blank();
            if (group != null) _group.Text = group;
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
            (_name.Text, _address.Text, _user.Text, _group.Text, _file.Text) = (entry.Name, entry.Address, entry.User, entry.Group, entry.File);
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

        /// <summary>SSH has a user name, and Remote Desktop a way to show the other screen. An entry with a file has all of that in it.</summary>
        private void FitKind()
        {
            bool file = _open.File.Length > 0, ssh = Kind == RemoteKind.Ssh;
            _kindRow.Visibility = _fields[RemoteField.Address].Row.Visibility = _fields[RemoteField.Port].Row.Visibility = Shown(!file);
            _fields[RemoteField.User].Row.Visibility = Shown(!file && ssh);
            _showRow.Visibility = Shown(!file && !ssh);
            _fields[RemoteField.File].Row.Visibility = Shown(file);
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
            if (_trouble?.Id == entry.Id) _trouble = null;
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

        // ═══════════════════════════════════════════════════════════
        //  THE IMPORT
        // ═══════════════════════════════════════════════════════════
        private bool Offering => _found.Visibility == Visibility.Visible;

        private static CheckBox Tick() => new()
        {
            Style = (Style)Application.Current.FindResource("ThemeCheck"), FontSize = 13, Margin = new Thickness(4),
            HorizontalAlignment = HorizontalAlignment.Left, VerticalContentAlignment = VerticalAlignment.Top,
        };

        /// <summary>One place to import from.</summary>
        /// <param name="look">Null when nothing was picked.</param>
        private PcRow Source(Controls.IconCode glyph, string id, string key, int sign, Func<RemoteFound?> look)
        {
            var ask = _asking[id] = Action(id, key, sign, () => { if (look() is { } found) Offer(id, found); });
            return new PcRow(glyph, "TextBrush", ask);
        }

        private RemoteFound? PickFiles()
        {
            var files = Sources.Pick(Window.GetWindow(this));
            return files.Count > 0 ? RemoteImport.FromFiles(files) : null;
        }

        /// <summary>Shows what was found and isn't in the list, with a tick box each. Nothing is added yet.</summary>
        private void Offer(string asked, RemoteFound found)
        {
            CloseOffer();
            _asked = asked;
            foreach (var entry in RemoteConnections.New(found.Entries, _connections.Load()))
            {
                // In lines of their own, because a tick box takes the underscore in a plain name for a shortcut. A file has its name
                // and its path, and the others only where they go.
                bool file = entry.File.Length > 0;
                var words = new StackPanel { Children = { new TextBlock { Text = BidiText.Isolate(file ? entry.Title : entry.Place), TextWrapping = TextWrapping.Wrap } } };
                if (file)
                {
                    var place = new TextBlock { Text = BidiText.Isolate(entry.File), TextWrapping = TextWrapping.Wrap, FontSize = 12 };
                    place.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
                    words.Children.Add(place);
                }
                var box = Tick();
                (box.Content, box.IsChecked) = (words, true);
                AutomationProperties.SetAutomationId(box, "Import:" + entry.Place);
                AutomationProperties.SetName(box, entry.Place);
                box.Click += (_, _) => Chosen();
                _offered.Add((box, entry));
                _offers.Children.Add(box);
            }
            bool any = _offered.Count > 0;
            _nothingNew.Visibility = Shown(!any);
            _all.Visibility = _choose.Visibility = Shown(any);
            _leftOut.Title.Text = string.Format(Loc("Str_Remote_LeftOut"), found.LeftOut);
            _leftOut.Visibility = Shown(found.LeftOut > 0);
            _found.Visibility = Visibility.Visible;
            Chosen();
            _import.BringIntoView();
            if (any) _all.Focus();
            else Say(Loc("Str_Remote_NothingNew"));
        }

        private void Chosen()
        {
            int ticked = _offered.Count(one => one.Box.IsChecked == true);
            _all.IsChecked = ticked == _offered.Count;
            _take.IsEnabled = ticked > 0;
        }

        private void Take()
        {
            var chosen = _offered.Where(one => one.Box.IsChecked == true).Select(one => one.Entry).ToList();
            _connections.Add(chosen);
            CloseOffer();
            Refresh();
            if (chosen.Count > 0) FocusOn("Connect:" + chosen[0].Id);
        }

        private void CallOff()
        {
            CloseOffer();
            if (_asking.TryGetValue(_asked, out var button)) button.Focus();
        }

        private void CloseOffer()
        {
            _found.Visibility = Visibility.Collapsed;
            _offered.Clear();
            _offers.Children.Clear();
        }
    }
}
