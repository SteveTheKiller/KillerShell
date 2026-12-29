using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>Every program that can be uninstalled, the Store's too, to look through, sort and uninstall.</summary>
    internal sealed class InstalledAppsPage : PcPage
    {
        /// <summary>Where the programs come from, and how one is removed. Tests put their own here.</summary>
        internal static Func<IReadOnlyList<InstalledProgram>> Source { get; set; } = InstalledPrograms.Read;
        internal static Func<InstalledProgram, bool> Remove { get; set; } = InstalledPrograms.Remove;

        private readonly TextBox _find = Field("FindInstalled");
        private readonly DataGrid _table;
        private readonly Button _uninstall;
        private IReadOnlyList<InstalledProgram> _programs = [];

        internal InstalledAppsPage()
        {
            RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            _table = BuildTable();
            Children.Add(ToolTabChrome.WrapTable(_table, "ToolContentBrush"));

            var label = new TextBlock { FontSize = PcRow.Text,VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 8, 0) };
            label.SetResourceReference(TextBlock.TextProperty, "Str_Card_Search");
            label.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            _find.SetResourceReference(AutomationProperties.NameProperty, "Str_Card_Search");
            _find.Width = 220;
            _find.TextChanged += (_, _) => Filter();
            _uninstall = Slow("UninstallProgram", "Str_Btn_Uninstall", 0xE74D, Uninstall);
            _uninstall.IsEnabled = false;
            var bar = new DockPanel { Margin = new Thickness(16, 8, 16, 8), LastChildFill = false };
            DockPanel.SetDock(_uninstall, Dock.Right);
            bar.Children.Add(_uninstall);
            var glass = Icon(0xE721);
            glass.Margin = new Thickness(0, 0, 8, 0);
            bar.Children.Add(glass);
            bar.Children.Add(label);
            bar.Children.Add(_find);
            SetRow(bar, 1);
            Children.Add(bar);
        }

        internal override string Id => "installed";
        internal override string NameKey => "Str_Pc_Installed";
        internal override int Glyph => 0xE71D;
        internal override string WindowsPage => "appsfeatures";
        internal override bool Fills => true;

        internal override void Refresh() => Run(() => true, () => Source(), Show);

        private void Show(IReadOnlyList<InstalledProgram> programs)
        {
            if (programs.SequenceEqual(_programs)) return;   // so the list stays where it was scrolled to
            _programs = programs;
            Filter();
        }

        private void Filter()
        {
            string wanted = _find.Text.Trim();
            var chosen = (_table.SelectedItem as Row)?.Program;
            var sort = _table.Items.SortDescriptions.ToList();
            var arrows = _table.Columns.Select(column => (Column: column, column.SortDirection)).ToList();
            var rows = _programs.Where(one => Has(one.Name) || Has(one.Publisher)).Select(one => new Row(one)).ToList();
            _table.ItemsSource = rows;   // which forgets both
            foreach (var by in sort) _table.Items.SortDescriptions.Add(by);
            foreach (var (column, direction) in arrows) column.SortDirection = direction;
            _table.SelectedItem = rows.FirstOrDefault(row => row.Program == chosen);

            bool Has(string text) => text.IndexOf(wanted, StringComparison.CurrentCultureIgnoreCase) >= 0;
        }

        private bool Uninstall()
        {
            if (_table.SelectedItem is not Row { Program: var program }) return false;
            if (!Agreed(string.Format(Loc("Str_Pc_UninstallAsk"), BidiText.Isolate(program.Name)), "Str_Btn_Uninstall")) return false;
            Run(() => Remove(program), () => Source(), Show);
            return true;
        }

        private DataGrid BuildTable()
        {
            var table = PcTable.Build(NameKey);
            // The least widths fit the narrowest window together, with no sideways scrolling.
            table.Columns.Add(PcTable.Column("Str_Col_ProcName", PcTable.Program(nameof(Row.Icon), nameof(Row.Name), nameof(Row.Name)), nameof(Row.Name), new DataGridLength(3, DataGridLengthUnitType.Star), least: 110));
            table.Columns.Add(PcTable.Column("Str_Pc_Publisher", PcTable.Text(nameof(Row.Publisher), tip: true), nameof(Row.Publisher), new DataGridLength(1.3, DataGridLengthUnitType.Star), least: 80));
            table.Columns.Add(PcTable.Column("Str_Pc_Version", PcTable.Text(nameof(Row.Version), tip: true), nameof(Row.Version), new DataGridLength(1, DataGridLengthUnitType.Star), least: 64));
            table.Columns.Add(PcTable.Column("Str_StRpt_Size", PcTable.Text(nameof(Row.Size)), nameof(Row.Bytes), new DataGridLength(80), least: 64));
            table.Columns.Add(PcTable.Column("Str_Pc_InstalledOn", PcTable.Text(nameof(Row.Day)), nameof(Row.When), new DataGridLength(96), least: 80));
            // At 690 five columns leave a name about 35 letters. The window opens with less than that.
            PcTable.NamesFirst(table, (DataGridTemplateColumn)table.Columns[0],
                PcTable.Program(nameof(Row.Icon), nameof(Row.Name), nameof(Row.Name), PcTable.Under(PcTable.Text(nameof(Row.Maker), ours: true, tip: true), nameof(Row.Maker))),
                690, table.Columns[1], table.Columns[2]);
            table.SelectionChanged += (_, _) => _uninstall.IsEnabled = table.SelectedItem is Row;
            table.PreviewKeyDown += (_, e) =>
            {
                if (e.Key != Key.Delete || table.SelectedItem is not Row) return;
                e.Handled = true;
                _uninstall.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            };
            return table;
        }

        /// <summary>One program in the table.</summary>
        internal sealed class Row(InstalledProgram program)
        {
            public InstalledProgram Program { get; } = program;
            public string Name => Program.Name;
            public string Publisher => Program.Publisher;
            public string Version => Program.Version;
            /// <summary>The publisher and the version, for the line under the name.</summary>
            public string Maker => string.Join(" · ", new[] { Publisher, Version }.Where(part => part.Length > 0).Select(BidiText.Isolate));
            public long Bytes => Program.Size;
            public string Size => Program.Size > 0 ? StorageAnalysisLogic.FormatSize(Program.Size) : "";
            public DateTime When => Program.Installed ?? DateTime.MinValue;
            public string Day => Program.Installed?.ToString("d") ?? "";
            public ImageSource? Icon => Program.Package.Length > 0 ? Picture(Program.Icon) : IconCache.ForProgram(!ShortcutTarget.IsRemote(Program.Icon) && File.Exists(Program.Icon) ? Program.Icon : "", 32);

            /// <summary>A Store app's icon is a picture in its own folder.</summary>
            private static ImageSource? Picture(string file)
            {
                try
                {
                    if (!File.Exists(file)) return IconCache.ForProgram("", 32);
                    var picture = new BitmapImage();
                    picture.BeginInit();
                    picture.CacheOption = BitmapCacheOption.OnLoad;
                    picture.DecodePixelWidth = 40;
                    picture.UriSource = new Uri(file);
                    picture.EndInit();
                    picture.Freeze();
                    return picture;
                }
                catch (Exception error) when (error is IOException or NotSupportedException or UnauthorizedAccessException) { return IconCache.ForProgram("", 32); }
            }
        }
    }
}
