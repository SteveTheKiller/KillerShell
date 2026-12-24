using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;

// The size and place a new window opens at: the last window's, as "left,top,width,height,max,scale" under
// HKCU\Software\KillerShell WindowBounds (Shell/WindowBounds.cs). Left and top are screen pixels, which mean the
// same on every monitor. Width and height are DIPs, so the window keeps its size when its monitor's scale changes.
// Scale is the monitor's when the window was saved, and gives back the pixels the window covered.
// Up to 1.8.1 the app was drawn at one scale and saved "left,top,width,height,max", all in units of the main
// monitor's scale, measured on the layout Windows makes up for such an app. Those values are still read.
// Invariant numbers, so a language with comma decimals reads back what it wrote.
namespace KillerShell.Services
{
    internal static class SavedWindowBounds
    {
        internal const string Setting = "WindowBounds";

        /// <summary>A monitor: where an app drawn at one scale is told it is, where it really is, and its scale.</summary>
        internal readonly record struct Screen(Rect ToldAtOneScale, Rect Bounds, Rect Work, double Scale);

        internal static string Format(Rect pixels, IReadOnlyList<Screen> screens, bool maximized)
        {
            double scale = screens.Count == 0 ? 1 : Nearest(screens, screen => screen.Bounds, pixels).Scale;
            string Number(double value) => value.ToString("0.##", CultureInfo.InvariantCulture);
            return string.Join(",", Number(pixels.X), Number(pixels.Y), Number(pixels.Width / scale), Number(pixels.Height / scale),
                               maximized ? "1" : "0", scale.ToString("0.####", CultureInfo.InvariantCulture));
        }

        /// <summary>Where a saved window opens, in screen pixels: on the monitor it was on, or the nearest one left,
        /// and all of it inside that monitor's work area.</summary>
        /// <param name="oldScale">The scale of an app drawn at one, which values from 1.8.1 and earlier are in.</param>
        /// <param name="minimum">The window's smallest size, in DIPs.</param>
        internal static bool TryPlace(string? saved, IReadOnlyList<Screen> screens, double oldScale, Size minimum,
                                      out Rect pixels, out bool maximized)
        {
            pixels = Rect.Empty;
            if (!TryParse(saved, out Rect value, out maximized, out double savedScale) || screens.Count == 0) return false;

            Screen screen;
            Point corner;
            if (savedScale > 0)
            {
                screen = Nearest(screens, s => s.Bounds, new Rect(value.X, value.Y, value.Width * savedScale, value.Height * savedScale));
                corner = value.TopLeft;
            }
            else
            {
                var told = new Rect(value.X * oldScale, value.Y * oldScale, value.Width * oldScale, value.Height * oldScale);
                screen = Nearest(screens, s => s.ToldAtOneScale, told);
                corner = new Point(
                    screen.Bounds.X + (told.X - screen.ToldAtOneScale.X) * screen.Bounds.Width / screen.ToldAtOneScale.Width,
                    screen.Bounds.Y + (told.Y - screen.ToldAtOneScale.Y) * screen.Bounds.Height / screen.ToldAtOneScale.Height);
            }

            Rect work = screen.Work;
            double width = Math.Round(Math.Min(work.Width, Math.Max(value.Width, minimum.Width) * screen.Scale));
            double height = Math.Round(Math.Min(work.Height, Math.Max(value.Height, minimum.Height) * screen.Scale));
            pixels = new Rect(Math.Round(Math.Max(work.X, Math.Min(corner.X, work.Right - width))),
                              Math.Round(Math.Max(work.Y, Math.Min(corner.Y, work.Bottom - height))), width, height);
            return true;
        }

        /// <param name="scale">0 for a value from 1.8.1 or earlier, which didn't say.</param>
        private static bool TryParse(string? saved, out Rect bounds, out bool maximized, out double scale)
        {
            bounds = Rect.Empty;
            maximized = false;
            scale = 0;
            string[] parts = (saved ?? string.Empty).Split(',');
            if (parts.Length != 5 && parts.Length != 6) return false;
            var values = new double[4];
            for (int i = 0; i < 4; i++)
                if (!TryNumber(parts[i], out values[i])) return false;
            if (values[2] <= 0 || values[3] <= 0) return false;
            if (parts.Length == 6 && (!TryNumber(parts[5], out scale) || scale <= 0)) return false;
            bounds = new Rect(values[0], values[1], values[2], values[3]);
            maximized = parts[4] == "1";
            return true;
        }

