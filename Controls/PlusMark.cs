using System;
using System.Windows;
using System.Windows.Media;

namespace KillerShell.Controls
{
    /// <summary>
    /// The plus on a new tab button, on whole pixels at every app size and Windows scaling: both strokes as long and as thick
    /// as each other. A one unit thin shape loses a stroke where it falls between two rows of pixels.
    /// </summary>
    public sealed class PlusMark : FrameworkElement
    {
        public static readonly DependencyProperty FillProperty = DependencyProperty.Register(
            nameof(Fill), typeof(Brush), typeof(PlusMark), new FrameworkPropertyMetadata(null, FrameworkPropertyMetadataOptions.AffectsRender));
        public Brush? Fill { get => (Brush?)GetValue(FillProperty); set => SetValue(FillProperty, value); }

        private static readonly GuidelineSet NoGuides = (GuidelineSet)new GuidelineSet().GetAsFrozen();
        private (double X, double Y, double Unit) _drawn;

        // The button moves with the pane's width without this being laid out again.
        public PlusMark() => LayoutUpdated += (_, _) => { if (RenderSize.Width > 0 && !At().Equals(_drawn)) InvalidateVisual(); };

        /// <summary>Where the mark starts on the screen, in pixels, and how many of them one of its units is.</summary>
        private (double X, double Y, double Unit) At()
        {
            Visual root = this;
            while (VisualTreeHelper.GetParent(root) is Visual up) root = up;
            double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX;
            GeneralTransform toRoot = TransformToVisual(root);
            Point corner = toRoot.Transform(new Point(0, 0)), across = toRoot.Transform(new Point(1, 0));
            // From right to left the button is mirrored.
            double way = across.X < corner.X ? -1 : 1;
            return (Math.Round(corner.X * dpi * way, 3), Math.Round(corner.Y * dpi, 3), Math.Round((across.X - corner.X) * way * dpi, 5));
        }

        protected override void OnRender(DrawingContext drawingContext)
        {
            _drawn = At();
            var (x, y, unit) = _drawn;
            if (!(unit > 0)) return;
            double line = Math.Max(1, Math.Floor(unit + 0.001)), arm = Math.Max(1, Math.Floor((RenderSize.Width * unit - line) / 2 + 0.001)), size = 2 * arm + line;
            double left = Math.Round(x + (RenderSize.Width * unit - size) / 2), top = Math.Round(y + (RenderSize.Height * unit - size) / 2);
            void Px(double l, double t, double wide, double tall) =>
                drawingContext.DrawRectangle(Fill, null, new Rect((left + l - x) / unit, (top + t - y) / unit, wide / unit, tall / unit));
            // The edges are on whole pixels already, and WPF's own rounding would move them.
            drawingContext.PushGuidelineSet(NoGuides);
            Px(0, arm, size, line);
            Px(arm, 0, line, arm);
            Px(arm, arm + line, line, arm);
            drawingContext.Pop();
        }
    }
}
