using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace KillerShell.Controls
{
    /// <summary>
    /// Holds a pane's tabs and cuts off what doesn't fit, except the open tab's shadow: that falls outside the first
    /// tab on the left and the last one on the right. Themes without soft shadows cut at the tabs' own edge.
    /// </summary>
    public sealed class TabStripBox : Border
    {
        public static readonly DependencyProperty ShadowProperty = DependencyProperty.Register(
            nameof(Shadow), typeof(double), typeof(TabStripBox),
            new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsArrange));

        /// <summary>The theme's pane shadow, 0 for none.</summary>
        public double Shadow { get => (double)GetValue(ShadowProperty); set => SetValue(ShadowProperty, value); }

        protected override Geometry GetLayoutClip(Size layoutSlotSize)
        {
            double beside = Shadow > 0 ? TabShade.Reach : 0;
            var clip = new RectangleGeometry(new Rect(-beside, 0, RenderSize.Width + 2 * beside, RenderSize.Height));
            clip.Freeze();
            return clip;
        }
    }
}
