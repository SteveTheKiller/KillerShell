using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell.Tools
{
    /// <summary>The table of a PC Settings page that is a list of programs.</summary>
    internal static class PcTable
    {
        internal static DataGrid Build(string nameKey)
        {
            var table = new DataGrid
            {
                AutoGenerateColumns = false, IsReadOnly = true, Background = Brushes.Transparent, BorderThickness = new Thickness(0),
                GridLinesVisibility = DataGridGridLinesVisibility.Horizontal, HeadersVisibility = DataGridHeadersVisibility.Column,
                SelectionMode = DataGridSelectionMode.Single, SelectionUnit = DataGridSelectionUnit.FullRow,
                ColumnHeaderHeight = 26, RowHeight = 30, AlternationCount = 2, FontSize = PcRow.Text,
                RowStyle = Found("DarkDataGridRow"), CellStyle = Found("DarkDataGridCell"), ColumnHeaderStyle = Found("DarkDataGridColumnHeader"),
                HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,   // the columns share the width out, and rounding it at 110% scaling would bring the bar up
            };
            table.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            table.SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "PaneBorderBrush");
            table.SetResourceReference(AutomationProperties.NameProperty, nameKey);
            table.PreviewMouseRightButtonDown += (_, e) =>
            {
                if (ItemsControl.ContainerFromElement(table, (DependencyObject)e.OriginalSource) is DataGridRow row) row.IsSelected = true;
            };
            return table;
        }

        /// <summary>Names come first: in a table narrower than <paramref name="roomy"/>, <paramref name="others"/> give their room to
        /// the names, and <paramref name="both"/> is the name's cell with what they said on a line under it.</summary>
        internal static void NamesFirst(DataGrid table, DataGridTemplateColumn name, FrameworkElementFactory both, double roomy, params DataGridColumn[] others)
        {
            var alone = name.CellTemplate;
            var together = new DataTemplate { VisualTree = both };
            var share = name.Width;
            table.SizeChanged += (_, e) =>
            {
                bool wide = e.NewSize.Width >= roomy;
                var wanted = wide ? alone : together;
                if (name.CellTemplate == wanted) return;
                name.CellTemplate = wanted;
                table.RowHeight = wide ? 30 : 42;
                foreach (var other in others) other.Visibility = wide ? Visibility.Visible : Visibility.Collapsed;
                // When the table got narrower, WPF takes the difference off the columns a moment later, though the others gave more
                // than that already, and the name is left at its least width. So it gets its share again after that.
                table.Dispatcher.BeginInvoke(new Action(() =>
                {
                    name.Width = name.MinWidth;
                    name.Width = share;
                }), DispatcherPriority.Input);
            };
        }

        /// <summary>Makes a cell's text the smaller line under a name. It is in the row's own color, so it still reads on a selected
        /// row in every theme, and takes no room when there is nothing to say.</summary>
        internal static FrameworkElementFactory Under(FrameworkElementFactory text, string path)
        {
            var empty = new DataTrigger { Binding = new Binding(path), Value = "" };
            empty.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
            var style = new Style(typeof(TextBlock));
            style.Triggers.Add(empty);
            text.SetValue(FrameworkElement.StyleProperty, style);
            text.SetValue(TextBlock.FontSizeProperty, 11.0);
            text.SetValue(UIElement.OpacityProperty, 0.8);
            return text;
        }

        /// <summary>A program's icon and name, with <paramref name="under"/> on a second line.</summary>
        internal static FrameworkElementFactory Program(string iconPath, string namePath, string tipPath, FrameworkElementFactory? under = null)
        {
            var icon = new FrameworkElementFactory(typeof(Controls.PixelImage));
            icon.SetBinding(Image.SourceProperty, new Binding(iconPath));
            icon.SetValue(FrameworkElement.WidthProperty, 20.0);
            icon.SetValue(FrameworkElement.HeightProperty, 20.0);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            icon.SetValue(DockPanel.DockProperty, Dock.Left);
            var both = new FrameworkElementFactory(typeof(DockPanel));
            both.SetBinding(FrameworkElement.ToolTipProperty, new Binding(tipPath));
            both.AppendChild(icon);
            if (under == null) both.AppendChild(Text(namePath));
            else
            {
                var lines = new FrameworkElementFactory(typeof(StackPanel));
                lines.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
                lines.AppendChild(Text(namePath));
                lines.AppendChild(under);
                both.AppendChild(lines);
            }
            return both;
        }

        /// <param name="ours">True for KillerShell's own words, which already read the way the window does.</param>
        /// <param name="tip">Shows the whole text as a tooltip too, for a column that is often too narrow for it.</param>
        internal static FrameworkElementFactory Text(string path, bool ours = false, bool tip = false)
        {
            var text = new FrameworkElementFactory(typeof(TextBlock));
            if (tip) text.SetBinding(FrameworkElement.ToolTipProperty, new Binding(path));
            text.SetBinding(TextBlock.TextProperty, new Binding(path) { Converter = ours ? null : BidiText.Converter });
            text.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
            text.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            return text;
        }

        internal static DataGridTemplateColumn Column(string key, FrameworkElementFactory cell, string sort, DataGridLength width, double least = 48)
        {
            var header = new TextBlock();
            header.SetResourceReference(TextBlock.TextProperty, key);
            return new DataGridTemplateColumn { Header = header, CellTemplate = new DataTemplate { VisualTree = cell }, Width = width, MinWidth = least, SortMemberPath = sort };
        }

        internal static Style Found(string key) => (Style)Application.Current.FindResource(key);
    }
}
