using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace KillerShell.Desktop
{
    /// <summary>Live pictures of other programs' windows, which Windows draws straight onto one of this process's
    /// (PreviewSurface.cs, Switcher.cs). They are flat and lie over everything that window draws itself.</summary>
    /// <param name="corner">For pictures that make room for a close button: how wide and high it is. 0 without.</param>
    internal sealed class LivePictures(IntPtr onto, double corner = 0)
    {
        /// <summary>One window's picture. With a close button it is two of the same: one over and beside the button, one below.</summary>
        private sealed class Shown(IntPtr thumbnail, IntPtr below, FrameworkElement place)
        {
            internal readonly IntPtr Thumbnail = thumbnail, Below = below;
            internal readonly FrameworkElement Place = place;
            internal bool Cut;
            internal int Wide, High;   // the window's size when it was drawn
        }

        private readonly List<Shown> _pictures = [];
        private byte _solid = 255;

        /// <summary>False when Windows has no picture of that window to give.</summary>
        internal bool Add(IntPtr window, FrameworkElement place)
        {
            if (DwmRegisterThumbnail(onto, window, out IntPtr thumbnail) != 0) return false;
            IntPtr below = IntPtr.Zero;
            if (corner > 0 && DwmRegisterThumbnail(onto, window, out below) != 0)
            {
                DwmUnregisterThumbnail(thumbnail);
                return false;
            }
            _pictures.Add(new(thumbnail, below, place));
            return true;
        }

        internal void Clear()
        {
            foreach (var picture in _pictures)
            {
                DwmUnregisterThumbnail(picture.Thumbnail);
                if (picture.Below != IntPtr.Zero) DwmUnregisterThumbnail(picture.Below);
            }
            _pictures.Clear();
        }

        /// <summary>Whether Windows still has a picture of any of the windows.</summary>
        internal bool Any => _pictures.Any(p => DwmQueryThumbnailSourceSize(p.Thumbnail, out var size) == 0 && size.Width > 0 && size.Height > 0);

        /// <summary>Whether a window has another size than when its picture was drawn.</summary>
        internal bool Reshaped => _pictures.Any(p => DwmQueryThumbnailSourceSize(p.Thumbnail, out var size) == 0 && size.Width > 0 && size.Height > 0
            && (size.Width != p.Wide || size.Height != p.High));

        /// <summary>The height for pictures this wide: only as tall as the tallest one, so wide windows don't sit in an
        /// empty band.</summary>
        internal double HeightFor(double width, double scale)
        {
            double tallest = _pictures.Select(p => DwmQueryThumbnailSourceSize(p.Thumbnail, out var size) == 0 && size.Width > 0
                ? Math.Min(size.Height / scale, width * size.Height / size.Width) : 0).DefaultIfEmpty(0).Max();
            return Math.Max(width / 4, Math.Min(width * 5 / 8, Math.Ceiling(tallest)));
        }

        /// <summary>The size of the window shown in a place, or nothing when Windows has no picture of it.</summary>
        internal Size WindowIn(FrameworkElement place, double scale)
            => _pictures.FirstOrDefault(p => p.Place == place) is { } found && DwmQueryThumbnailSourceSize(found.Thumbnail, out var size) == 0
                ? new Size(Math.Max(0, size.Width) / scale, Math.Max(0, size.Height) / scale) : new Size(0, 0);

        internal IEnumerable<FrameworkElement> Places => _pictures.Select(p => p.Place);

        /// <summary>Leaves the corner at the end of a picture's first line free for its close button. Seen after Draw.</summary>
        internal void Cut(FrameworkElement place, bool cut)
        {
            foreach (var picture in _pictures) if (picture.Place == place) picture.Cut = cut;
        }

        /// <summary>How solid all of them are, from 0 to 1. The window's own opacity doesn't reach them.</summary>
        internal void Fade(double solid)
        {
            _solid = (byte)Math.Round(255 * Math.Max(0, Math.Min(1, solid)));
            var properties = new ThumbnailProperties { Flags = 4, Opacity = _solid };
            foreach (var picture in _pictures)
            {
                DwmUpdateThumbnailProperties(picture.Thumbnail, ref properties);
                if (picture.Below != IntPtr.Zero) DwmUpdateThumbnailProperties(picture.Below, ref properties);
            }
        }

        /// <summary>A picture in its two parts: a first line as high as the close button, which ends before the button when it
        /// is there, and the rest. Always two, because Windows scales a part more finely than a whole window, which would be
        /// seen as the button comes.</summary>
        /// <param name="wide">The window's own size, with <paramref name="high"/>.</param>
        /// <param name="left">The line ends on the left.</param>
        internal static (DesktopNative.Rect To, DesktopNative.Rect From)[] Parts(DesktopNative.Rect to, int wide, int high, int corner, bool cut, bool left)
        {
            if (to.Height <= corner) return [(to, new() { Right = wide, Bottom = high })];
            int line = (int)Math.Round((double)corner * high / to.Height), end = cut ? corner : 0, away = (int)Math.Round((double)end * wide / to.Width);
            return
            [
                (new() { Left = to.Left + (left ? end : 0), Top = to.Top, Right = to.Right - (left ? 0 : end), Bottom = to.Top + corner },
                    new() { Left = left ? away : 0, Right = wide - (left ? 0 : away), Bottom = line }),
                (new() { Left = to.Left, Top = to.Top + corner, Right = to.Right, Bottom = to.Bottom }, new() { Top = line, Right = wide, Bottom = high }),
            ];
        }

        /// <summary>Where a place starts on the window that <paramref name="content"/> belongs to.</summary>
        private static Point StartOf(FrameworkElement place, FrameworkElement content)
        {
            var at = place.TranslatePoint(new Point(), content);
            if (content.FlowDirection == FlowDirection.RightToLeft) at.X = content.ActualWidth - at.X - place.ActualWidth;
            return at;
        }

        /// <summary>A place in pixels of the screen, from the start of <paramref name="content"/>.</summary>
        internal static DesktopNative.Rect PixelsOf(FrameworkElement place, FrameworkElement content, double scale)
        {
            var at = StartOf(place, content);
            int left = (int)Math.Round(at.X * scale), top = (int)Math.Round(at.Y * scale);
            return new() { Left = left, Top = top, Right = left + (int)Math.Round(place.ActualWidth * scale), Bottom = top + (int)Math.Round(place.ActualHeight * scale) };
        }

        /// <summary>Puts each window's picture in its place: whole, in proportion, and never larger than life.</summary>
        internal void Draw(FrameworkElement content, double scale)
        {
            foreach (var picture in _pictures)
            {
                if (DwmQueryThumbnailSourceSize(picture.Thumbnail, out var source) != 0 || source.Width <= 0 || source.Height <= 0) continue;
                (picture.Wide, picture.High) = (source.Width, source.Height);
                if (picture.Below != IntPtr.Zero)
                {
                    // The place already has the picture's own shape (PreviewBox.cs).
                    var to = PixelsOf(picture.Place, content, scale);
                    if (to.Width <= 0 || to.Height <= 0) continue;
                    var parts = Parts(to, source.Width, source.Height, (int)Math.Round(corner * scale), picture.Cut, content.FlowDirection == FlowDirection.RightToLeft);
                    Put(picture.Thumbnail, parts[0].To, parts[0].From);
                    if (parts.Length > 1) Put(picture.Below, parts[1].To, parts[1].From);
                    continue;
                }
                var at = StartOf(picture.Place, content);
                double room = picture.Place.ActualWidth * scale, down = picture.Place.ActualHeight * scale;
                double fit = Math.Min(1, Math.Min(room / source.Width, down / source.Height));
                int width = (int)(source.Width * fit), height = (int)(source.Height * fit);
                int left = (int)Math.Round(at.X * scale + (room - width) / 2), top = (int)Math.Round(at.Y * scale + (down - height) / 2);
                Put(picture.Thumbnail, new() { Left = left, Top = top, Right = left + width, Bottom = top + height }, null);
            }
        }

        private void Put(IntPtr thumbnail, DesktopNative.Rect to, DesktopNative.Rect? from)
        {
            var properties = new ThumbnailProperties
            {
                Flags = 1 | (from == null ? 0 : 2) | 4 | 8,   // where, which part, how solid, and shown
                Destination = to, Source = from ?? default,
                Opacity = _solid, Visible = 1,
            };
            DwmUpdateThumbnailProperties(thumbnail, ref properties);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PictureSize { internal int Width, Height; }

        [StructLayout(LayoutKind.Sequential, Pack = 1)]
        private struct ThumbnailProperties
        {
            internal int Flags;
            internal DesktopNative.Rect Destination, Source;
            internal byte Opacity;
            internal int Visible, ClientAreaOnly;
        }

        [DllImport("dwmapi.dll")] private static extern int DwmRegisterThumbnail(IntPtr onto, IntPtr of, out IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmUnregisterThumbnail(IntPtr thumbnail);
        [DllImport("dwmapi.dll")] private static extern int DwmQueryThumbnailSourceSize(IntPtr thumbnail, out PictureSize size);
        [DllImport("dwmapi.dll")] private static extern int DwmUpdateThumbnailProperties(IntPtr thumbnail, ref ThumbnailProperties properties);
    }
}
