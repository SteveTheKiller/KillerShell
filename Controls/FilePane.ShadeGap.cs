using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell
{
    // A page and its open tab are one surface. The shadow that says there is more above or below runs along the page's
    // edge beside the tab and leaves the tab's width out, with a soft end on both sides. The kit's cues read the gap as
    // their mask (ScrollTopCueMask and ScrollBottomCueMask in Controls.xaml), and it is set on the scroller, not the
    // pane, so the details panel keeps its whole shadow.
    public partial class FilePane
    {
        private const string TopGap = "ScrollTopCueMask", BottomGap = "ScrollBottomCueMask";

        // The tab's feet curve out over the page a little, and past them the shadow comes back over this width.
        private const double Feet = 8, Soft = 40;

        // A page meets its tab when their edges are this close.
        private const double Near = 9;

        private ScrollViewer? _gapOn;
        private bool _followingTab;

        /// <summary>Puts the gap where the open tab is now. Runs after every layout pass, so it changes nothing when the tab hasn't moved.</summary>
        internal void UpdateShadeGap()
        {
            if (_gapOn != null && !ReferenceEquals(_gapOn, _paneScroller))
            {
                _gapOn.Resources.Remove(TopGap);
                _gapOn.Resources.Remove(BottomGap);
                _gapOn = null;
            }
            if (_paneScroller == null) return;
            bool top = false, bottom = false, moved = false;
            Rect tab = default;
            if (_paneUsesShadow && _paneScroller.IsVisible && TabBar.IsVisible && Active != null
                && TabStrip.ItemContainerGenerator.ContainerFromItem(Active) is FrameworkElement open && open.ActualWidth > 0
                && _paneScroller.IsDescendantOf(PaneStack) && open.IsDescendantOf(PaneStack)
                && _paneScroller.Template?.FindName("ViewportFadeHost", _paneScroller) is FrameworkElement host)
            {
                tab = open.TransformToVisual(_paneScroller).TransformBounds(new Rect(open.RenderSize));
                Rect page = ResultsPane.TransformToVisual(_paneScroller).TransformBounds(new Rect(ResultsPane.RenderSize));
                double head = host.TranslatePoint(new Point(), _paneScroller).Y;
                // Column headers or the folder's bar between the page's top and the files leave the shadow whole.
                top = Grid.GetRow(TabBar) == 0 && Math.Abs(tab.Bottom - page.Top) < Near && Math.Abs(head - page.Top) < Near;
                bottom = HasBottomTabPeek;
                if (top || bottom) _gapOn = _paneScroller;
                if (_gapOn != null)
                {
                    moved = Leave(TopGap, top, tab);
                    moved |= Leave(BottomGap, bottom, tab);
                }
                moved |= (top || bottom) && open.RenderTransform is { } drawn && !drawn.Value.IsIdentity;
            }
            else if (_gapOn != null)
            {
                Leave(TopGap, false, tab);
                Leave(BottomGap, false, tab);
            }
            // A tab that is dragged or glides moves without a layout pass.
            if (moved == _followingTab) return;
            _followingTab = moved;
            if (moved) CompositionTarget.Rendering += FollowTab;
            else CompositionTarget.Rendering -= FollowTab;
        }

        private void FollowTab(object? sender, EventArgs e) => UpdateShadeGap();

        /// <summary>True when the gap wasn't there already.</summary>
        private bool Leave(string key, bool wanted, Rect tab)
        {
            if (_gapOn == null) return false;
            if (!wanted)
            {
                _gapOn.Resources.Remove(key);
                return false;
            }
            Point from = new(tab.Left - Feet - Soft, 0), to = new(tab.Right + Feet + Soft, 0);
            double soft = Soft / (to.X - from.X);
            if (_gapOn.Resources[key] is LinearGradientBrush now && Math.Abs(now.StartPoint.X - from.X) < 0.1 && Math.Abs(now.EndPoint.X - to.X) < 0.1) return false;
            // A new one each time: WPF freezes a brush that a style reads.
            var gap = new LinearGradientBrush { MappingMode = BrushMappingMode.Absolute, StartPoint = from, EndPoint = to };
            byte[] alphas = [255, 217, 128, 38, 0];
            for (int i = 0; i < alphas.Length; i++)
            {
                var color = Color.FromArgb(alphas[i], 0, 0, 0);
                gap.GradientStops.Add(new GradientStop(color, soft * i / 4));
                gap.GradientStops.Add(new GradientStop(color, 1 - soft * i / 4));
            }
            gap.Freeze();
            _gapOn.Resources[key] = gap;
            return true;
        }
    }
}
