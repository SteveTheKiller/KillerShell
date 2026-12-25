using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>The programs that start with Windows: each can be turned on or off, and its folder opened.</summary>
    internal sealed class StartupPage : PcPage
    {
        /// <summary>Where the programs come from, and how one is turned on or off. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<StartupApp>> Source { get; set; } = StartupApps.Read;
        internal static Func<StartupApp, bool, bool> Switch { get; set; } = StartupApps.Set;

        private readonly PcRow _none = Line(0xE768, "Str_About_None");
        private readonly DataGrid _table;
        private IReadOnlyList<Row> _rows = [];
        private double _userWide;

        internal StartupPage()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _table = BuildTable();
            Children.Add(ToolTabChrome.WrapTable(_table, "ToolContentBrush"));

            _none.Margin = new Thickness(16, 38, 16, 0);
            _none.VerticalAlignment = VerticalAlignment.Top;
            _none.Visibility = Visibility.Collapsed;
            Children.Add(_none);
            var note = Line(0xE946, "Str_Pc_StartupNote");
            note.Margin = new Thickness(16, 4, 16, 4);
            SetRow(note, 1);
            Children.Add(note);
        }

        internal override string Id => "startup";
        internal override string NameKey => "Str_Pc_StartupApps";
        internal override int Glyph => 0xE768;
        internal override string WindowsPage => "startupapps";
        internal override bool Fills => true;

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        // Each press asks for the opposite of the last one, even while an earlier change is still on its way.
        private void Turn(Row row)
        {
            bool want = !(row.Asked ?? row.On);
            row.Asked = want;
            Run(() => Switch(row.App, want), () => Source(), Show);
        }

        private void Show(IReadOnlyList<StartupApp> apps)
        {
            _none.Visibility = Shown(apps.Count == 0);
            FitUser();
            // The rows stay while the programs are the same, so the one in use keeps the keyboard and its place.
            if (_rows.Count == apps.Count && _rows.Zip(apps, (row, app) => row.App with { On = app.On } == app).All(same => same))
            {
                for (int i = 0; i < apps.Count; i++) _rows[i].Take(apps[i]);
                return;
            }
            _rows = [.. apps.Select(app => new Row(app))];
            _table.ItemsSource = _rows;
        }

        /// <summary>Gives the last column the width of its words, so none is cut off and the others share the rest. WPF's own
        /// automatic width stays as it was when the words change with the language.</summary>
        private void FitUser()
        {
            double Wide(string key, double size)
            {
                var words = new TextBlock { Text = Loc(key), FontFamily = _table.FontFamily, FontSize = size };
                TextOptions.SetTextFormattingMode(words, TextOptions.GetTextFormattingMode(_table));
                words.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return words.DesiredSize.Width;
            }
            const double Sides = 24, Arrow = 14;
            double wide = Math.Ceiling(Sides + Math.Max(Wide("Str_Col_ProcUser", 11) + Arrow,
                Math.Max(Wide("Str_Pc_AllUsers", _table.FontSize), Wide("Str_Pc_ThisAccount", _table.FontSize))));
            if (wide == _userWide) return;   // a width someone dragged it to stays
            _userWide = wide;
            _table.Columns[3].Width = wide;
        }

        private DataGrid BuildTable()
        {
            var table = PcTable.Build(NameKey);

            var on = new FrameworkElementFactory(typeof(SwitchBox));
            var look = new Style(typeof(SwitchBox), PcTable.Found("ThemeCheck"));
            var selected = new DataTrigger { Binding = new Binding(nameof(DataGridRow.IsSelected)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridRow), 1) }, Value = true };
            selected.Setters.Add(new Setter(SwitchBox.InkProperty, new DynamicResourceExtension("GridSelectedTextBrush")));
            look.Triggers.Add(selected);
            on.SetValue(StyleProperty, look);
            on.SetValue(MarginProperty, new Thickness(8, 0, 0, 0));
            on.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            on.SetValue(FocusableProperty, false);   // Space on the row turns it
            on.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(Row.On)) { Mode = BindingMode.OneWay });
            on.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Row.Name)));
            on.AddHandler(SwitchBox.AskedEvent, new RoutedEventHandler((sender, _) => Turn((Row)((SwitchBox)sender).DataContext)));
            // The least widths fit the narrowest window together, with no sideways scrolling.
            table.Columns.Add(PcTable.Column("Str_Pc_On", on, nameof(Row.On), new DataGridLength(64), least: 64));
            table.Columns.Add(PcTable.Column("Str_Col_ProcName", PcTable.Program(nameof(Row.Icon), nameof(Row.Name), nameof(Row.Tip)), nameof(Row.Name),
                new DataGridLength(1, DataGridLengthUnitType.Star), least: 96));
            table.Columns.Add(PcTable.Column("Str_Card_Folder", FolderLink(), nameof(Row.Folder), new DataGridLength(1.2, DataGridLengthUnitType.Star), least: 100));

            var user = PcTable.Text(nameof(Row.User), ours: true);
            table.Columns.Add(PcTable.Column("Str_Col_ProcUser", user, nameof(Row.User), new DataGridLength(112), least: 64));   // FitUser gives it its width
            // At 840 four columns leave a name about 35 letters. The window opens with less than that.
            PcTable.NamesFirst(table, (DataGridTemplateColumn)table.Columns[1],
                PcTable.Program(nameof(Row.Icon), nameof(Row.Name), nameof(Row.Tip), PcTable.Under(FolderLink(), nameof(Row.Folder))), 840, table.Columns[2]);

            table.PreviewKeyDown += (_, e) =>
            {
                if (table.SelectedItem is not Row row || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Control)) return;
                bool control = Keyboard.Modifiers == ModifierKeys.Control;
                if (e.Key == Key.Space && !control) Turn(row);
                else if (e.Key == Key.Enter && !control || e.Key == Key.O && control) OpenFolder(row.Folder);
                else return;
                e.Handled = true;
            };
            table.ContextMenu = new ContextMenu();   // or nothing asks for one
            table.ContextMenuOpening += (_, e) =>
            {
                e.Handled = true;
                if (table.SelectedItem is Row row) CardFor(row).IsOpen = true;
            };
            return table;
        }

        /// <summary>The program's folder, which opens with a click. It is underlined in the row's own color, so it still reads on a
        /// selected row in every theme.</summary>
        private FrameworkElementFactory FolderLink()
        {
            var run = new FrameworkElementFactory(typeof(System.Windows.Documents.Run));
            run.SetBinding(System.Windows.Documents.Run.TextProperty, new Binding(nameof(Row.Shown)) { Mode = BindingMode.OneWay });
            var link = new FrameworkElementFactory(typeof(Hyperlink));
            link.SetBinding(TextElement.ForegroundProperty, new Binding(nameof(Control.Foreground)) { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(DataGridCell), 1) });
            link.SetValue(FocusableProperty, false);
            link.AddHandler(Hyperlink.ClickEvent, new RoutedEventHandler((sender, _) => OpenFolder(((Row)((Hyperlink)sender).DataContext).Folder)));
            link.AppendChild(run);
            var folder = new FrameworkElementFactory(typeof(TextBlock));
            folder.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            folder.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            folder.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Left);
            folder.SetBinding(ToolTipProperty, new Binding(nameof(Row.Folder)));
            folder.AppendChild(link);
            return folder;
        }

        internal ContextMenu CardFor(Row row)
        {
            var card = CardMenus.TileCard();
            card.PlacementTarget = _table;
            var head = CardMenus.Slot();
            head.Tag = "cardhead";
            CardMenus.SetHeader(head, row.Icon == null ? null : new PixelImage { Source = row.Icon, Width = 32, Height = 32 }, row.Name, row.User);
            card.Items.Add(head);
            CardMenus.WatchKeyboardStart(card);
            card.Items.Add(CardMenus.Tiles(card,
            [
                CardMenus.Tile("on", 0xE7E8, "Str_Pc_On", null, "Space", () => Turn(row), on: row.On),
                CardMenus.Tile("location", 0xE838, "Str_Menu_ProcOpenLocation", "Str_Card_Folder", "Ctrl+O", () => OpenFolder(row.Folder), row.Folder.Length > 0),
                CardMenus.Tile("copy", 0xE8C8, "Str_Storage_CopyPath", "Str_Card_Copy", null, () => Copy(row.App.File), row.App.File.Length > 0),
            ]));
            return card;
        }

        private static void Copy(string path)
        {
            try { Clipboard.SetText(path); }
            catch (System.Runtime.InteropServices.ExternalException) { /* another program has the clipboard open */ }
        }

        /// <summary>One program in the table.</summary>
        internal sealed class Row(StartupApp app) : INotifyPropertyChanged
        {
            public StartupApp App { get; private set; } = app;
            public bool On => App.On;
            public string Name => App.Name;
            /// <summary>The whole name, which may not fit, and what Windows runs.</summary>
            public string Tip => Name + Environment.NewLine + App.Command;
            public string Folder => App.File.Length == 0 ? "" : Path.GetDirectoryName(App.File) ?? "";
            public string Shown => BidiText.Isolate(Folder) ?? "";
            public string User => Loc(App.Everyone ? "Str_Pc_AllUsers" : "Str_Pc_ThisAccount");
            public ImageSource? Icon => IconCache.ForProgram(App.File, 32);

            /// <summary>What the last press asked for, until Windows has been read again.</summary>
            internal bool? Asked { get; set; }

            public event PropertyChangedEventHandler? PropertyChanged;

            /// <summary>Says everything again, as the words may be in another language now.</summary>
            internal void Take(StartupApp app)
            {
                App = app;
                Asked = null;
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(""));
            }
        }
    }
}
