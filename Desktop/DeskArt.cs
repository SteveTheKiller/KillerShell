using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Desktop
{
    /// <summary>Draws the wallpaper in the screen's own pixels, so a centered or tiled picture stays as sharp as it is.</summary>
    internal sealed class WallpaperView : FrameworkElement
    {
        private Wallpaper _paper = new("", WallpaperFit.Fill, Colors.Black);
        private BitmapSource? _picture;
        private Rect _screen, _all;

        internal WallpaperView()
        {
            ClipToBounds = true;
            RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.HighQuality);
        }

        internal void Show(Wallpaper paper, BitmapSource? picture, Rect screen, Rect all)
        {
            (_paper, _picture, _screen, _all) = (paper, picture, screen, all);
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext drawing)
        {
            // Filled all over, so a click on empty desktop always lands on something.
            drawing.DrawRectangle(new SolidColorBrush(_paper.Background), null, new Rect(RenderSize));
            if (_picture == null || _screen.Width <= 0) return;
            double scale = RenderSize.Width / _screen.Width;
            var place = Wallpaper.Place(_paper.Fit, new Size(_picture.PixelWidth, _picture.PixelHeight), _screen, _all);
            if (place.IsEmpty) return;
            place = new Rect(place.X * scale, place.Y * scale, place.Width * scale, place.Height * scale);
            if (_paper.Fit != WallpaperFit.Tile) { drawing.DrawImage(_picture, place); return; }
            var tile = new ImageBrush(_picture) { TileMode = TileMode.Tile, Viewport = place, ViewportUnits = BrushMappingMode.Absolute, Stretch = Stretch.Fill };
            drawing.DrawRectangle(tile, null, new Rect(RenderSize));
        }
    }
}
