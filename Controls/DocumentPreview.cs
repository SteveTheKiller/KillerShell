using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using KillerShell.Services;

namespace KillerShell
{
    /// <summary>
    /// A document to scroll through in the details strip: the pages of a PDF, the text of a Word or text file, or the cells
    /// of a workbook with a list to pick the sheet. Rows are made as they scroll into view, and so are a PDF's pages.
    /// </summary>
    public sealed class DocumentPreview : DockPanel
    {
        private const double Edge = 8;

        private static readonly FontFamily Code = new("Cascadia Mono, Consolas, Courier New");

        private readonly ComboBox _sheets = new() { Margin = new Thickness(0, 0, 0, 4), Visibility = Visibility.Collapsed };
        private readonly Rows _rows;
        private string _path = "";
        private PreviewDocument? _document;

        public DocumentPreview()
        {
            Visibility = Visibility.Collapsed;
            _rows = new Rows(this);
            _sheets.SelectionChanged += (_, _) => ShowSheet();
            _sheets.SetResourceReference(AutomationProperties.NameProperty, "Str_Preview_Name");
            SetDock(_sheets, Dock.Top);
            var surface = new Border { BorderThickness = new Thickness(1), Child = _rows, ClipToBounds = true };
            surface.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            surface.SetResourceReference(Controls.PaneEdge.LineProperty, "PaneBorderBrush");
            Children.Add(_sheets);
            Children.Add(surface);
        }

        internal bool IsShowing => _document != null;

        internal void Show(string path, PreviewDocument document)
        {
            _path = path;
            _document = document;
            bool sheets = document.Kind == PreviewKind.Sheets;
            // A sheet is wider than the strip. Everything else is fitted to it.
            _rows.Sideways = sheets;
            _rows.ClearValue(FlowDirectionProperty);
            _sheets.ItemsSource = sheets ? document.Sheets.Select(sheet => sheet.Name).ToList() : null;
            _sheets.Visibility = sheets && document.Sheets.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            if (sheets) _sheets.SelectedIndex = 0;
            else
                _rows.Fill(document.Kind == PreviewKind.Pages
                    ? document.Pages.Select((shape, number) => (object)new Page(number, shape))
                    : document.Blocks, document.Partial);
            Visibility = Visibility.Visible;
        }

        internal void Clear()
        {
            if (_document == null) return;
            _document = null;
            Visibility = Visibility.Collapsed;
            _sheets.ItemsSource = null;
            _rows.Fill([], partial: false);
        }

        private void ShowSheet()
        {
            if (_document == null || _sheets.SelectedIndex < 0 || _sheets.SelectedIndex >= _document.Sheets.Count) return;
            var sheet = _document.Sheets[_sheets.SelectedIndex];
            // Scrolling sideways starts at the sheet's first column, whichever way the window reads.
            _rows.FlowDirection = sheet.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            var widths = Widths(sheet);
            _rows.Fill(sheet.Rows.Select(cells => new SheetRow(cells, widths, sheet.RightToLeft)), _document.Partial);
        }

