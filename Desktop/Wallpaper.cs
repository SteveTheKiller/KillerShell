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

    /// <summary>A folder whose pictures take turns as the wallpaper.</summary>
    internal sealed record Slideshow(string Folder, int Minutes, bool Shuffle);

    /// <summary>What is behind the icons on one screen. Windows keeps it, and the Background page in PC Settings changes it there.</summary>
    internal sealed record Wallpaper(string Picture, WallpaperFit Fit, Color Background)
    {
        private static readonly Wallpaper None = new("", WallpaperFit.Fill, Colors.Black);

        /// <summary>The wallpaper of a screen, by the name Windows gives the monitor. With no name, the one every screen
        /// shares, which has no picture when they differ.</summary>
        internal static Wallpaper Of(string? screen) => Ask(desktop =>
        {
            int fit = desktop.GetPosition(out int position) == 0 ? position : (int)WallpaperFit.Fill;
            var background = desktop.GetBackgroundColor(out uint color) == 0 ? Color.FromRgb((byte)color, (byte)(color >> 8), (byte)(color >> 16)) : Colors.Black;
            string picture = desktop.GetWallpaper(screen, out string found) == 0 ? found ?? "" : "";
            return new Wallpaper(picture, Enum.IsDefined(typeof(WallpaperFit), fit) ? (WallpaperFit)fit : WallpaperFit.Fill, background);
        }, None);

        /// <summary>Puts a picture on one screen, or on all of them.</summary>
        internal static bool SetPicture(string? screen, string picture) => Ask(desktop => desktop.SetWallpaper(screen, picture) == 0, false);

        /// <summary>Leaves the background color alone on every screen.</summary>
        internal static bool ClearPicture() => Ask(desktop => desktop.Enable(false) >= 0, false);   // 1 when it was off already

        internal static bool SetFit(WallpaperFit fit) => Ask(desktop => desktop.SetPosition((int)fit) == 0, false);

        internal static bool SetBackground(Color color)
            => Ask(desktop => desktop.SetBackgroundColor((uint)(color.R | color.G << 8 | color.B << 16)) == 0, false);

        /// <summary>The slideshow that is running, or null while there is none.</summary>
        internal static Slideshow? Slides() => Ask<Slideshow?>(desktop =>
        {
            if (desktop.GetStatus(out int status) != 0 || (status & 2) == 0) return null;
            if (desktop.GetSlideshow(out var items) != 0 || desktop.GetSlideshowOptions(out int options, out uint tick) != 0) return null;
            try
            {
                if (items.GetItemAt(0, out var first) != 0) return null;
                try
                {
                    if (first.GetDisplayName(unchecked((int)0x80058000), out string path) != 0) return null;
                    return new Slideshow(path, (int)Math.Max(1, tick / 60000),(options & 1) != 0);
                }
                finally { Marshal.ReleaseComObject(first); }
            }
            finally { Marshal.ReleaseComObject(items); }
        }, null);

        internal static bool SetSlides(Slideshow slides) => Ask(desktop =>
        {
            var itemId = typeof(IShellItem).GUID;
            var arrayId = typeof(IShellItemArray).GUID;
            if (SHCreateItemFromParsingName(slides.Folder, IntPtr.Zero, ref itemId, out var folder) != 0) return false;
            try
            {
                if (SHCreateShellItemArrayFromShellItem(folder, ref arrayId, out var items) != 0) return false;
                try
                {
                    return desktop.SetSlideshow(items) == 0
                        && desktop.SetSlideshowOptions(slides.Shuffle ? 1 : 0, (uint)slides.Minutes * 60000) == 0;
                }
                finally { Marshal.ReleaseComObject(items); }
            }
            finally { Marshal.ReleaseComObject(folder); }
        }, false);

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid id, out IShellItem item);

        [DllImport("shell32.dll")]
        private static extern int SHCreateShellItemArrayFromShellItem(IShellItem item, ref Guid id, out IShellItemArray items);

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler();
            [PreserveSig] int GetParent();
            [PreserveSig] int GetDisplayName(int kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [ComImport, Guid("B63EA76D-1F85-456F-A19C-48159EFA858B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemArray
        {
            [PreserveSig] int BindToHandler();
            [PreserveSig] int GetPropertyStore();
            [PreserveSig] int GetPropertyDescriptionList();
            [PreserveSig] int GetAttributes();
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetItemAt(uint index, out IShellItem item);
        }

        private static T Ask<T>(Func<IDesktopWallpaper, T> question, T otherwise)
        {
            object? source = null;
            try
            {
                source = Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("C2CF3110-460E-4fc1-B9D0-8A1C0C9CC4BD")));
                return question((IDesktopWallpaper)source);
            }
            catch (Exception error) when (error is COMException or InvalidCastException) { return otherwise; }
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
            [PreserveSig] int SetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] string picture);
            [PreserveSig] int GetWallpaper([MarshalAs(UnmanagedType.LPWStr)] string? monitor, [MarshalAs(UnmanagedType.LPWStr)] out string picture);
            [PreserveSig] int GetMonitorDevicePathAt();
            [PreserveSig] int GetMonitorDevicePathCount();
            [PreserveSig] int GetMonitorRect();
            [PreserveSig] int SetBackgroundColor(uint color);
            [PreserveSig] int GetBackgroundColor(out uint color);
            [PreserveSig] int SetPosition(int position);
            [PreserveSig] int GetPosition(out int position);
            [PreserveSig] int SetSlideshow(IShellItemArray items);
            [PreserveSig] int GetSlideshow(out IShellItemArray items);
            [PreserveSig] int SetSlideshowOptions(int options, uint tick);
            [PreserveSig] int GetSlideshowOptions(out int options, out uint tick);
            [PreserveSig] int AdvanceSlideshow();
            [PreserveSig] int GetStatus(out int state);
            [PreserveSig] int Enable([MarshalAs(UnmanagedType.Bool)] bool on);
        }
    }
}