        private static bool TryNumber(string text, out double value)
            => double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
               && !double.IsNaN(value) && !double.IsInfinity(value);

        /// <summary>The monitor holding most of a window, or the closest one when none holds any of it.</summary>
        private static Screen Nearest(IReadOnlyList<Screen> screens, Func<Screen, Rect> area, Rect window)
            => screens.OrderByDescending(screen =>
                {
                    Rect shared = Rect.Intersect(area(screen), window);
                    return shared.IsEmpty ? 0 : shared.Width * shared.Height;
                })
                .ThenBy(screen =>
                {
                    Rect place = area(screen);
                    double across = Math.Max(0, Math.Max(place.X - window.Right, window.X - place.Right));
                    double down = Math.Max(0, Math.Max(place.Y - window.Bottom, window.Y - place.Bottom));
                    return across * across + down * down;
                })
                .First();

        /// <summary>How high the monitor is that a place in screen pixels is on, without its taskbar and in DIPs. NaN without a monitor.</summary>
        internal static double RoomAt(Rect place, IReadOnlyList<Screen> screens)
        {
            if (screens.Count == 0) return double.NaN;
            var screen = Nearest(screens, one => one.Bounds, place);
            return screen.Work.Height / screen.Scale;
        }

        /// <summary>The monitors as they are now, and the scale an app drawn at one scale would use on them. That is the
        /// main monitor's when this process started, which can differ from its scale now.</summary>
        internal static IReadOnlyList<Screen> ReadScreens(out double oldScale)
        {
            var real = Monitors(PerMonitor, out _);
            var told = Monitors(OneScale, out oldScale);
            var screens = new List<Screen>();
            foreach (var pair in real)
            {
                double scale = GetDpiForMonitor(pair.Key, 0, out uint dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
                Rect atOneScale = told.TryGetValue(pair.Key, out var other) ? ToRect(other.Bounds) : ToRect(pair.Value.Bounds);
                if (atOneScale.Width > 0 && atOneScale.Height > 0)
                    screens.Add(new Screen(atOneScale, ToRect(pair.Value.Bounds), ToRect(pair.Value.Work), scale));
            }
            return screens;
        }

        private static readonly IntPtr OneScale = new(-2), PerMonitor = new(-4);

        private static Dictionary<IntPtr, MonitorInfo> Monitors(IntPtr awareness, out double systemScale)
        {
            var found = new Dictionary<IntPtr, MonitorInfo>();
            IntPtr before = SetThreadDpiAwarenessContext(awareness);
            try
            {
                systemScale = GetDpiForSystem() / 96.0;
                EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref Edges _, IntPtr _) =>
                {
                    var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                    if (GetMonitorInfo(monitor, ref info)) found[monitor] = info;
                    return true;
                }, IntPtr.Zero);
            }
            finally { if (before != IntPtr.Zero) SetThreadDpiAwarenessContext(before); }
            return found;
        }

        private static Rect ToRect(Edges edges) => new(edges.Left, edges.Top, edges.Right - edges.Left, edges.Bottom - edges.Top);

        [StructLayout(LayoutKind.Sequential)]
        private struct Edges { public int Left, Top, Right, Bottom; }

        [StructLayout(LayoutKind.Sequential)]
        private struct MonitorInfo { public int Size; public Edges Bounds, Work; public uint Flags; }

        private delegate bool MonitorSeen(IntPtr monitor, IntPtr context, ref Edges area, IntPtr data);

        [DllImport("user32.dll")]
        private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);

        [DllImport("user32.dll")]
        private static extern uint GetDpiForSystem();

        [DllImport("user32.dll")]
        private static extern bool EnumDisplayMonitors(IntPtr context, IntPtr clip, MonitorSeen seen, IntPtr data);

        [DllImport("user32.dll", EntryPoint = "GetMonitorInfoW")]
        private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);

        [DllImport("shcore.dll")]
        private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint across, out uint down);
    }
}
