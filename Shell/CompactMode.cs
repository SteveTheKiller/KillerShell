using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media.Animation;

// Compact mode: a window without its title bar and footer. Partial of MainWindow.
//
// Both slide shut and open like the menu bar does (MenuBar.cs). Each window has its own, remembered with its other
// view settings. The empty parts of the tab strips and of the icon rail stand in for the title bar: they drag the
// window, a double click maximizes it, and a right click opens the window's menu, where Compact mode is switched off
// again. A pane with a single tab has no strip, and the rail is always there. The title bar comes back for as long as
// a search box in it is open.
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

        internal void SetCompactMode(bool compact, bool animate)
        {
            Compact = compact;
            if (compact) ShowRail();   // TreeAutohide.cs: the rail stands in for the title bar, so it always stays
            else if (!RailAway) HideRail(shown: animate);
            SyncCompactBars(animate);
            ApplyCompactSlide();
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
            bool slides = animate && from != to && Services.Motion.Slides;
            // Started before the value under it changes, so nothing sees the end before the slide.
            BeginAnimation(bar, !slides ? null : new DoubleAnimation(from, to, Controls.Anim.Length(Controls.Anim.FoldMs))
            {
                EasingFunction = Controls.Anim.FoldEase,
                FillBehavior = FillBehavior.Stop,
            });
            SetValue(bar, to);
        }

        private void ApplyCompactSlide()
        {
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

        // ---- The empty parts of the rail and of a tab strip, in place of the title bar ----

        // The rail's buttons keep their own presses.
        private void Rail_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (Compact) LogoBar_MouseLeftButtonDown(sender, e);   // AppScale.cs
        }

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
