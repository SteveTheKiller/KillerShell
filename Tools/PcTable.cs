using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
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
                ColumnHeaderHeight = 26, RowHeight = 30, AlternationCount = 2, FontSize = 13,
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

        /// <summary>A program's icon and name.</summary>
        internal static FrameworkElementFactory Program(string iconPath, string namePath, string tipPath)
        {
            var icon = new FrameworkElementFactory(typeof(Image));
            icon.SetBinding(Image.SourceProperty, new Binding(iconPath));
            icon.SetValue(FrameworkElement.WidthProperty, 20.0);
            icon.SetValue(FrameworkElement.HeightProperty, 20.0);
            icon.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 8, 0));
            icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);
            icon.SetValue(DockPanel.DockProperty, Dock.Left);
            var both = new FrameworkElementFactory(typeof(DockPanel));
            both.SetBinding(FrameworkElement.ToolTipProperty, new Binding(tipPath));
            both.AppendChild(icon);
            both.AppendChild(Text(namePath));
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

        private static Style Found(string key) => (Style)Application.Current.FindResource(key);
    }
}