        /// <summary>Each column as wide as its longest value, up to a limit.</summary>
        private double[] Widths(PreviewSheet sheet)
        {
            const double Narrowest = 48, Widest = 240;
            var longest = new List<string>();
            foreach (var row in sheet.Rows)
                for (int i = 0; i < row.Length; i++)
                {
                    if (i == longest.Count) longest.Add("");
                    if (row[i].Text.Length > longest[i].Length) longest[i] = row[i].Text;
                }
            var face = new Typeface((FontFamily)FindResource("UiFont"), FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            return [.. longest.Select(text => Math.Ceiling(Math.Min(Widest, Math.Max(Narrowest,
                new FormattedText(text, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, face, 11.5, Brushes.Black, dpi).Width + 14))))];
        }

        private sealed record Page(int Number, double Shape);

        private sealed record SheetRow(PreviewCell[] Cells, double[] Widths, bool RightToLeft);

        private sealed class Notice { }

        // ── One row of each kind ─────────────────────────────────

        private FrameworkElement Build(object item) => item switch
        {
            Page page => new PageView(_path, page.Number, page.Shape),
            SheetRow row => SheetCells(row),
            PreviewBlock { Picture.Length: > 0 } block => Picture(block.Picture),
            PreviewBlock { Cells.Length: > 0 } block => TableCells(block),
            PreviewBlock block => Paragraph(block, _document?.Kind == PreviewKind.Lines),
            _ => PartialNotice(),
        };

        private static TextBlock Text(double size, string font = "UiFont")
        {
            var text = new TextBlock { FontSize = size, TextWrapping = TextWrapping.Wrap };
            text.SetResourceReference(TextBlock.FontFamilyProperty, font);
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            return text;
        }

        private static FrameworkElement Paragraph(PreviewBlock block, bool code)
        {
            var text = Text(block.Heading switch { 1 => 18, 2 => 16, 3 => 14, _ => code ? 11.5 : 12.5 });
            var direction = block.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (code)
            {
                text.FontFamily = Code;
                text.Text = block.Runs[0].Text.Length == 0 ? " " : block.Runs[0].Text;
                text.Margin = new Thickness(Edge, 0, Edge, 0);
                text.FlowDirection = direction;
                return text;
            }
            foreach (var run in block.Runs)
                text.Inlines.Add(new Run(run.Text)
                {
                    FontWeight = run.Bold || block.Heading > 0 ? FontWeights.Bold : FontWeights.Normal,
                    FontStyle = run.Italic ? FontStyles.Italic : FontStyles.Normal,
                });
            if (block.Marker.Length == 0)
            {
                text.Margin = new Thickness(Edge, block.Heading > 0 ? 8 : 3, Edge, 4);
                text.FlowDirection = direction;
                return text;
            }
            var marker = Text(12.5);
            marker.Text = block.Marker;
            marker.MinWidth = 20;
            marker.Margin = new Thickness(0, 0, 4, 0);
            DockPanel.SetDock(marker, Dock.Left);
            return new DockPanel
            {
                Margin = new Thickness(Edge + 8 + block.Indent * 18, 1, Edge, 2), FlowDirection = direction, Children = { marker, text },
            };
        }

        private static FrameworkElement TableCells(PreviewBlock block)
        {
            var grid = new Grid { Margin = new Thickness(Edge, 0, Edge, 0), FlowDirection = block.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            for (int i = 0; i < block.Cells.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
                var text = Text(12);
                text.Text = block.Cells[i];
                text.Margin = new Thickness(5, 2, 5, 3);
                grid.Children.Add(Cell(text, i));
            }
            return grid;
        }

        private static FrameworkElement SheetCells(SheetRow row)
        {
            // Every row has the full width, so the sideways scrollbar doesn't change length on the way down.
            var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Left, MinHeight = 21, FlowDirection = row.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            for (int i = 0; i < row.Widths.Length; i++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(row.Widths[i]) });
                var text = Text(11.5);
                text.TextWrapping = TextWrapping.NoWrap;
                text.TextTrimming = TextTrimming.CharacterEllipsis;
                text.VerticalAlignment = VerticalAlignment.Center;
                text.Margin = new Thickness(5, 2, 5, 2);
                if (i < row.Cells.Length)
                {
                    var cell = row.Cells[i];
                    text.Text = cell.Text.Replace("\r", "").Replace('\n', ' ');
                    if (cell.IsNumber) { text.TextAlignment = TextAlignment.Right; text.FlowDirection = FlowDirection.LeftToRight; }
                    if (cell.Text.Length > 30) text.ToolTip = cell.Text;
                }
                grid.Children.Add(Cell(text, i));
            }
            return grid;
        }

        private static Border Cell(TextBlock text, int column)
        {
            var cell = new Border { BorderThickness = new Thickness(0, 0, 1, 1), Child = text };
            cell.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            Grid.SetColumn(cell, column);
            return cell;
        }

        private static FrameworkElement Picture(byte[] bytes)
        {
            var image = new Image { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(Edge, 4, Edge, 6) };
            try
            {
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.StreamSource = new MemoryStream(bytes);
                picture.EndInit();
                image.Source = picture;
            }
            catch (Exception error) when (error is NotSupportedException or IOException or ArgumentException) { }
            return image;
        }

        private static FrameworkElement PartialNotice()
        {
            var text = Text(11);
            text.SetResourceReference(TextBlock.TextProperty, "Str_Preview_Partial");
            text.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            text.Margin = new Thickness(Edge, 10, Edge, 10);
            return text;
        }

        // ── The list ─────────────────────────────────────────────

        private sealed class Row : Border { }

        private sealed class Rows : ItemsControl
        {
            private readonly DocumentPreview _owner;
            private readonly ScrollViewer _scroll;

