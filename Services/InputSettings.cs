using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>What the Mouse and keyboard page shows. Touchpad is null when there is no precision touchpad,
    /// or when Windows is older than 11 24H2 and can't say.</summary>
    internal sealed record InputState(int PointerSpeed, bool Swapped, int ScrollLines, int RepeatDelay, int RepeatRate,
        TouchpadState? Touchpad, IReadOnlyList<KeyboardLayout> Layouts, string? DefaultLayout);

    internal sealed record TouchpadState(int Speed, bool Tap, bool TwoFingerTap, bool Natural, bool WithMouse);

    /// <param name="Id">The layout's handle written as hex, which is how Windows is told which one to use.</param>
    internal sealed record KeyboardLayout(string Id, string Name);

    internal interface IInputStore
    {
        InputState Read();
        bool SetPointerSpeed(int speed);
        bool SetSwapped(bool swapped);
        bool SetScrollLines(int lines);
        bool SetRepeatDelay(int delay);
        bool SetRepeatRate(int rate);
        bool SetTouchpad(TouchpadState touchpad);
        bool SetDefaultLayout(string id);
    }

    /// <summary>Windows' own input settings, through SystemParametersInfo, saved to the profile and announced to every window.</summary>
    internal sealed class WindowsInput : IInputStore
    {
        private const uint Save = 3;   // SPIF_UPDATEINIFILE | SPIF_SENDCHANGE

        public InputState Read()
        {
            int speed = 10, lines = 3, delay = 1, rate = 31;
            Get(0x70, ref speed);   // SPI_GETMOUSESPEED
            Get(0x68, ref lines);   // SPI_GETWHEELSCROLLLINES
            Get(0x16, ref delay);   // SPI_GETKEYBOARDDELAY
            Get(0x0A, ref rate);    // SPI_GETKEYBOARDSPEED
            var layouts = Layouts();
            IntPtr chosen = IntPtr.Zero;
            string? current = SystemParametersInfo(0x59, 0, ref chosen, 0) ? Hex(chosen) : null;   // SPI_GETDEFAULTINPUTLANG
            return new(speed, GetSystemMetrics(23) != 0, lines, delay, rate, Touchpad(), layouts, current);
        }

        public bool SetPointerSpeed(int speed) => SystemParametersInfo(0x71, 0, (IntPtr)Math.Max(1, Math.Min(20, speed)), Save);
        public bool SetSwapped(bool swapped) => SystemParametersInfo(0x21, swapped ? 1u : 0u, IntPtr.Zero, Save);
        public bool SetScrollLines(int lines) => SystemParametersInfo(0x69, (uint)Math.Max(1, Math.Min(20, lines)), IntPtr.Zero, Save);
        public bool SetRepeatDelay(int delay) => SystemParametersInfo(0x17, (uint)Math.Max(0, Math.Min(3, delay)), IntPtr.Zero, Save);
        public bool SetRepeatRate(int rate) => SystemParametersInfo(0x0B, (uint)Math.Max(0, Math.Min(31, rate)), IntPtr.Zero, Save);

        public bool SetDefaultLayout(string id)
        {
            var layout = (IntPtr)long.Parse(id, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
            return SystemParametersInfo(0x5A, 0, ref layout, Save);   // SPI_SETDEFAULTINPUTLANG
        }

        public bool SetTouchpad(TouchpadState touchpad)
        {
            var now = new Pad { Version = 1 };
            if (!SystemParametersInfo(0xAE, (uint)Marshal.SizeOf<Pad>(), ref now, 0)) return false;   // SPI_GETTOUCHPADPARAMETERS
            now.User = Touchpads.Write(now.User, touchpad);
            now.CursorSpeed = (uint)Math.Max(1, Math.Min(20, touchpad.Speed));
            return SystemParametersInfo(0xAF, (uint)Marshal.SizeOf<Pad>(), ref now, Save);
        }

        private static TouchpadState? Touchpad()
        {
            var pad = new Pad { Version = 1 };
            try
            {
                if (!SystemParametersInfo(0xAE, (uint)Marshal.SizeOf<Pad>(), ref pad, 0) || (pad.System & 1) == 0) return null;
            }
            catch (EntryPointNotFoundException) { return null; }
            return Touchpads.Read(pad.User, (int)pad.CursorSpeed);
        }

        private static List<KeyboardLayout> Layouts()
        {
            int count = GetKeyboardLayoutList(0, null);
            var handles = new IntPtr[Math.Max(0, count)];
            if (count > 0) GetKeyboardLayoutList(count, handles);
            return [.. handles.Distinct().Select(handle =>
            {
                int language = (int)((long)handle & 0xFFFF);
                string name;
                try { name = CultureInfo.GetCultureInfo(language).NativeName; }
                catch (CultureNotFoundException) { name = Hex(handle); }
                return new KeyboardLayout(Hex(handle), name);
            })];
        }

        private static string Hex(IntPtr handle) => ((long)handle).ToString("X8", CultureInfo.InvariantCulture);

        private static void Get(uint what, ref int value)
        {
            int read = 0;
            if (SystemParametersInfo(what, 0, ref read, 0)) value = read;
        }

        // The touchpad's settings, as winuser.h lays them out: TOUCHPAD_PARAMETERS_V1.
        [StructLayout(LayoutKind.Sequential)]
        internal struct Pad
        {
            public uint Version, MaxContacts, LegacyFeatures, System, User;
            public int Sensitivity;
            public uint CursorSpeed, FeedbackIntensity, ClickForce, ZoneWidth, ZoneHeight;
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, IntPtr value, uint save);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, ref int value, uint save);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, ref IntPtr value, uint save);
        [DllImport("user32.dll", SetLastError = true)] private static extern bool SystemParametersInfo(uint action, uint number, ref Pad value, uint save);
        [DllImport("user32.dll")] private static extern int GetSystemMetrics(int index);
        [DllImport("user32.dll")] private static extern int GetKeyboardLayoutList(int count, IntPtr[]? list);
    }

    /// <summary>The touchpad's user switches, packed one per bit after the bits Windows fills in itself.</summary>
    internal static class Touchpads
    {
        private const uint WithMouse = 1, Tap = 4, TwoFingerTap = 16, Natural = 512;

        internal static TouchpadState Read(uint bits, int speed)
            => new(speed, (bits & Tap) != 0, (bits & TwoFingerTap) != 0, (bits & Natural) == 0, (bits & WithMouse) != 0);

        /// <summary>Changes only the four switches the page shows and keeps every other bit as Windows had it.
        /// Natural scrolling is Windows' default, which it calls not reversed.</summary>
        internal static uint Write(uint bits, TouchpadState touchpad)
        {
            bits = Set(bits, WithMouse, touchpad.WithMouse);
            bits = Set(bits, Tap, touchpad.Tap);
            bits = Set(bits, TwoFingerTap, touchpad.TwoFingerTap);
            return Set(bits, Natural, !touchpad.Natural);

            static uint Set(uint bits, uint bit, bool on) => on ? bits | bit : bits & ~bit;
        }
    }
}
