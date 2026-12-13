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

        [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern bool EnumDisplaySettingsEx(string screen, int which, ref DeviceMode mode, int flags);
        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string screen, ref DeviceMode mode, IntPtr window, int flags, IntPtr parameter);
        [DllImport("user32.dll", EntryPoint = "ChangeDisplaySettingsExW", CharSet = CharSet.Unicode)]
        private static extern int ChangeDisplaySettingsEx(string? screen, IntPtr mode, IntPtr window, int flags, IntPtr parameter);
    }
}
