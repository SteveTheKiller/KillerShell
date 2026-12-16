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

        private readonly TextBlock _none = Note("Str_About_None");
        private readonly DataGrid _table;
        private IReadOnlyList<Row> _rows = [];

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
            var note = Note("Str_Pc_StartupNote");
            note.Margin = new Thickness(16, 8, 16, 10);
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
            // The rows stay while the programs are the same, so the one in use keeps the keyboard and its place.
            if (_rows.Count == apps.Count && _rows.Zip(apps, (row, app) => row.App with { On = app.On } == app).All(same => same))
            {
                for (int i = 0; i < apps.Count; i++) _rows[i].Take(apps[i]);
                return;
            }
            _rows = [.. apps.Select(app => new Row(app))];
            _table.ItemsSource = _rows;
        }

        private DataGrid BuildTable()
        {
            var table = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HeadersVisibility = DataGridHeadersVisibility.Column,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                ColumnHeaderHeight = 26, RowHeight = 30, AlternationCount = 2, FontSize = 13,
                RowStyle = Found("DarkDataGridRow"), CellStyle = Found("DarkDataGridCell"), ColumnHeaderStyle = Found("DarkDataGridColumnHeader"),
            };
            table.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            table.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "PaneBorderBrush");
            table.SetResourceReference(AutomationProperties.NameProperty, NameKey);

            var on = new FrameworkElementFactory(typeof(SwitchBox));
            on.SetResourceReference(StyleProperty, "ThemeCheck");
            on.SetValue(MarginProperty, new Thickness(8, 0, 0, 0));
            on.SetValue(HorizontalAlignmentProperty, HorizontalAlignment.Center);
            on.SetValue(FocusableProperty, false);   // Space on the row turns it
            on.SetBinding(System.Windows.Controls.Primitives.ToggleButton.IsCheckedProperty, new Binding(nameof(Row.On)) { Mode = BindingMode.OneWay });
            on.SetBinding(AutomationProperties.NameProperty, new Binding(nameof(Row.Name)));
            on.AddHandler(SwitchBox.AskedEvent, new RoutedEventHandler((sender, _) => Turn((Row)((SwitchBox)sender).DataContext)));
            // The least widths fit the narrowest window together, with no sideways scrolling.
            table.Columns.Add(Column("Str_Pc_On", on, nameof(Row.On), new DataGridLength(64), least: 64));

            var icon = new FrameworkElementFactory(typeof(Image));
            icon.SetBinding(Image.SourceProperty, new Binding(nameof(Row.Icon)));
            icon.SetValue(WidthProperty, 20.0);
            icon.SetValue(HeightProperty, 20.0);
            icon.SetValue(MarginProperty, new Thickness(0, 0, 8, 0));
            icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            icon.SetValue(DockPanel.DockProperty, Dock.Left);
            var name = Text(nameof(Row.Name));
            var both = new FrameworkElementFactory(typeof(DockPanel));
            both.SetBinding(ToolTipProperty, new Binding("App.Command"));
            both.AppendChild(icon);
            both.AppendChild(name);
            table.Columns.Add(Column("Str_Col_ProcName", both, nameof(Row.Name), new DataGridLength(1, DataGridLengthUnitType.Star), least: 96));

            // Underlined in the row's own color, so it still reads on a selected row in every theme.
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
            table.Columns.Add(Column("Str_Card_Folder", folder, nameof(Row.Folder), new DataGridLength(1.2, DataGridLengthUnitType.Star), least: 100));

            var user = Text(nameof(Row.User), ours: true);
            table.Columns.Add(Column("Str_Col_ProcUser", user, nameof(Row.User), new DataGridLength(0.6, DataGridLengthUnitType.Star), least: 112));

            table.PreviewKeyDown += (_, e) =>
            {
                if (table.SelectedItem is not Row row || Keyboard.Modifiers is not (ModifierKeys.None or ModifierKeys.Control)) return;
                bool control = Keyboard.Modifiers == ModifierKeys.Control;
                if (e.Key == Key.Space && !control) Turn(row);
                else if (e.Key == Key.Enter && !control || e.Key == Key.O && control) OpenFolder(row.Folder);
                else return;
                e.Handled = true;
            };
            table.PreviewMouseRightButtonDown += (_, e) =>
            {
                if (ItemsControl.ContainerFromElement(table, (DependencyObject)e.OriginalSource) is DataGridRow row) row.IsSelected = true;
            };
            table.ContextMenu = new ContextMenu();   // or nothing asks for one
            table.ContextMenuOpening += (_, e) =>
            {
                e.Handled = true;
                if (table.SelectedItem is Row row) CardFor(row).IsOpen = true;
            };
            return table;
        }

        internal ContextMenu CardFor(Row row)
        {
            var card = CardMenus.TileCard();
            card.PlacementTarget = _table;
            var head = CardMenus.Slot();
            head.Tag = "cardhead";
            CardMenus.SetHeader(head, row.Icon == null ? null : new Image { Source = row.Icon, Width = 32, Height = 32 }, row.Name, row.User);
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

        private static Style Found(string key) => (Style)Application.Current.FindResource(key);

        /// <param name="ours">True for KillerShell's own words, which already read the way the window does.</param>
        private static FrameworkElementFactory Text(string path, bool ours = false)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            text.SetBinding(TextBlock.TextProperty, new Binding(path) { Converter = ours ? null : BidiText.Converter });
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(VerticalAlignmentProperty, VerticalAlignment.Center);
            return text;
        }

        private static DataGridTemplateColumn Column(string key, FrameworkElementFactory cell, string sort, DataGridLength width, double least = 48)
        {
            var header = new TextBlock();
            header.SetResourceReference(TextBlock.TextProperty, key);
            return new DataGridTemplateColumn { Header = header, CellTemplate = new DataTemplate { VisualTree = cell }, Width = width, MinWidth = least, SortMemberPath = sort };
        }

        /// <summary>One program in the table.</summary>
        internal new sealed class Row(StartupApp app) : INotifyPropertyChanged
        {
            public StartupApp App { get; private set; } = app;
            public bool On => App.On;
            public string Name => App.Name;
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
