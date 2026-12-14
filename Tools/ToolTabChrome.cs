using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using KillerShell.Shell;

namespace KillerShell.Tools
{
    /// <summary>
    /// The 98SE tier treatment for the code-built tool tabs (Event Viewer, Processes/Services,
    /// Registry Editor). WrapBar puts a control's filter/address row on the same RAISED menu-bar
    /// tier every other tab kind has: an opaque PaneBrush face plus the BarEdge highlight and
    /// shadow, both zero-thickness on every ordinary theme so nothing moves there. WrapContent
    /// sinks a content area into the same four-border crossed well the sidebar tree and the file
    /// listing use, over a face brush that is Transparent on every ordinary theme.
    /// </summary>
    /// <summary>
    /// Solid backing under an inked tool face. At app size the face's first device row is part covered, and on
    /// Trash Polka the lighter results surface showed through there as a line under the active tab. The backing
    /// takes the face's own solid brush, ToolBarBrush.
    /// </summary>
    public sealed class ToolFaceBacking : Border
    {
        public ToolFaceBacking()
        {
            IsHitTestVisible = false;
            Loaded += (_, _) => { Paint(); Services.ThemeManager.ThemeChanged += Paint; };
            Unloaded += (_, _) => Services.ThemeManager.ThemeChanged -= Paint;
        }

        private void Paint() => SetResourceReference(BackgroundProperty, "ToolBarBrush");
    }

    internal static class ToolTabChrome
    {
        /// <summary>Raised menu-bar host: ToolBarBrush face under the bar, BarEdge ring over it.</summary>
        internal static Grid WrapBar(UIElement bar)
        {
            var host = new Grid();
            host.Children.Add(new ToolFaceBacking());
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "ToolBarBrush");
            // The face is the folder LocationRow's: the menu tier (ToolBarBrush), with its window-pinned stretch of the
            // ink on Trash Polka, so the bar is never the one flat gray strip on an inked tab (Steve, 2026-11-28).
            Controls.ThemeMotif.SetBaseBrush(face, "ToolBarBrush");
            Controls.ThemeMotif.SetMotifBrush(face, "MenuBackgroundBrush");
            Controls.ThemeMotif.SetPart(face, Controls.MotifPart.Window);
            host.Children.Add(face);
            // Grain over the opaque face, under the bar's controls - the same layering the
            // folder LocationRow uses (FilePane.xaml): an opaque face covers whatever grain is
            // painted below it, so the bar has to carry its own or it is the one flat,
            // textureless strip on the tab. GrainOpacity is 0 on 98SE, so this paints nothing
            // there.
            host.Children.Add(Grain());
            host.Children.Add(bar);
            host.Children.Add(Edge("BarEdgeBrush", "BarEdgeThickness", 3));
            host.Children.Add(Edge("BarEdgeDarkBrush", "BarEdgeDarkThickness", 3));
            host.SetValue(BarContentProperty, bar);
            FitBarMargin(host, false);
            return host;
        }

        private static readonly DependencyProperty BarContentProperty = DependencyProperty.RegisterAttached(
            "BarContent", typeof(FrameworkElement), typeof(ToolTabChrome), new PropertyMetadata(null));

        /// <summary>
        /// The bar keeps 4px on three sides, as the folder LocationRow does, and drops it on the side facing the
        /// table: the header band is the same face, so that gap read as padding above the header (Steve, 2026-11-28).
        /// Bottom bars flip it. Every toolbar is 4 (Steve, 2026-11-29).
        /// </summary>
        private static void FitBarMargin(DependencyObject host, bool bottom)
        {
            double foot = (double)host.GetValue(BarFootProperty);
            if (host.GetValue(BarContentProperty) is FrameworkElement bar)
                bar.Margin = bottom ? new Thickness(4, foot, 4, 4) : new Thickness(4, 4, 4, foot);
        }