            internal Rows(DocumentPreview owner)
            {
                _owner = owner;
                VirtualizingPanel.SetIsVirtualizing(this, true);
                VirtualizingPanel.SetScrollUnit(this, ScrollUnit.Pixel);
                ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
                var scroll = new FrameworkElementFactory(typeof(ScrollViewer), "Scroll");
                scroll.SetResourceReference(StyleProperty, "BareScrollViewer");   // without the white square where two scrollbars meet
                scroll.SetValue(ScrollViewer.CanContentScrollProperty, true);
                scroll.SetValue(ScrollViewer.VerticalScrollBarVisibilityProperty, ScrollBarVisibility.Auto);
                scroll.AppendChild(new FrameworkElementFactory(typeof(ItemsPresenter)));
                Template = new ControlTemplate(typeof(ItemsControl)) { VisualTree = scroll };
                ApplyTemplate();
                _scroll = (ScrollViewer)Template.FindName("Scroll", this);
                // The arrow and page keys scroll it once it has the focus.
                Focusable = false;
                _scroll.Focusable = true;
                _scroll.SetResourceReference(AutomationProperties.NameProperty, "Str_Preview_Name");
            }

            internal bool Sideways
            {
                set => _scroll.HorizontalScrollBarVisibility = value ? ScrollBarVisibility.Auto : ScrollBarVisibility.Disabled;
            }

            internal void Fill(IEnumerable<object> items, bool partial)
            {
                List<object> rows = [.. items];
                if (partial) rows.Add(new Notice());
                ItemsSource = rows;
                _scroll.ScrollToTop();
                _scroll.ScrollToLeftEnd();
            }

            protected override bool IsItemItsOwnContainerOverride(object item) => false;
            protected override DependencyObject GetContainerForItemOverride() => new Row();

            protected override void PrepareContainerForItemOverride(DependencyObject element, object item)
            {
                var row = (Row)element;
                var content = _owner.Build(item);
                // The row turns with its content. A margin belongs to the side the row starts on, so a list in a left-to-right
                // document would lose its indent in a right-to-left window. The notice is the window's own text.
                if (item is not Notice) row.FlowDirection = content.FlowDirection;
                row.Child = content;
            }

            protected override void ClearContainerForItemOverride(DependencyObject element, object item)
            {
                var row = (Row)element;
                (row.Child as PageView)?.Cancel();
                row.Child = null;
            }
        }

        // ── A page of a PDF ──────────────────────────────────────

        /// <summary>White paper of the right shape, with the page drawn on it once it arrives.</summary>
        private sealed class PageView : Border
        {
            private const int Step = 160, Widest = 1920;

            private readonly string _path;
            private readonly int _number;
            private readonly double _shape;
            private readonly Image _picture = new() { Stretch = Stretch.Fill };
            private HelperTicket<BitmapSource>? _ticket;
            private int _asked;
            private bool _gone;

            internal PageView(string path, int number, double shape)
            {
                _path = path;
                _number = number;
                _shape = shape;
                Background = Brushes.White;
                FlowDirection = FlowDirection.LeftToRight;
                Margin = new Thickness(Edge, number == 0 ? Edge : 0, Edge, Edge);
                RenderOptions.SetBitmapScalingMode(_picture, BitmapScalingMode.HighQuality);
                Child = _picture;
            }

            protected override Size MeasureOverride(Size available)
            {
                double width = double.IsInfinity(available.Width) ? 300 : available.Width;
                var size = new Size(width, Math.Round(width * _shape));
                _picture.Measure(size);
                return size;
            }

            protected override Size ArrangeOverride(Size size)
            {
                _picture.Arrange(new Rect(size));
                if (size.Width > 1) Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(Ask));
                return size;
            }

            /// <summary>Asks for a picture at this size, in steps so that dragging the strip wider doesn't draw it over and over.</summary>
            private void Ask()
            {
                if (_gone || PresentationSource.FromVisual(this)?.RootVisual is not Visual root) return;
                double pixels = TransformToAncestor(root).TransformBounds(new Rect(RenderSize)).Width * VisualTreeHelper.GetDpi(this).DpiScaleX;
                int width = Math.Min(Widest, (int)Math.Ceiling(pixels / Step) * Step);
                if (width <= _asked) return;
                _asked = width;
                _ticket?.Cancel();
                _ticket = PreviewPages.Shared.Load(_path, _number, width, picture => Dispatcher.BeginInvoke(new Action(() =>
                {
                    if (!_gone && picture != null) _picture.Source = picture;
                })));
            }

            internal void Cancel()
            {
                _gone = true;
                _ticket?.Cancel();
            }
        }
    }
}
