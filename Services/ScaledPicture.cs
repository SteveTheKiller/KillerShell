using System;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>
    /// One picture, read at the pixels it covers on its monitor, and again when that number changes. The
    /// one shown stays until the next is ready, and an answer for an older scale is dropped.
    /// </summary>
    /// <param name="pixels">The pixels to read at a scale.</param>
    /// <param name="read">Starts a reading. It may answer from any thread, with null for no picture.</param>
    internal sealed class ScaledPicture(Image image, Func<double, int> pixels, Action<int, Action<BitmapSource?>> read, Action<BitmapSource> show)
    {
        private int _asked;

        /// <summary>The pixels for a picture whose longer side fills a space of this size: never fewer than for
        /// <paramref name="least"/>, and in steps of half of that.</summary>
        internal static int PixelsFor(System.Windows.Size space, double least, double scale)
        {
            double step = least / 2, side = Math.Max(least, Math.Max(space.Width, space.Height));
            return (int)Math.Ceiling(Math.Ceiling(side / step) * step * scale);
        }

        /// <summary>Reads the picture, unless it has been asked for at this size already.</summary>
        internal void Refresh()
        {
            int px = pixels(VisualTreeHelper.GetDpi(image).DpiScaleX);
            if (px == _asked) return;
            _asked = px;
            read(px, picture => image.Dispatcher.BeginInvoke(new Action(() =>
            {
                if (px == _asked && picture != null) show(picture);
            })));
        }
    }
}