        private static readonly DependencyProperty BarFootProperty = DependencyProperty.RegisterAttached(
            "BarFoot", typeof(double), typeof(ToolTabChrome), new PropertyMetadata(0.0));

        /// <summary>
        /// A bar that sits over a side list as well as a table keeps its face below the box on the side facing the
        /// content too, so the list starts that far under the box (Registry, Steve 2026-11-29).
        /// </summary>
        internal static void SetBarFoot(Grid barHost, double foot)
        {
            barHost.SetValue(BarFootProperty, foot);
            FitBarMargin(barHost, false);
        }

        private static readonly DependencyProperty HeaderFilletProperty = DependencyProperty.RegisterAttached(
            "HeaderFillet", typeof(System.Action), typeof(ToolTabChrome), new PropertyMetadata(null));

        /// <summary>
        /// The curve where a table's header band leaves the bar above it, the way a tab's foot curves into its page
        /// (Steve, 2026-11-29). Same face as the bar: solid backing, the window-pinned ink and grain, clipped to a
        /// quarter round cut out of a square at the tab's corner radius. It sits just left of the table host's top
        /// edge, so add it to that host. Shown only while the bar is on top; a flat theme's radius of 0 draws nothing.
        /// </summary>
        internal static FrameworkElement HeaderFillet(Grid root)
        {
            var fillet = new Grid
            {
                IsHitTestVisible = false,
                HorizontalAlignment = HorizontalAlignment.Left,
                VerticalAlignment = VerticalAlignment.Top,
            };
            fillet.Children.Add(new ToolFaceBacking());
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "ToolBarBrush");
            Controls.ThemeMotif.SetBaseBrush(face, "ToolBarBrush");
            Controls.ThemeMotif.SetMotifBrush(face, "MenuBackgroundBrush");
            Controls.ThemeMotif.SetPart(face, Controls.MotifPart.Window);
            fillet.Children.Add(face);
            fillet.Children.Add(Grain());
            void Fit()
            {
                double r = fillet.TryFindResource("TabCornerRadius") is CornerRadius c ? c.TopLeft : 0;
                fillet.Width = fillet.Height = r;
                fillet.Margin = new Thickness(-r, 0, 0, 0);
                fillet.Visibility = r > 0 && !(bool)root.GetValue(BarsAtBottomProperty) ? Visibility.Visible : Visibility.Collapsed;
                if (r <= 0) return;
                var square = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, r, r));
                var round = new System.Windows.Media.EllipseGeometry(new Point(0, r), r, r);
                fillet.Clip = new System.Windows.Media.CombinedGeometry(System.Windows.Media.GeometryCombineMode.Exclude, square, round);
            }
            fillet.Loaded += (_, _) => { Fit(); Services.ThemeManager.ThemeChanged += Fit; };
            fillet.Unloaded += (_, _) => Services.ThemeManager.ThemeChanged -= Fit;
            root.SetValue(HeaderFilletProperty, (System.Action)Fit);
            return fillet;
        }

        /// <summary>How many of a tool's top rows are its bars (the filter or address row, and Registry's find bar).</summary>
        internal static readonly DependencyProperty BarRowsProperty = DependencyProperty.RegisterAttached(
            "BarRows", typeof(int), typeof(ToolTabChrome), new PropertyMetadata(0));
        private static readonly DependencyProperty BarsAtBottomProperty = DependencyProperty.RegisterAttached(
            "BarsAtBottom", typeof(bool), typeof(ToolTabChrome), new PropertyMetadata(false));

        internal static void SetBarRows(Grid root, int rows) => root.SetValue(BarRowsProperty, rows);

        /// <summary>True when the tool's bar shows between this part of its page and the tabs at the bottom.</summary>
        internal static bool HasBarBelow(DependencyObject? part)
        {
            for (; part != null; part = System.Windows.Media.VisualTreeHelper.GetParent(part))
                if (part is Grid root && (bool)root.GetValue(BarsAtBottomProperty))
                    return root.RowDefinitions[root.RowDefinitions.Count - 1].ActualHeight > 0.5;
            return false;
        }

        /// <summary>
        /// Tabs along the bottom take the tool's bars down with them, so the active tab still joins its bar (Steve,
        /// 2026-11-27). The bar rows go last in reverse order, the main bar against the tabs and the find bar above it,
        /// and every other row moves up by as many. A layer spanning every row, the grain, stays where it is.
        /// </summary>
        internal static void PlaceBars(Grid root, bool bottom)
        {
            int k = (int)root.GetValue(BarRowsProperty);
            int n = root.RowDefinitions.Count;
            if (k <= 0 || k >= n || (bool)root.GetValue(BarsAtBottomProperty) == bottom) return;
            // Old row -> new row going down; the inverse coming back up.
            int Down(int r) => r >= k ? r - k : n - 1 - r;
            int Up(int r) => r < n - k ? r + k : n - 1 - r;
            System.Func<int, int> map = bottom ? Down : Up;

            var defs = new RowDefinition[n];
            for (int r = 0; r < n; r++) defs[map(r)] = root.RowDefinitions[r];
            root.RowDefinitions.Clear();
            foreach (var def in defs) root.RowDefinitions.Add(def);
            foreach (UIElement child in root.Children)
            {
                FitBarMargin(child, bottom);
                FlipBarEdges(child, bottom);
                if (Grid.GetRowSpan(child) >= n) continue;
                Grid.SetRow(child, map(Grid.GetRow(child)));
            }
            root.SetValue(BarsAtBottomProperty, bottom);
            (root.GetValue(HeaderFilletProperty) as System.Action)?.Invoke();
        }

        /// <summary>Trash Polka: the tool tab's PaneBrush root shows its window-pinned stretch of the ink at the
        /// screen strength (ThemeMotif.Screen), under the tables' translucent rows. Other themes keep the plain
        /// pane. Processes, Services, Events, Registry and Storage all take it (Steve 2026-11-21).</summary>
        internal static void Ink(FrameworkElement root)
        {
            Controls.ThemeMotif.SetBaseBrush(root, "PaneBrush");
            Controls.ThemeMotif.SetScreen(root, true);
            Controls.ThemeMotif.SetPart(root, Controls.MotifPart.Window);
        }

        /// <summary>Film grain overlay for an opaque tool-tab surface. Non-hit-testable, sized
        /// by its host; the caller sets Grid.SetRowSpan when it must cover multiple rows.</summary>
        internal static Border Grain()
        {
            var g = new Border { IsHitTestVisible = false };
            g.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            g.SetResourceReference(UIElement.OpacityProperty, "GrainOpacity");
            return g;
        }

        /// <summary>The card the Performance panels and the settings groups sit on.</summary>
        internal static Border Card(FrameworkElement body, Thickness inset)
        {
            var radius = new CornerRadius(Services.ThemeManager.Radius("ChartCornerRadius", 4));

            // The card's own grain layer, under its content and over its own opaque face. The tab's root paints grain,
            // but an opaque card sits on top of that and covers it, so without this the cards were the flat, textureless
            // surfaces on an otherwise textured tab. GrainOpacity is 0 on 98SE, so this paints nothing there.
            var grain = Grain();
            // Match the card's rounding: a Border does not clip its child, so a square grain rectangle would paint
            // noise into the four rounded corners the face leaves empty.
            grain.CornerRadius = radius;

            // The inset is on the body and not the Border's padding, which would inset the grain too and leave an
            // untextured ring inside the card's edge.
            body.Margin = inset;
            var host = new Grid();
            host.Children.Add(grain);
            host.Children.Add(body);
            // A Performance box's trace runs to the card's edges, so the content is clipped to the card's inner
            // rounding; a Border never clips its child, and the trace's fill would square off the bottom corners.
            host.SizeChanged += (_, e) =>
            {
                double r = System.Math.Max(0, radius.BottomLeft - 1);
                host.Clip = new System.Windows.Media.RectangleGeometry(new Rect(e.NewSize), r, r);
            };

            var card = new Border { CornerRadius = radius, BorderThickness = new Thickness(1), Child = host };
            card.SetResourceReference(Border.BackgroundProperty, "MonitorCellBrush");
            // Trash Polka: each card shows its window-pinned stretch of the ink on the darker face, at the faint tile
            // strength so what it says sits clear of it; other themes keep the plain card.
            Controls.ThemeMotif.SetBaseBrush(card, "MonitorCellBrush");
            Controls.ThemeMotif.SetCell(card, true);
            Controls.ThemeMotif.SetPart(card, Controls.MotifPart.Window);
            card.SetResourceReference(Border.BorderBrushProperty, "PaneBorderBrush");
            return card;
        }

        /// <summary>Sunken well host: an optional face (Transparent off 98SE) under the content,
        /// the double crossed bevel over it.</summary>
        internal static Grid WrapContent(UIElement content, string faceKey)
        {
            var host = new Grid();
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, faceKey);
            host.Children.Add(face);
            host.Children.Add(content);
            host.Children.Add(Edge("PaneBevelDarkBrush", "PaneBevelLightThickness", 5));
            host.Children.Add(Edge("PaneBevelLightBrush", "PaneBevelDarkThickness", 5));
            host.Children.Add(Inner("PaneBevelDark2Brush", "PaneBevel2LightThickness"));
            host.Children.Add(Inner("PaneBevelLight2Brush", "PaneBevel2DarkThickness"));
            return host;
        }

        /// <summary>One square header band across the full table well, including its filler.</summary>
        internal static Grid WrapTable(DataGrid table, string faceKey)
        {
            // Trash Polka stops the table short of the well's foot (ToolTableInset), so the rows, their dividers and
            // their stripes never sit on the edge where a bottom tab row joins the page; the inked page meets it.
            table.SetResourceReference(FrameworkElement.MarginProperty, "ToolTableInset");
            // The kit's table template: the horizontal bar floats over the rows instead of reserving a strip along
            // the foot, and edge shadows mark more rows or columns past each side (Steve, 2026-11-28).
            table.SetResourceReference(Control.TemplateProperty, "ShadowDataGridTemplate");
            // The column headers are clear, so the band below paints the whole header row, grain included.
            var headerStyle = new Style(typeof(DataGridColumnHeader), table.ColumnHeaderStyle);
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
            headerStyle.Setters.Add(new EventSetter(FrameworkElement.LoadedEvent,
                new RoutedEventHandler(TableHeader_Loaded)));
            table.ColumnHeaderStyle = headerStyle;

            var host = WrapContent(table, faceKey);
            var band = new Border
            {
                Name = "ToolTableHeaderBand",
                VerticalAlignment = VerticalAlignment.Top,
                BorderThickness = new Thickness(0, 0, 0, 1),
                IsHitTestVisible = false,
                Child = Grain()
            };
            band.SetBinding(FrameworkElement.HeightProperty,
                new Binding(nameof(DataGrid.ColumnHeaderHeight)) { Source = table });
            // The header row is the bar's own face: PaneBrush, and the menu tier's window-pinned ink on Trash Polka,
            // so the bar, the active tab and the column header read as one band (Steve, 2026-11-27). It was
            // TableHeaderBrush, a second shade that sat between the bar and the rows like a stray strip.
            band.SetResourceReference(Border.BackgroundProperty, "ToolBarBrush");
            Controls.ThemeMotif.SetBaseBrush(band, "ToolBarBrush");
            Controls.ThemeMotif.SetMotifBrush(band, "MenuBackgroundBrush");
            Controls.ThemeMotif.SetPart(band, Controls.MotifPart.Window);
            band.SetResourceReference(Border.BorderBrushProperty, "HeaderLineBrush");
            // The bar's solid backing goes under the band too. Without it the ink sat over the well, so the page's
            // artwork showed through the header and it read as a different face from the bar (Steve, 2026-11-29).
            var backing = new ToolFaceBacking { VerticalAlignment = VerticalAlignment.Top };
            backing.SetBinding(FrameworkElement.HeightProperty,
                new Binding(nameof(DataGrid.ColumnHeaderHeight)) { Source = table });
            host.Children.Insert(1, backing);
            host.Children.Insert(2, band);
            return host;
        }

        // A header's own grain shows only while its face paints something (hover, pressed): at rest the face is clear
        // and the band's grain already shows through, so a second layer would double the texture.
        private static void TableHeader_Loaded(object sender, RoutedEventArgs e)
        {
            var header = (DataGridColumnHeader)sender;
            if (header.Template?.FindName("hdrBg", header) is not Border face || face.Child is not Grid content) return;
            foreach (UIElement child in content.Children)
                if (child is FrameworkElement element && element.Name == "ToolTableHeaderGrain") return;
            var grain = Grain();
            grain.Name = "ToolTableHeaderGrain";
            Grid.SetColumnSpan(grain, System.Math.Max(1, content.ColumnDefinitions.Count));
            // Undo the header's text inset so grain reaches the same edges as its face.
            grain.Margin = new Thickness(-face.Padding.Left, -face.Padding.Top, -face.Padding.Right, -face.Padding.Bottom);
            content.Children.Insert(0, grain);
            void Sync() => grain.Visibility = face.Background is System.Windows.Media.SolidColorBrush { Color.A: 0 } or null
                ? Visibility.Collapsed : Visibility.Visible;
            Sync();
            System.ComponentModel.DependencyPropertyDescriptor.FromProperty(Border.BackgroundProperty, typeof(Border))
                .AddValueChanged(face, (_, _) => Sync());
        }

        private static Border Edge(string brushKey, string thicknessKey, int z)
        {
            var b = new Border { IsHitTestVisible = false };
            b.SetResourceReference(Border.BorderBrushProperty, brushKey);
            b.SetResourceReference(Border.BorderThicknessProperty, thicknessKey);
            b.SetValue(EdgeKeyProperty, thicknessKey);
            Panel.SetZIndex(b, z);
            return b;
        }

        /// <summary>The thickness key of a bar edge, so PlaceBars can turn the edge over with its bar.</summary>
        private static readonly DependencyProperty EdgeKeyProperty = DependencyProperty.RegisterAttached(
            "EdgeKey", typeof(string), typeof(ToolTabChrome), new PropertyMetadata(null));

        /// <summary>
        /// A bar below the table wears its edges upside down: 98SE's #808080 foot divides the bar from the
        /// table, so with the bar moved down it belongs on the bar's top, not across the selected tab under it.
        /// </summary>
        private static void FlipBarEdges(DependencyObject host, bool bottom)
        {
            // Only a bar host: Edge() also draws the table's bevel, which stays the way it is.
            if (host is not Panel panel || panel.GetValue(BarContentProperty) is null) return;
            foreach (UIElement child in panel.Children)
            {
                if (child is not Border edge || edge.GetValue(EdgeKeyProperty) is not string key) continue;
                edge.SetResourceReference(Border.BorderThicknessProperty, key);
                if (bottom)
                {
                    var t = edge.BorderThickness;
                    edge.BorderThickness = new Thickness(t.Left, t.Bottom, t.Right, t.Top);
                }
            }
        }

        private static Border Inner(string brushKey, string thicknessKey)
        {
            var b = Edge(brushKey, thicknessKey, 5);
            b.SetResourceReference(FrameworkElement.MarginProperty, "PaneBevelInnerMargin");
            return b;
        }
    }
}
