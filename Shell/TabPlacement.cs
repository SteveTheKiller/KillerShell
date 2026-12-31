using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;

namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private static readonly object TabPlacementMenuTag = new object();
        private static readonly Transform BottomTabTransform = (Transform)new ScaleTransform(1, -1).GetAsFrozen();
        private static readonly string[] TabPlacementMargins =
        {
            "TabMargin", "TabActiveMargin", "TabInactiveFirstMargin", "TabInactiveLastMargin",
            "TabActiveFirstMargin", "TabActiveLastMargin", "TabActiveOnlyMargin"
        };

        internal bool TabsAtBottom { get; private set; }

        private void InitTabPlacement()
        {
            TabsAtBottom = GetWindowViewSetting("TabsAtBottom") == "1";
            AllPanes.ForEach(InitTabPlacement);
            SetTabPlacement(TabsAtBottom, persist: false);
            InitTitleTabs();   // TitleTabs.cs
            InitCompactMode();   // CompactMode.cs
            // The rail flyouts' corner sits above the bottom tab row instead of over it.
            Controls.FlyoutPlacement.SetVisibleFoot(PaneHost, BottomTabsTop);
        }

        private void InitTabPlacement(FilePane p)
        {
            // The details rule's break follows the active tab (Tabs.cs UpdateDetailsTabJoin), so it
            // is redrawn whenever the panel, the strip or the search summary changes size or shows.
            p.DetailsPaneBottomEdge.SizeChanged += (_, _) => UpdateDetailsTabJoin(p);
            p.TabStrip.SizeChanged += (_, _) => UpdateDetailsTabJoin(p);
            p.PaneStatusBar.IsVisibleChanged += (_, _) => UpdateDetailsTabJoin(p);
            p.TabBar.IsVisibleChanged += (_, _) => UpdateDetailsTabJoin(p);
            Grid.SetRow(p.TabBar, TabsAtBottom ? 2 : 0);
            WireCompactStrip(p);   // CompactMode.cs
            WireLoneTabGrip(p);    // LoneTabGrip.cs
        }

        /// <summary>
        /// The top of the bottom tab row along PaneHost's foot on the rail's side, in the root's DIPs, or NaN while no
        /// tab row is there (tabs on top, or a single tab, whose bar is hidden). Read each time a rail flyout opens.
        /// </summary>
        internal double BottomTabsTop(FrameworkElement root)
        {
            if (!TabsAtBottom || !PaneHost.IsDescendantOf(root)) return double.NaN;
            Rect host = PaneHost.TransformToAncestor(root).TransformBounds(new Rect(PaneHost.RenderSize));
            double top = double.NaN;
            foreach (var pane in LivePanes())
            {
                if (!pane.IsVisible || !pane.TabBar.IsVisible || !pane.IsDescendantOf(root)) continue;
                Rect bar = pane.TabBar.TransformToAncestor(root).TransformBounds(new Rect(pane.TabBar.RenderSize));
                // Only a tab row along the host's foot, on the rail's side, is under the corner: a pane with
                // another below it, or between it and the rail, is clear of it.
                if (bar.Bottom < host.Bottom - 4) continue;
                Rect p = pane.TransformToAncestor(root).TransformBounds(new Rect(pane.RenderSize));
                if (_treeRight ? p.Right < host.Right - 4 : p.Left > host.Left + 4) continue;
                top = double.IsNaN(top) ? bar.Top : System.Math.Min(top, bar.Top);
            }
            return top;
        }

        internal void SetTabPlacement(bool bottom, bool persist = true)
        {
            TabsAtBottom = bottom;
            foreach (var pane in AllPanes) Grid.SetRow(pane.TabBar, bottom ? 2 : 0);
            if (persist) SetWindowViewSetting("TabsAtBottom", bottom ? "1" : "0");
            UpdateTabBar();
            foreach (var pane in AllPanes) RefreshActiveTabSurface(pane);
        }

        internal void TabPlacementMenu_Opened(object sender, RoutedEventArgs e)
        {
            // Both cards are rebuilt on every opening: the tab card is about the tab it opened on, and
            // the strip's own card shows where the strip is now. Both are small, so this stays quick.
            var menu = Controls.CardMenus.Prepare((ContextMenu)sender);
            var placement = new[]
            {
                Controls.CardMenus.Tile("tabstop", 0xE74A, "Str_Layout_TabsTop", null, null, () => SetTabPlacement(false), on: !TabsAtBottom) with { Icon = "pane-top" },
                Controls.CardMenus.Tile("tabsbottom", 0xE74B, "Str_Layout_TabsBottom", null, null, () => SetTabPlacement(true), on: TabsAtBottom) with { Icon = "pane-bottom" },
            };
            if (Equals(menu.Tag, "tabcard") && (menu.PlacementTarget as FrameworkElement)?.DataContext is Models.SearchTab tab
                && FillTabCard(menu, tab) is { } verbs)
            {
                // Customizable: New tab and Close always show, and Pipe, which only folder and search tabs can
                // use, starts in the Hidden drawer so the default card is two full rows.
                menu.Items.Add(Controls.CardMenus.EditableTiles(menu, "Tab",
                    locked: ["newtab", "close"],
                    spares: ["pipe"],
                    verbs, placement));
                return;
            }
            Controls.CardMenus.WatchKeyboardStart(menu);
            menu.Items.Add(Controls.CardMenus.Tiles(menu, placement));
        }

        /// <summary>
        /// The tab card: a header naming the tab and where it is, then tiles for New tab, the two moves,
        /// Search within these results and Close; the placement tiles follow (TabPlacementMenu_Opened).
        /// Every command acts on THIS tab and its pane, which need not be the focused ones. A tile that
        /// does not apply here stays in its place, dimmed.
        /// </summary>
        private KillerFamily.Controls.CardTile[]? FillTabCard(ContextMenu card, Models.SearchTab tab)
        {
            var pane = PaneOf(tab);
            if (pane == null) return null;

            var head = Controls.CardMenus.Slot();
            head.Tag = "cardhead";
            Controls.CardMenus.SetHeader(head, OverflowRowIcon(tab, 32), tab.Title, TabCardMeta(tab));
            card.Items.Add(head);
            Controls.CardMenus.WatchKeyboardStart(card);

            // Piping takes the rows the tab lists, so a shell, document or tool tab has none.
            bool lists = tab.Term == null && tab.Editor == null && tab.Procs == null && tab.Events == null
                && tab.Registry == null && tab.Perf == null && tab.Storage == null && tab.Connections == null;
            return
            [
                Controls.CardMenus.Tile("newtab", 0xE710, "Str_Card_NewTab", null, "Ctrl+T", () =>
                {
                    FocusPane(pane);
                    NewTab_Click(this, new RoutedEventArgs());   // Tabs.cs
                }),
                // The same move a drag across makes (PaneDrag.cs), appended to the next pane's strip, in the
                // order F6 goes round them.
                Controls.CardMenus.Tile("otherpane", 0xE8AB, "Str_Card_MoveNextPane", "Str_Card_NextPane", null, () =>
                {
                    if (!Tiled || !pane.Tabs.Contains(tab)) return;
                    FocusPane(pane);
                    var next = NextPane(pane);   // Panes.cs
                    MoveTabToPaneAt(tab, next, next.Tabs.Count);
                }, Tiled),
                Controls.CardMenus.Tile("newwindow", 0xE8A7, "Str_Card_MoveNewWindow", "Str_Card_NewWindow", null, () =>
                {
                    FocusPane(pane);
                    if (MayMove(tab)) TearOutTab(tab);   // TabTearOut.cs, the same as dragging it out of the window
                }),
                Controls.CardMenus.Tile("pipe", 0xE721, "Str_Menu_PipeTab", null, "Ctrl+Shift+F", () =>
                {
                    FocusPane(pane);
                    PipeIntoNewTab(tab);   // Results.cs
                }, lists),
                Controls.CardMenus.Tile("close", 0xE8BB, "Str_Card_Close", null, "Ctrl+W", () => CloseTab(tab)),
            ];
        }

        /// <summary>The header's second line: where the tab is or what it searched.</summary>
        private static string TabCardMeta(Models.SearchTab tab)
        {
            if (tab.Editor != null) return tab.Editor.IsUntitled ? string.Empty : tab.Editor.FilePath;
            if (tab.HasSearch && !string.IsNullOrEmpty(tab.QueryLabel)) return tab.QueryLabel;
            if (tab.Term == null && !tab.IsBrowsing) return string.Empty;
            string folder = tab.CurrentFolder;
            if (IsPlaceSentinel(folder)) return string.Empty;
            return ArchiveProvider.TrySplit(folder, out string archive, out string entry) && entry.Length > 0
                ? archive + "\\" + entry.Replace('/', '\\')
                : folder;
        }

        private void ApplyTabPlacementChrome(FilePane pane)
        {
            bool bottom = TabsAtBottom && pane.TabBar.Visibility == Visibility.Visible;
            ApplyBarPlacement(pane);
            Transform tabTransform = bottom ? BottomTabTransform : Transform.Identity;
            if (!ReferenceEquals(pane.TabBar.Resources["TabPlacementTransform"], tabTransform))
                pane.TabBar.Resources["TabPlacementTransform"] = tabTransform;
            // Only this pane's strip reverses its connection gap; shared theme values stay intact.
            foreach (string key in TabPlacementMargins)
            {
                if (bottom && Application.Current.TryFindResource(key) is Thickness margin)
                {
                    var reversed = ReverseVertical(margin);
                    if (!Equals(pane.TabBar.Resources[key], reversed)) pane.TabBar.Resources[key] = reversed;
                }
                else pane.TabBar.Resources.Remove(key);
            }
            // 98SE keeps Win98's single light source when the strip moves below the page: the page
            // stays raised (white top and left, #808080 then black on the right and foot) and each
            // tab hangs from it with a white left edge and a dark right edge and foot. Flipping the
            // top-strip chrome would flip the light, so on a bottom strip the tabs' bevel borders
            // are zeroed and TabSurfaceBorder draws their edges instead, and the page foot is the
            // two join lines, black against the tabs and #808080 above it, broken by the
            // selected tab.
            bool retroBottom = bottom && ThemeManager.Current == Theme.SE98;
            string[] tabBevels = { "TabBevelLightThickness", "TabInactiveBevelDarkThickness",
                                   "TabActiveBevelDarkThickness", "TabOuterOutlineThickness" };
            foreach (string key in tabBevels)
                if (retroBottom) pane.TabBar.Resources[key] = new Thickness(0);
                else pane.TabBar.Resources.Remove(key);
            // The tab's own Win98 edge (FilePane.xaml tabWin98Edge) draws a bottom tab as it draws a top one, flipped,
            // with its cap rows turned to the #808080 and black foot, so a bottom tab wears the content face and the
            // same cut corners as a top tab. The border's older bottom drawing stays off: it painted the menu face
            // over the selected tab and doubled the right edge.
            pane.TabBar.Resources.Remove("TabRetroBottomEdges");
            if (retroBottom)
            {
                pane.TabBar.Resources["RetroTabCapLightVisibility"] = Visibility.Collapsed;
                pane.TabBar.Resources["RetroTabCapDarkVisibility"] = Visibility.Visible;
            }
            else
            {
                pane.TabBar.Resources.Remove("RetroTabCapLightVisibility");
                pane.TabBar.Resources.Remove("RetroTabCapDarkVisibility");
            }
            string joinBrush = retroBottom ? "BevelOuterDarkBrush" : "BevelLightBrush";
            pane.RetroTabInnerJoinLeft.SetResourceReference(Border.BackgroundProperty, joinBrush);
            pane.RetroTabInnerJoinRight.SetResourceReference(Border.BackgroundProperty, joinBrush);
            pane.RetroTabFootShade.Visibility = retroBottom ? Visibility.Visible : Visibility.Collapsed;
            pane.TabBandShadow.RenderTransform = tabTransform;
            pane.RetroTabJoinLine.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            pane.RetroTabJoinLine.Margin = bottom ? new Thickness(0, 1, 0, 0) : new Thickness(0, 0, 0, 1);
            pane.RetroTabInnerJoin.VerticalAlignment = bottom ? VerticalAlignment.Top : VerticalAlignment.Bottom;
            // A 98SE bottom strip's black foot reaches the page's left edge: the shadow owns that
            // corner (Tabs.cs UpdateRetroTabInnerJoin).
            pane.RetroTabInnerJoin.Margin = retroBottom ? new Thickness(0, -1, 0, 0)
                : bottom ? new Thickness(1, -1, 2, 0) : new Thickness(1, 0, 2, -1);
            pane.RetroTabFootShade.Margin = new Thickness(0, -2, 1, 0);

            foreach (var edge in new[] { pane.ResultsPaneBottomEdge, pane.PaneFocusBottomEdge })
            {
                edge.SetResourceReference(Border.BorderThicknessProperty, "PaneEdgeBottomThickness");
                if (bottom) edge.BorderThickness = ReverseVertical(edge.BorderThickness);
            }
            // The list surface rounds its foot only when it IS the pane's bottom edge; the same
            // rule UpdatePaneStatusBar applies, re-run here because placement changes it.
            double surfaceFoot = bottom || pane.PaneStatusBar.Visibility == Visibility.Visible ? 0 : PaneRadius;
            pane.ResultsSurface.CornerRadius = new CornerRadius(0, 0, surfaceFoot, surfaceFoot);
            pane.ResultsSurfaceGrain.CornerRadius = pane.ResultsSurface.CornerRadius;
            if (!bottom) return;

            pane.ResultsPane.CornerRadius = TabSideCorners(pane, bottom: true);   // Tabs.cs
            // The location row sits against the tabs below, so its scope box has no pane corner to follow.
            pane.ScopeBar.CornerRadius = new CornerRadius(0);
            pane.ResultsPane.BorderThickness = ReverseVertical(pane.ResultsPane.BorderThickness);
            if (ThemeManager.Current == Theme.SE98)
            {
                pane.ResultsPane.Padding = ReverseVertical(pane.ResultsPane.Padding);
                foreach (var bevel in new[] { pane.PaneBevelOuterDark, pane.PaneBevelOuterLight, pane.PaneBevelInnerDark, pane.PaneBevelInnerLight })
                {
                    bevel.Margin = ReverseVertical(bevel.Margin);
                    bevel.BorderThickness = ReverseVertical(bevel.BorderThickness);
                }
                // Raised page: white top and left, shadow only down the right. The foot is the
                // join lines in the strip, which break for the selected tab.
                pane.PaneBevelOuterDark.BorderThickness = new Thickness(1, 1, 0, 0);
                pane.PaneBevelInnerDark.BorderThickness = new Thickness(1, 1, 0, 0);
                pane.PaneBevelOuterLight.BorderThickness = new Thickness(0, 0, 1, 0);
                pane.PaneBevelInnerLight.BorderThickness = new Thickness(0, 0, 1, 0);
                // The strip overlaps the page's last two rows and the foot lines take the two
                // above them, so the content stops four rows up and its own sunken edge stays
                // inside the page instead of showing under the foot beside the last tab.
                var padding = pane.ResultsPane.Padding;
                pane.ResultsPane.Padding = new Thickness(padding.Left, padding.Top, padding.Right, 4);
                // The side edges run down to the foot: white and #808080 stop on the gray foot
                // row, and the black right edge meets the black foot, owning that corner.
                pane.PaneBevelOuterDark.Margin = WithBottom(pane.PaneBevelOuterDark.Margin, -1);
                pane.PaneBevelOuterLight.Margin = WithBottom(pane.PaneBevelOuterLight.Margin, -2);
                pane.PaneBevelInnerLight.Margin = WithBottom(pane.PaneBevelInnerLight.Margin, -1);
                // The #dfdfdf left edge runs down to the row above the #808080 foot.
                pane.PaneBevelInnerDark.Margin = WithBottom(pane.PaneBevelInnerDark.Margin, 0);
            }
        }

        /// <summary>
        /// With the tab row along the bottom, every bar moves down with it: the folder location
        /// row, the shell and editor bars and the tool tabs' own bars, so the active tab still joins its bar the way
        /// it does on top. The status row and a bottom details panel stay above the bar. The 1px rule under each bar
        /// becomes a rule over it, and the button rows trade their top and bottom gaps to stay 4px off the edges.
        /// Idempotent; runs on placement changes and on every tab switch, so a tool tab opened later follows too.
        /// </summary>
        private void ApplyBarPlacement(FilePane pane)
        {
            bool bottom = TabsAtBottom && pane.TabBar.Visibility == Visibility.Visible;
            DockPanel.SetDock(pane.LocationRow, bottom ? Dock.Bottom : Dock.Top);
            foreach (var rule in new[] { pane.LocationUnderline, pane.TerminalBarRow, pane.EditorBarRow })
            {
                rule.SetResourceReference(Border.BorderThicknessProperty, "BarUnderlineThickness");
                if (bottom) rule.BorderThickness = ReverseVertical(rule.BorderThickness);
            }
            // The bars' raised edges turn over too. 98SE's #808080 foot divides a bar from the list under it; left
            // on the foot of a bar below the list, it crossed the selected tab the bar opens into.
            foreach (var (edge, key) in new[] {
                (pane.LocationBarEdge, "LocationBarEdgeThickness"), (pane.LocationBarEdgeDark, "BarEdgeDarkThickness"),
                (pane.TermBarEdge, "BarEdgeThickness"), (pane.TermBarEdgeDark, "BarEdgeDarkThickness"),
                (pane.EditorBarEdge, "BarEdgeThickness"), (pane.EditorBarEdgeDark, "BarEdgeDarkThickness") })
            {
                edge.SetResourceReference(Border.BorderThicknessProperty, key);
                if (bottom) edge.BorderThickness = ReverseVertical(edge.BorderThickness);
            }
            // 4px above the 24px buttons and 4px plus the rule below; flipped when the rule is on top.
            pane.NavStrip.Margin = bottom ? new Thickness(4, 5, 0, 4) : new Thickness(4, 4, 0, 5);
            pane.ToolStrip.Margin = bottom ? new Thickness(8, 5, 4, 4) : new Thickness(8, 4, 4, 5);
            pane.ScopeBar.Padding = bottom ? new Thickness(6, 6, 8, 5) : new Thickness(6, 5, 8, 6);

            foreach (var host in new[] { pane.TerminalHost, pane.EditorHost })
            {
                Tools.ToolTabChrome.SetBarRows(host, 1);
                Tools.ToolTabChrome.PlaceBars(host, bottom);
            }
            if (pane.Active is { } t
                && ((Grid?)t.Procs ?? (Grid?)t.Events ?? (Grid?)t.Registry ?? (Grid?)t.Storage ?? t.Connections) is { } tool)
                Tools.ToolTabChrome.PlaceBars(tool, bottom);
            UpdateDetailsTabJoin(pane);   // Tabs.cs: the panel's foot rule depends on the bar below it
        }

        private static Thickness WithBottom(Thickness value, double bottom)
            => new Thickness(value.Left, value.Top, value.Right, bottom);

        private static Thickness ReverseVertical(Thickness value)
            => new Thickness(value.Left, value.Bottom, value.Right, value.Top);
    }
}
