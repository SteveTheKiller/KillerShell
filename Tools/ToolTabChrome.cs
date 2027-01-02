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

    /// <summary>A card as one large piece of the kit's cut paper, raised and with the film grain, since it isn't a button.</summary>
    internal sealed class CutCard : Controls.CutFace
    {
        private System.Action<bool>? _whenCut;

        internal CutCard()
        {
            Grows = true;    // the edges of a large card
            Apart = true;    // a small one lies inside its box too
            Stands = true;   // light and dark edges at rest
            NoLine = true;   // and no outline beside them
        }

        /// <summary>Does this now, and again whenever a theme begins or stops to cut its paper.</summary>
        internal void WhenCut(System.Action<bool> then)
        {
            _whenCut += then;
            then(IsCut);
        }

        private protected override bool AlwaysGrained => true;

        private protected override void PaperChanged()
        {
            base.PaperChanged();
            _whenCut?.Invoke(IsCut);
        }
    }

    internal static class ToolTabChrome
    {
        /// <summary>Raised menu-bar host: ToolBarBrush face under the bar, BarEdge ring over it.</summary>
        internal static Grid WrapBar(UIElement bar)
        {
            var host = new Grid();
            KillerFamily.Theming.PaneColors.SetOn(host, "Window");   // the bar is a menu bar on top of the pane
            host.Children.Add(new ToolFaceBacking());
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "ToolBarBrush");
            // The face is the folder LocationRow's: the menu tier (ToolBarBrush), with its window-pinned stretch of the
            // ink on Trash Polka, so the bar is never the one flat gray strip on an inked tab.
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
        /// table: the header band is the same face, so that gap read as padding above the header.
        /// Bottom bars flip it. Every toolbar is 4.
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
        /// content too, so the list starts that far under the box (Registry).
        /// </summary>
        internal static void SetBarFoot(Grid barHost, double foot)
        {
            barHost.SetValue(BarFootProperty, foot);
            FitBarMargin(barHost, false);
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
        /// Tabs along the bottom take the tool's bars down with them, so the active tab still joins its bar.
        /// The bar rows go last in reverse order, the main bar against the tabs and the find bar above it,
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
        }

        /// <summary>Trash Polka: the tool tab's PaneBrush root shows its window-pinned stretch of the ink at the
        /// screen strength (ThemeMotif.Screen), under the tables' translucent rows. Other themes keep the plain
        /// pane. Processes, Services, Events, Registry and Storage all take it.</summary>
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

        /// <summary>
        /// The card the Performance panels and the settings groups sit on. A <paramref name="cut"/> one is a CutCard: a large
        /// piece of cut paper, whose edges stay within the outer 8 of its box, and the straight card in 98SE and a contrast theme.
        /// </summary>
        internal static Border Card(FrameworkElement body, Thickness inset, bool cut = false)
        {
            var radius = new CornerRadius(Services.ThemeManager.Radius("ChartCornerRadius", 4));
            var piece = cut ? new CutCard() : null;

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
            // In a cut piece nothing reaches an edge, and a slanted clip would have to be drawn again with every step of a graph.
            void Trim()
            {
                double r = System.Math.Max(0, radius.BottomLeft - 1);
                host.Clip = piece?.IsCut == true ? null : new System.Windows.Media.RectangleGeometry(new Rect(host.RenderSize), r, r);
            }
            host.SizeChanged += (_, _) => Trim();

            var card = (Border?)piece ?? new Border();
            card.CornerRadius = radius;
            card.BorderThickness = new Thickness(1);
            card.Child = host;
            piece?.WhenCut(isCut =>
            {
                grain.Visibility = isCut ? Visibility.Collapsed : Visibility.Visible;   // the piece draws its own, in its shape
                Trim();
            });
            card.SetResourceReference(Border.BackgroundProperty, "MonitorCellBrush");
            // Trash Polka: each card shows its window-pinned stretch of the ink on the darker face, at the faint tile
            // strength so what it says sits clear of it; other themes keep the plain card.
            Controls.ThemeMotif.SetBaseBrush(card, "MonitorCellBrush");
            Controls.ThemeMotif.SetCell(card, true);
            Controls.ThemeMotif.SetPart(card, Controls.MotifPart.Window);
            Controls.PaneEdge.SetIsBar(card, true);   // a card's edge is as strong as a button's, not as soft as a pane's
            card.SetResourceReference(Controls.PaneEdge.LineProperty, "PaneBorderBrush");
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

        /// <summary>A tool's table on its page, with the kit's cut headings and strips, and no lines between the rows. 98SE and a contrast
        /// theme have the lines, and one strip behind all of the headings, across the whole well.</summary>
        internal static Grid WrapTable(DataGrid table, string faceKey)
        {
            // Trash Polka stops the table short of the well's foot (ToolTableInset), so the rows and
            // their stripes never sit on the edge where a bottom tab row joins the page; the inked page meets it.
            table.SetResourceReference(FrameworkElement.MarginProperty, "ToolTableInset");
            // The kit's table template: the horizontal bar floats over the rows instead of reserving a strip along
            // the foot, and the rows fade out where more of them lie.
            table.SetResourceReference(Control.TemplateProperty, "ShadowDataGridTemplate");
            table.SetResourceReference(CutProperty, "CutPaper");
            // The headings are clear where nothing is cut, so the band below paints the whole row.
            var headerStyle = new Style(typeof(DataGridColumnHeader), table.ColumnHeaderStyle);
            headerStyle.Setters.Add(new Setter(Control.BackgroundProperty, System.Windows.Media.Brushes.Transparent));
            table.ColumnHeaderStyle = headerStyle;

            var host = WrapContent(table, faceKey);
            var band = new Border
            {
                Name = "ToolTableHeaderBand",
                VerticalAlignment = VerticalAlignment.Top,
                BorderThickness = new Thickness(0, 0, 0, 1),
                IsHitTestVisible = false,
            };
            band.SetBinding(FrameworkElement.HeightProperty,
                new Binding(nameof(DataGrid.ColumnHeaderHeight)) { Source = table });
            // The bar's own face, so the bar, the open tab and the headings read as one.
            band.SetResourceReference(Border.BackgroundProperty, "ToolBarBrush");
            band.SetResourceReference(Border.BorderBrushProperty, "HeaderLineBrush");
            band.SetResourceReference(UIElement.VisibilityProperty, "UncutVisibility");
            host.Children.Insert(1, band);
            return host;
        }

        // Whether the theme cuts its pieces, on a table. It decides over the lines between the rows.
        private static readonly DependencyProperty CutProperty = DependencyProperty.RegisterAttached(
            "Cut", typeof(object), typeof(ToolTabChrome), new PropertyMetadata(null, (d, e) =>
            {
                if (e.NewValue is true) d.SetValue(DataGrid.HorizontalGridLinesBrushProperty, System.Windows.Media.Brushes.Transparent);
                else ((DataGrid)d).SetResourceReference(DataGrid.HorizontalGridLinesBrushProperty, "PaneBorderBrush");
            }));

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
