using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using KillerShell.Desktop;

namespace KillerShell.Services
{
    /// <summary>Windows' screens, through EnumDisplaySettingsEx and ChangeDisplaySettingsEx.</summary>
    internal sealed class WindowsDisplay : IDisplayStore
    {
        private const int CurrentSettings = -1;                                       // ENUM_CURRENT_SETTINGS
        private const int Position = 0x20, Orientation = 0x80, Size = 0x80000 | 0x100000, Frequency = 0x400000;   // DM_*
        private const int SaveIt = 1, TestOnly = 2, NotYet = 0x10000000, MainScreen = 0x10;   // CDS_UPDATEREGISTRY, CDS_TEST, CDS_NORESET, CDS_SET_PRIMARY

        public IReadOnlyList<DisplayScreen> Screens()
            => [.. DesktopNative.Screens().OrderBy(screen => screen.Device, StringComparer.OrdinalIgnoreCase)
                .Select(screen => (screen.Device, Found: Read(screen.Device, CurrentSettings))).Where(screen => screen.Found != null)
                .Select(screen => new DisplayScreen(screen.Device, screen.Found!.Value.X, screen.Found.Value.Y, Mode(screen.Found.Value)))];

        public IReadOnlyList<DisplayMode> Modes(string screen)
        {
            var modes = new List<DisplayMode>();
            for (int i = 0; Read(screen, i) is { } mode; i++)
                if (mode.Bits == 32 && (mode.Flags & 2) == 0) modes.Add(Mode(mode));   // not the interlaced ones
            return modes;
        }

        public bool Show(string screen, DisplayMode mode) => Change(screen, mode, TestOnly) && Change(screen, mode, 0);
        public bool Save(string screen, DisplayMode mode) => Change(screen, mode, SaveIt);

        public bool Arrange(IReadOnlyList<(string Screen, int X, int Y)> places)
        {
            var before = places.Select(place => (place.Screen, Settings: Read(place.Screen, CurrentSettings))).ToArray();
            if (before.Any(screen => screen.Settings == null)) return false;

            // Windows takes the new main screen first, then the rest, and moves them all at once at the end.
            bool done = places.OrderBy(place => (place.X, place.Y) == (0, 0) ? 0 : 1).All(place => Place(place.Screen, place.X, place.Y)) && Apply();
            if (!done)
            {
                foreach (var (screen, settings) in before.OrderBy(screen => (screen.Settings!.Value.X, screen.Settings.Value.Y) == (0, 0) ? 0 : 1))
                    Place(screen, settings!.Value.X, settings.Value.Y);
                Apply();
            }
            return done;
        }

        private const int PathSize = 72, ModeSize = 64;   // DISPLAYCONFIG_PATH_INFO, DISPLAYCONFIG_MODE_INFO
        private const int AllPaths = 1, SavedPaths = 4;   // QDC_ALL_PATHS, QDC_DATABASE_CURRENT

        public DisplayLayout? Layout()
        {
            // Each path is a way from a graphics card to a monitor. Its monitor is the twelve bytes at 20, and whether that
            // one is connected is at 60.
            if (Paths(AllPaths, out _) is not { } all) return null;
            int connected = Enumerable.Range(0, all.Length / PathSize).Where(path => BitConverter.ToInt32(all, path * PathSize + 60) != 0)
                .Select(path => BitConverter.ToString(all, path * PathSize + 20, 12)).Distinct().Count();
            if (connected < 2 || Paths(SavedPaths, out int layout) == null) return null;
            return Enum.IsDefined(typeof(DisplayLayout), layout) ? (DisplayLayout)layout : null;
        }

        public bool SetLayout(DisplayLayout layout) => SetDisplayConfig(0, IntPtr.Zero, 0, IntPtr.Zero, 0x80 | (int)layout) == 0;   // SDC_APPLY

        private static byte[]? Paths(int which, out int layout)
        {
            layout = 0;
            for (int i = 0; i < 3; i++)
            {
                if (GetDisplayConfigBufferSizes(which, out int paths, out int modes) != 0) return null;
                byte[] found = new byte[paths * PathSize], about = new byte[modes * ModeSize];
                int error = which == SavedPaths ? QueryDisplayConfig(which, ref paths, found, ref modes, about, out layout) : QueryDisplayConfig(which, ref paths, found, ref modes, about, IntPtr.Zero);
                if (error == 0) return [.. found.Take(paths * PathSize)];
                if (error != 122) return null;   // a monitor was plugged in between the two calls, so there is more to read
            }
            return null;
        }

        private static bool Place(string screen, int x, int y)
        {
            if (Read(screen, CurrentSettings) is not { } settings) return false;
            settings.X = x;
            settings.Y = y;
            settings.Fields = Position;
            return ChangeDisplaySettingsEx(screen, ref settings, IntPtr.Zero, SaveIt | NotYet | ((x, y) == (0, 0) ? MainScreen : 0), IntPtr.Zero) == 0;
        }

        private static bool Apply() => ChangeDisplaySettingsEx(null, IntPtr.Zero, IntPtr.Zero, 0, IntPtr.Zero) == 0;

        private static bool Change(string screen, DisplayMode mode, int how)
        {
            if (Read(screen, CurrentSettings) is not { } settings) return false;
            settings.Width = mode.Width;
            settings.Height = mode.Height;
            settings.Hertz = mode.Hertz;
            settings.Turn = mode.Turn;
            settings.Fields = Size | Orientation | Frequency;
            return ChangeDisplaySettingsEx(screen, ref settings, IntPtr.Zero, how, IntPtr.Zero) == 0;
        }

        private static DeviceMode? Read(string screen, int which)
        {
            var mode = new DeviceMode { StructSize = (short)Marshal.SizeOf(typeof(DeviceMode)) };
            return EnumDisplaySettingsEx(screen, which, ref mode, 0) ? mode : null;
        }

        private static DisplayMode Mode(DeviceMode mode) => new(mode.Width, mode.Height, mode.Hertz, mode.Turn);

        // DEVMODEW, with only the members used here.
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DeviceMode
        {
            [FieldOffset(68)] internal short StructSize;
            [FieldOffset(72)] internal int Fields;
            [FieldOffset(76)] internal int X;
            [FieldOffset(80)] internal int Y;
            [FieldOffset(84)] internal int Turn;
            [FieldOffset(168)] internal int Bits;
            [FieldOffset(172)] internal int Width;
            [FieldOffset(176)] internal int Height;
            [FieldOffset(180)] internal int Flags;
            [FieldOffset(184)] internal int Hertz;
        }

        [DllImport("user32.dll")] private static extern int GetDisplayConfigBufferSizes(int which, out int paths, out int modes);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(int which, ref int paths, [Out] byte[] found, ref int modes, [Out] byte[] about, out int layout);
        [DllImport("user32.dll")] private static extern int QueryDisplayConfig(int which, ref int paths, [Out] byte[] found, ref int modes, [Out] byte[] about, IntPtr none);
        [DllImport("user32.dll")] private static extern int SetDisplayConfig(int paths, IntPtr path, int modes, IntPtr mode, int flags);
        [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsEx(string screen, int which, ref DeviceMode mode, int flags);
        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string screen, ref DeviceMode mode, IntPtr window, int flags, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string? screen, IntPtr mode, IntPtr window, int flags, IntPtr parameter);
    }
}
