using KillerShell.Controls;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace KillerShell.Shell
{
    // Reuse the search controls in a titlebar flyout without changing pane widths.
    public partial class MainWindow
    {
        private bool _searchOpen;

        private void InitSearchPanel()
        {
            if (SearchPanel.Parent is Panel parent) parent.Children.Remove(SearchPanel);
            TitleSearchContent.Content = SearchPanel;
            if (PatternHelpOverlay.Parent is Panel helpParent) helpParent.Children.Remove(PatternHelpOverlay);
            PatternHelpHost.Content = PatternHelpOverlay;
            SearchPanel.Visibility = Visibility.Visible;
            ScaleHost.SizeChanged += (_, _) => UpdateTitleSearchSize();
            TitleSearchSurface.SizeChanged += (_, _) => UpdateTitleSearchPlacement();
            LocationChanged += (_, _) => { if (_searchOpen) TitleSearchPopup.IsOpen = false; };
            // A press anywhere else in the window closes the flyout. Presses inside the flyout
            // surface, which holds the pattern help, still route through this window, so they
            // are skipped. The search button keeps its own toggle; closing here as well would reopen it.
            PreviewMouseDown += (_, e) =>
            {
                if (!_searchOpen || SearchPanelBtn.IsMouseOver) return;
                var source = e.OriginalSource as DependencyObject;
                if (IsPressInside(source, TitleSearchSurface) || IsPressInside(source, TitleSearchPopup)) return;
                TitleSearchPopup.IsOpen = false;
            };
            // The flyout is a topmost popup, so switching to another app has to close it. A dialog
            // of ours, such as the folder picker, keeps it open.
            Deactivated += (_, _) => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_searchOpen && !Application.Current.Windows.Cast<Window>().Any(w => w.IsActive))
                    TitleSearchPopup.IsOpen = false;
            }), System.Windows.Threading.DispatcherPriority.Input);
            WatchMenus();
            // Resolving the roots checks every drive or tab folder, which can stall on a
            // disconnected drive, so it waits until someone actually hovers the scope.
            SearchScopeButton.ToolTipOpening += (_, _) =>
            {
                if (Pane.Active?.PipeFiles == null) SearchScopeButton.ToolTip = TitleSearchRootsText();
            };
            _searchOpen = false;
            ApplySearchPanel(false);
        }

        private static bool _menusWatched;

        // A menu opened by key has no press to close the flyout, which is topmost and would cover it.
        private static void WatchMenus()
        {
            if (_menusWatched) return;
            _menusWatched = true;
            EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((sender, _) =>
            {
                foreach (var window in Application.Current.Windows.OfType<MainWindow>())
                    window.PutSearchAwayFor((ContextMenu)sender);
            }));
        }

        private void PutSearchAwayFor(ContextMenu menu)
        {
            // The search's own menus stay with it: the scope card and the ones on its boxes.
            if (!_searchOpen || ReferenceEquals(menu.PlacementTarget, SearchPanelBtn)
                || IsPressInside(menu.PlacementTarget, TitleSearchSurface)) return;
            TitleSearchPopup.IsOpen = false;

            // A closing menu hands the keyboard back to the box it came from, which is gone by then.
            menu.Closed += Closed;
            void Closed(object sender, RoutedEventArgs e)
            {
                menu.Closed -= Closed;
                Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, new Action(() =>
                {
                    if (IsActive && (ReferenceEquals(Keyboard.FocusedElement, this) || Keyboard.FocusedElement is not UIElement { IsVisible: true }))
                        FocusPaneContent();   // MenuBar.cs
                }));
            }
        }

        // For the menus that are not a ContextMenu: the sort list, go to line and Windows' own menu.
        private void PutSearchAway()
        {
            if (!_searchOpen) return;
            bool focused = TitleSearchSurface.IsKeyboardFocusWithin;
            TitleSearchPopup.IsOpen = false;
            if (focused) FocusPaneContent();
        }

        // Whether a press began in root's own visual or logical tree. The flyout's content lives
        // in a popup window but its events still route through this window.
        internal static bool IsPressInside(DependencyObject? source, DependencyObject? root)
        {
            while (source != null)
            {
                if (ReferenceEquals(source, root)) return true;
                source = source is System.Windows.Media.Visual || source is System.Windows.Media.Media3D.Visual3D
                    ? System.Windows.Media.VisualTreeHelper.GetParent(source) ?? LogicalTreeHelper.GetParent(source)
                    : LogicalTreeHelper.GetParent(source);
            }
            return false;
        }

        // The one search button opens the tool search, which lists this panel. While the panel is
        // open the button is its X.
        private void SearchPanel_Click(object sender, RoutedEventArgs e)
        {
            if (_searchOpen) ToggleSearchPanel();
            else ToggleToolSearch();   // ToolSearch.cs
        }

        internal void ToggleSearchPanel()
        {
            // The open tool search sits where this panel's button goes, and the panel hangs from the button.
            if (_toolSearchOpen)
            {
                CloseToolSearch(restoreFocus: false);   // ToolSearch.cs
                UpdateLayout();
            }
            _searchOpen = !_searchOpen;
            if (_searchOpen) ShowTitleBarForSearch();   // CompactMode.cs
            ApplySearchPanel(false);
            if (_searchOpen) FocusFirstTerm();
        }

        private void ApplySearchPanel(bool animate)
        {
            SearchPanelBtn.Tag = _searchOpen ? "on" : null;
            SearchPanelBtn.Content = _searchOpen ? "\uE8BB" : "\uE721";
            SearchPanelBtn.SetResourceReference(ToolTipProperty, _searchOpen ? "Str_TT_SearchPanel" : "Str_TT_ToolSearch");
            SearchCol.Width = new GridLength(0);
            SearchCol.MinWidth = 0;
            UpdateTitleSearchSize();
            RefreshTitleSearchContext();
            TitleSearchPopup.IsOpen = _searchOpen;
        }

        private void RefreshTitleSearchContext()
        {
            bool withinResults = Pane.Active?.PipeFiles != null;
            SearchScopeLabel.SetResourceReference(TextBlock.TextProperty, withinResults
                ? "Str_Menu_PipeTab" : SearchScopeKey(_titleSearchScope));
            SearchScopeIcon.Character =withinResults ? "\uE71C" : _titleSearchScope == 2 ? "\uE7F4" : _titleSearchScope == 1 ? "\uE8F1" : "\uE737";
            // A placeholder so the tooltip opens; ToolTipOpening fills in the roots.
            SearchScopeButton.ToolTip = withinResults ? Pane.Active?.PipeLabel : Loc(SearchScopeKey(_titleSearchScope));
        }

        // The named folders as they are: checking each one exists could stall the tooltip on a
        // disconnected drive, and Search itself leaves out any that do not.
        internal string TitleSearchRootsText() => string.Join(Environment.NewLine, TitleSearchRootCandidates());

        private void UpdateTitleSearchSize()
        {
            double windowHeight = ActualHeight > 0 ? ActualHeight : Height;
            double windowWidth = ActualWidth > 0 ? ActualWidth : Width;
            double scale = Math.Max(0.5, _appScale);
            double anchorRight = SearchPanelBtn.ActualWidth > 0
                ? SearchPanelBtn.TranslatePoint(new Point(SearchPanelBtn.ActualWidth, 0), RootGrid).X   // reads left to right in Arabic too
                : windowWidth - 132 * scale;
            double available = Math.Max(160, (anchorRight - 24) / scale);
            bool helpOpen = PatternHelpOverlay.Visibility == Visibility.Visible;
            bool helpBeside = helpOpen && available >= 660;
            double formWidth = Math.Min(404, available - (helpBeside ? 256 : 0));
            TitleSearchForm.Width = formWidth;
            bool compactActions = formWidth < 320;
            TermsList.Tag = compactActions;
            FiltersList.Tag = compactActions;
            Grid.SetColumnSpan(SearchButton, compactActions ? 3 : 1);
            SearchButton.Margin = compactActions ? new Thickness(0, 0, 0, 8) : new Thickness(0, 0, 8, 0);
            Grid.SetRow(SearchClearAction, compactActions ? 1 : 0);
            Grid.SetColumn(SearchClearAction, compactActions ? 0 : 1);
            Grid.SetColumnSpan(SearchClearAction, compactActions ? 2 : 1);
            Grid.SetRow(SearchNewTabAction, compactActions ? 1 : 0);
            Grid.SetColumnSpan(SearchFiltersHeading, compactActions ? 2 : 1);
            Grid.SetRow(SearchAddFilterButton, compactActions ? 1 : 0);
            Grid.SetColumn(SearchAddFilterButton, compactActions ? 0 : 1);
            Grid.SetColumnSpan(SearchAddFilterButton, compactActions ? 2 : 1);
            SearchAddFilterButton.HorizontalAlignment = compactActions ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            SearchAddFilterButton.Margin = compactActions ? new Thickness(0, 8, 0, 0) : new Thickness(0);
            TitleSearchLayout.Width = formWidth + (helpBeside ? 256 : 0);
            Grid.SetColumn(PatternHelpHost, helpBeside ? 1 : 0);
            Grid.SetRow(PatternHelpHost, helpBeside ? 0 : 1);
            PatternHelpOverlay.Width = helpBeside ? 240 : formWidth - 24;
            PatternHelpHost.Margin = helpOpen ? new Thickness(8, 8, 8, 8) : new Thickness(0);
            TitleSearchViewport.MaxHeight = Math.Max(80, (windowHeight - 80) / scale);
            UpdateTitleSearchPlacement();
        }

        private void UpdateTitleSearchPlacement()
        {
            // Include the measured scrollbar and help drawer when aligning the outer edge. The popup takes the title bar's
            // size from the button it hangs from, and so do these numbers.
            double width = TitleSearchSurface.ActualWidth > 0
                ? TitleSearchSurface.ActualWidth : TitleSearchLayout.Width + 2;
            TitleSearchPopup.HorizontalOffset = SearchPanelBtn.ActualWidth - width;
            TitleSearchPopup.VerticalOffset = 4;
        }

        // WPF sizes a flyout once, when it opens, by the bar it hangs from. When the app size changes under an open one,
        // its place follows by itself and its size comes from here. Only one of the two is open at a time.
        private double _flyoutOpenedAt = 1;
        private double FlyoutGrowth => TitleSearchPopup.IsOpen || ToolSearchPopup.IsOpen ? _appScale / _flyoutOpenedAt : 1;

        private void GrowOpenFlyouts()
        {
            double growth = FlyoutGrowth;
            foreach (var part in new FrameworkElement[] { TitleSearchSurface, ToolSearchCard })
                part.LayoutTransform = growth == 1 ? Transform.Identity : new ScaleTransform(growth, growth);
            if (_toolSearchOpen) ToolSearchScroll.MaxHeight = ToolSearchRoom;   // ToolSearch.cs
        }

        private void FlyoutOpened()
        {
            _flyoutOpenedAt = _appScale;
            GrowOpenFlyouts();
        }

        private void TitleSearchPopup_Opened(object sender, EventArgs e)
        {
            FlyoutOpened();
            TitleSearchViewport.ScrollToTop();
            Anim.FadeIn(TitleSearchSurface);
        }

        internal void FocusSearchTerms()
        {
            if (!_searchOpen) { ToggleSearchPanel(); return; }
            FocusFirstTerm();
        }

        private void FocusFirstTerm()
        {
            Dispatcher.InvokeAsync(() =>
            {
                TermsList.UpdateLayout();
                var box = FindDescendant<TextBox>(TermsList);
                box?.Focus();
                box?.SelectAll();
            }, System.Windows.Threading.DispatcherPriority.Input);
        }
    }
}
