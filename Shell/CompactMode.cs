using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

// Compact mode: a window without its title bar and footer. Partial of MainWindow.
//
// Both slide shut and open like the menu bar does (MenuBar.cs). Each window has its own, remembered with its other
// view settings. The tab strips stay, even for a single tab, and what they leave empty stands in for the title bar:
// it drags the window, a double click maximizes it, and a right click opens the window's menu, where Compact mode is
// switched off again. The title bar comes back for as long as a search box in it is open.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private const string CompactSetting = "CompactMode";

        /// <summary>How far the title bar and the footer have slid away, from 0 to 1.</summary>
        private static readonly DependencyProperty TitleAwayProperty = DependencyProperty.Register(
            "TitleAway", typeof(double), typeof(MainWindow), new PropertyMetadata(0.0, (w, _) => ((MainWindow)w).ApplyCompactSlide()));
        private static readonly DependencyProperty FooterAwayProperty = DependencyProperty.Register(
            "FooterAway", typeof(double), typeof(MainWindow), new PropertyMetadata(0.0, (w, _) => ((MainWindow)w).ApplyCompactSlide()));

        // The strips growing or shrinking right now, and how tall each one is when it is all there.
        private readonly Dictionary<FilePane, double> _loneStrips = [];

        internal bool Compact { get; private set; }

        private double TitleAway => (double)GetValue(TitleAwayProperty);
        private double FooterAway => (double)GetValue(FooterAwayProperty);

        private void InitCompactMode()
        {
            if (GetWindowViewSetting(CompactSetting) == "1") SetCompactMode(true, animate: false);
        }

        internal void ToggleCompactMode()
        {
            SetCompactMode(!Compact, animate: true);
            SetWindowViewSetting(CompactSetting, Compact ? "1" : "0");
        }

        private void SetCompactMode(bool compact, bool animate)
        {
            Compact = compact;
            UpdateTabBar();   // Tabs.cs: a single tab shows its strip
            if (animate && SystemParameters.ClientAreaAnimation) HoldLoneStrips();
            SyncCompactBars(animate);
            ApplyCompactSlide();
        }

        /// <summary>A strip that is only there for compact mode grows as the title bar leaves, so the page under it
        /// glides from one to the other. Its content keeps its full height meanwhile.</summary>
        private void HoldLoneStrips()
        {
            UpdateLayout();
            foreach (var pane in AllPanes)
            {
                if (!pane.IsVisible || ShowsTabBar(pane.Tabs.Count, Tiled) || _loneStrips.ContainsKey(pane)) continue;
                _loneStrips[pane] = pane.TabBar.ActualHeight;
                FreezeBarContent(pane.TabBar);   // MenuBar.cs
                pane.TabBar.ClipToBounds = true;
            }
        }

        private void SizeLoneStrips()
        {
            if (FooterAway != (Compact ? 1 : 0))
            {
                foreach (var strip in _loneStrips) strip.Key.TabBar.Height = strip.Value * FooterAway;
                return;
            }
            foreach (var pane in _loneStrips.Keys)
            {
                ThawBarContent(pane.TabBar);
                pane.TabBar.ClearValue(ClipToBoundsProperty);
                pane.TabBar.SetResourceReference(HeightProperty, "TabBandHeight");
            }
            _loneStrips.Clear();
            if (!Compact) UpdateTabBar();
        }

        /// <summary>Puts the bars where they belong now. The search boxes call it as they open and close.</summary>
        private void SyncCompactBars(bool animate)
        {
            SlideAway(TitleAwayProperty, Compact && !_toolSearchOpen && !_searchOpen, animate);
            SlideAway(FooterAwayProperty, Compact, animate);
        }

        /// <summary>A search box is about to open in the title bar, and its list is placed by where the box is.</summary>
        private void ShowTitleBarForSearch()
        {
            if (!Compact) return;
            SyncCompactBars(animate: false);
            UpdateLayout();
        }

        private void SlideAway(DependencyProperty bar, bool away, bool animate)
        {
            double from = (double)GetValue(bar), to = away ? 1 : 0;
            bool slides = animate && from != to && SystemParameters.ClientAreaAnimation;
            // Started before the value under it changes, so nothing sees the end before the slide.
            BeginAnimation(bar, !slides ? null : new DoubleAnimation(from, to, TimeSpan.FromMilliseconds(MenuSlideMs))
            {
                EasingFunction = MenuSlideEase(),
                FillBehavior = FillBehavior.Stop,
            });
            SetValue(bar, to);
        }

        private void ApplyCompactSlide()
        {
            SizeLoneStrips();
            SyncTitleBarMetrics();   // Chrome.Extras.cs
            SyncTitleTabs();         // TitleTabs.cs
        }

        /// <summary>Sizes a bar's row. The bar keeps its full height while its row closes over it, so it slides
        /// instead of being squeezed, and a closed one leaves the tab order.</summary>
        private static void SizeCompactRow(RowDefinition row, FrameworkElement bar, double height, double away)
        {
            row.Height = new GridLength(height * (1 - away));
            bar.Visibility = away >= 1 ? Visibility.Collapsed : Visibility.Visible;
            if (away > 0)
            {
                // The title bar goes up and out of the window, the footer down.
                bar.Height = height;
                bar.VerticalAlignment = Grid.GetRow(bar) == 0 ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            }
            else
            {
                bar.ClearValue(HeightProperty);
                bar.ClearValue(VerticalAlignmentProperty);
            }
        }

        // ---- The empty part of a tab strip, in place of the title bar ----

        private void WireCompactStrip(FilePane pane)
        {
            // On the way down, because the strip's scroll viewer keeps every press for itself.
            pane.TabBar.PreviewMouseLeftButtonDown += (sender, e) =>
            {
                if (Compact && !pane.TabStripHost.IsMouseOver && !pane.NewTabBtn.IsMouseOver && !pane.TabOverflowBtn.IsMouseOver)
                    LogoBar_MouseLeftButtonDown(sender, e);   // AppScale.cs
            };
            pane.TabBar.ContextMenuOpening += (_, e) =>
            {
                // A tab has its own menu. The keyboard's menu key reports no position.
                if (!Compact || e.CursorLeft < 0 || pane.TabStripHost.IsMouseOver) return;
                e.Handled = true;
                ShowSystemMenu(pane.TabBar.PointToScreen(Mouse.GetPosition(pane.TabBar)));   // SystemMenu.cs
            };
        }
    }
}
