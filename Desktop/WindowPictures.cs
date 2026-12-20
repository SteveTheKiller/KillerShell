using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>Still pictures of other programs' windows, for the album flow, which turns them as no live picture can be.
    /// The last one of each window is kept, so it is there at once the next time and for a window minimized since.</summary>
    internal sealed class WindowPictures(Dispatcher dispatcher)
    {
        private const int Widest = 900;
        private readonly Dictionary<IntPtr, ImageSource> _last = [];
        private readonly HashSet<IntPtr> _asked = [];

        internal ImageSource? Last(IntPtr window) => _last.TryGetValue(window, out var picture) ? picture : null;

        /// <summary>Forgets every window but these.</summary>
        internal void Keep(IEnumerable<IntPtr> windows)
        {
            foreach (var gone in _last.Keys.Except(windows).ToList()) _last.Remove(gone);
        }

        /// <summary>Takes a new picture on a thread of its own, since the window's program draws it and may be slow.
        /// Nothing is found for a minimized or frozen window.</summary>
        internal void Ask(IntPtr window, Action<ImageSource> found)
        {
            if (!_asked.Add(window)) return;   // still being drawn from the last time
            Task.Run(() => Take(window)).ContinueWith(taken => dispatcher.BeginInvoke(new Action(() =>
            {
                _asked.Remove(window);
                if (taken.Status != TaskStatus.RanToCompletion || taken.Result is not { } taken1) return;
                var picture = BitmapSource.Create(taken1.Width, taken1.Height, 96, 96, PixelFormats.Bgr32, null, taken1.Pixels, taken1.Width * 4);
                picture.Freeze();
                _last[window] = picture;
                found(picture);
            })));
        }

        private sealed record Still(int Width, int Height, byte[] Pixels);

        private static Still? Take(IntPtr window)
        {
            if (WindowControl.IsMinimized(window) || IsHungAppWindow(window)) return null;
            var whole = DesktopNative.BoundsOf(window);
            // Windows counts the see-through edges a window is resized by. The picture leaves them out.
            if (DwmGetWindowAttribute(window, 9, out DesktopNative.Rect seen, Marshal.SizeOf(typeof(DesktopNative.Rect))) != 0 || seen.Width <= 0) seen = whole;
            if (whole.Width <= 0 || whole.Height <= 0 || seen.Height <= 0) return null;
            double fit = Math.Min(1, (double)Widest / seen.Width);
            int width = Math.Max(1, (int)(seen.Width * fit)), height = Math.Max(1, (int)(seen.Height * fit));

            IntPtr screen = GetDC(IntPtr.Zero), full = CreateCompatibleDC(screen), small = CreateCompatibleDC(screen);
            IntPtr drawn = CreateCompatibleBitmap(screen, whole.Width, whole.Height), shrunk = IntPtr.Zero, oldDrawn = IntPtr.Zero, oldShrunk = IntPtr.Zero;
            try
            {
                var shape = new BitmapShape { Size = 40, Width = width, Height = -height, Planes = 1, Bits = 32 };   // top row first
                shrunk = CreateDIBSection(screen, ref shape, 0, out IntPtr pixels, IntPtr.Zero, 0);
                if (drawn == IntPtr.Zero || shrunk == IntPtr.Zero) return null;
                oldDrawn = SelectObject(full, drawn);
                oldShrunk = SelectObject(small, shrunk);
                if (!PrintWindow(window, full, 2)) return null;   // PW_RENDERFULLCONTENT, which browsers need
                SetStretchBltMode(small, 4);   // HALFTONE
                GetDpiForMonitor(MonitorFromWindow(window, 2), 0, out int screenDpi, out _);
                var part = PartDrawn(whole, seen, GetDpiForWindow(window), screenDpi);
                StretchBlt(small, 0, 0, width, height, full, part.Left, part.Top, part.Width, part.Height, 0xCC0020);
                GdiFlush();
                var copy = new byte[width * height * 4];
                Marshal.Copy(pixels, copy, 0, copy.Length);
                if ((DesktopNative.ExtendedStyle(window) & 0x400000) != 0) TurnAround(copy, width);   // a right-to-left window is printed back to front
                return IsBlank(copy) ? null : new Still(width, height, copy);
            }
            finally
            {
                if (oldDrawn != IntPtr.Zero) SelectObject(full, oldDrawn);
                if (oldShrunk != IntPtr.Zero) SelectObject(small, oldShrunk);
                if (drawn != IntPtr.Zero) DeleteObject(drawn);
                if (shrunk != IntPtr.Zero) DeleteObject(shrunk);
                DeleteDC(full);
                DeleteDC(small);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        /// <summary>Where in its own drawing the seen part of a window is. A program that leaves scaling to Windows draws
        /// itself at its own size, and only the screen shows it bigger.</summary>
        internal static DesktopNative.Rect PartDrawn(DesktopNative.Rect whole, DesktopNative.Rect seen, int windowDpi, int screenDpi)
        {
            double scale = windowDpi > 0 && screenDpi > 0 ? (double)windowDpi / screenDpi : 1;
            int Drawn(int distance) => (int)Math.Round(distance * scale);
            return new DesktopNative.Rect
            {
                Left = Drawn(seen.Left - whole.Left), Top = Drawn(seen.Top - whole.Top),
                Right = Drawn(seen.Right - whole.Left), Bottom = Drawn(seen.Bottom - whole.Top),
            };
        }

        internal static void TurnAround(byte[] pixels, int width)
        {
            for (int row = 0; row < pixels.Length; row += width * 4)
                for (int left = row, right = row + (width - 1) * 4; left < right; left += 4, right -= 4)
                    for (int part = 0; part < 4; part++) (pixels[left + part], pixels[right + part]) = (pixels[right + part], pixels[left + part]);
        }

        /// <summary>All black, which is what a window that won't be pictured gives.</summary>
        internal static bool IsBlank(byte[] pixels)
        {
            for (int i = 0; i < pixels.Length; i++)
                if (i % 4 != 3 && pixels[i] != 0) return false;
            return true;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct BitmapShape
        {
            internal int Size, Width, Height;
            internal short Planes, Bits;
            internal int Compression, ImageSize, AcrossPerMeter, DownPerMeter, Used, Important, Colors;
        }

        [DllImport("user32.dll")] private static extern bool PrintWindow(IntPtr window, IntPtr dc, int flags);
        [DllImport("user32.dll")] private static extern bool IsHungAppWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, int otherwise);
        [DllImport("shcore.dll")] private static extern int GetDpiForMonitor(IntPtr monitor, int kind, out int across, out int down);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateCompatibleBitmap(IntPtr dc, int width, int height);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapShape shape, int use, out IntPtr pixels, IntPtr section, int offset);
        [DllImport("gdi32.dll")] private static extern IntPtr SelectObject(IntPtr dc, IntPtr thing);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr thing);
        [DllImport("gdi32.dll")] private static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] private static extern int SetStretchBltMode(IntPtr dc, int mode);
        [DllImport("gdi32.dll")] private static extern bool GdiFlush();
        [DllImport("gdi32.dll")] private static extern bool StretchBlt(IntPtr onto, int x, int y, int width, int height, IntPtr from, int fromX, int fromY, int fromWidth, int fromHeight, int how);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out DesktopNative.Rect value, int size);
    }
}
