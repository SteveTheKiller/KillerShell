using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

namespace KillerShell.Desktop
{
    /// <summary>Live pictures of other programs' windows, which Windows draws straight onto one of this process's
    /// (TaskPreviews.cs, Switcher.cs). They are flat and lie over everything that window draws itself.</summary>
    internal sealed class LivePictures(IntPtr onto)
    {
        private readonly List<(IntPtr Thumbnail, FrameworkElement Place)> _pictures = [];

        /// <summary>False when Windows has no picture of that window to give.</summary>
        internal bool Add(IntPtr window, FrameworkElement place)
        {
            if (DwmRegisterThumbnail(onto, window, out IntPtr thumbnail) != 0) return false;
            _pictures.Add((thumbnail, place));
            return true;
        }

        internal void Clear()
        {
            foreach (var (thumbnail, _) in _pictures) DwmUnregisterThumbnail(thumbnail);
            _pictures.Clear();
        }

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
            => _pictures.FirstOrDefault(p => p.Place == place) is { Place: not null } found && DwmQueryThumbnailSourceSize(found.Thumbnail, out var size) == 0
                ? new Size(Math.Max(0, size.Width) / scale, Math.Max(0, size.Height) / scale) : new Size(0, 0);

        internal IEnumerable<FrameworkElement> Places => _pictures.Select(p => p.Place);

        /// <summary>Fits each window's picture in its place, whole and in proportion, and never larger than life.</summary>
        internal void Draw(FrameworkElement content, double scale)
        {
            foreach (var (thumbnail, place) in _pictures)
            {
                if (DwmQueryThumbnailSourceSize(thumbnail, out var source) != 0 || source.Width <= 0 || source.Height <= 0) continue;
                var at = place.TranslatePoint(new Point(), content);
                if (content.FlowDirection == FlowDirection.RightToLeft) at.X = content.ActualWidth - at.X - place.ActualWidth;
                double room = place.ActualWidth * scale, down = place.ActualHeight * scale;
                double fit = Math.Min(1, Math.Min(room / source.Width, down / source.Height));
                int width = (int)(source.Width * fit), height = (int)(source.Height * fit);
                int left = (int)Math.Round(at.X * scale + (room - width) / 2), top = (int)Math.Round(at.Y * scale + (down - height) / 2);
                var properties = new ThumbnailProperties
                {
                    Flags = 1 | 4 | 8,   // where, how solid, and shown
                    Destination = new DesktopNative.Rect { Left = left, Top = top, Right = left + width, Bottom = top + height },
                    Opacity = 255, Visible = 1,
                };
                DwmUpdateThumbnailProperties(thumbnail, ref properties);
            }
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
