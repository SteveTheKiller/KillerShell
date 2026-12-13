using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Desktop
{
    /// <summary>Windows' ways to fit a picture to a screen, with its own numbers.</summary>
    internal enum WallpaperFit { Center, Tile, Stretch, Fit, Fill, Span }

    /// <summary>What is behind the icons on one screen. It is read from Windows, where the user chooses it, and never changed.</summary>
    internal sealed record Wallpaper(string Picture, WallpaperFit Fit, Color Background)
    {
        /// <summary>The wallpaper of a screen, by the name Windows gives the monitor.</summary>
        internal static Wallpaper Of(string screen)
        {
            object? source = null;
            try
            {
                source = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")));
                var desktop = (IDesktopWallpaper)source;
                int fit = desktop.GetPosition(out int position) == 0 ? position : (int)WallpaperFit.Fill;
                var background = desktop.GetBackgroundColor(out uint color) == 0 ? Color.FromRgb((byte)color, (byte)(color >> 8), (byte)(color >> 16)) : Colors.Black;
                string picture = desktop.GetWallpaper(screen, out string found) == 0 ? found ?? "" : "";
                return new Wallpaper(picture, Enum.IsDefined(typeof(WallpaperFit), fit) ? (WallpaperFit)fit : WallpaperFit.Fill, background);
            }
            catch (Exception error) when (error is COMException or InvalidCastException) { return new Wallpaper("", WallpaperFit.Fill, Colors.Black); }
            finally { if (source != null) Marshal.ReleaseComObject(source); }
        }

        /// <summary>The picture, no bigger than <paramref name="most"/> pixels across, or null when there is none to show. Slow: call it off the window's thread.</summary>
        internal BitmapSource? Load(int most)
        {
            if (Picture.Length == 0) return null;
            try
            {
                // Read in whole, so the file can be replaced while it is on show.
                using var file = new FileStream(Picture, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                int width = BitmapFrame.Create(file, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None).PixelWidth;
                file.Position = 0;
                var picture = new BitmapImage();
                picture.BeginInit();
                picture.CacheOption = BitmapCacheOption.OnLoad;
                picture.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                if (Fit is not (WallpaperFit.Center or WallpaperFit.Tile) && width > most) picture.DecodePixelWidth = most;
                picture.StreamSource = file;
                picture.EndInit();
                picture.Freeze();
                return picture;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or NotSupportedException or FileFormatException or COMException or ArgumentException or OverflowException) { return null; }
        }

        /// <summary>Where the whole picture goes, in pixels from the screen's corner. For a tile, where the first one does.</summary>
        internal static Rect Place(WallpaperFit fit, Size picture, Rect screen, Rect all)
        {
            if (picture.Width <= 0 || picture.Height <= 0) return Rect.Empty;
            switch (fit)
            {
                case WallpaperFit.Stretch: return new Rect(0, 0, screen.Width, screen.Height);
                case WallpaperFit.Tile: return new Rect(0, 0, picture.Width, picture.Height);
                case WallpaperFit.Center: return Middle(picture, 1, screen);
                case WallpaperFit.Fit: return Middle(picture, Math.Min(screen.Width / picture.Width, screen.Height / picture.Height), screen);
                case WallpaperFit.Span:
                    var whole = Middle(picture, Math.Max(all.Width / picture.Width, all.Height / picture.Height), all);
                    whole.Offset(all.X - screen.X, all.Y - screen.Y);
                    return whole;
                default: return Middle(picture, Math.Max(screen.Width / picture.Width, screen.Height / picture.Height), screen);
            }
        }

        private static Rect Middle(Size picture, double scale, Rect room)
        {
            double width = picture.Width * scale, height = picture.Height * scale;
            return new Rect((room.Width - width) / 2, (room.Height - height) / 2, width, height);
        }

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("B92B56A9-8B55-4E14-9A89-0199BBB6F93B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDesktopWallpaper
        {
            [PreserveSig] int SetWallpaper();
            [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string monitor, [MarshalAs(UnmanagedType.LPWStr)] out string picture);
            [PreserveSig] int GetMonitorDevicePathAt();
            [PreserveSig] int GetMonitorDevicePathCount();
            [PreserveSig] int GetMonitorRect();
            [PreserveSig] int SetBackgroundColor();
            [PreserveSig] int GetBackgroundColor(out uint color);
            [PreserveSig] int SetPosition();
            [PreserveSig] int GetPosition(out int position);
        }
    }
}
