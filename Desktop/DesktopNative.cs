using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;

namespace KillerShell.Desktop
{
    /// <summary>The Windows calls the taskbar makes about screens, scaling and its own edge.</summary>
    internal static class DesktopNative
    {
        [StructLayout(LayoutKind.Sequential)]
        internal struct Rect
        {
            internal int Left, Top, Right, Bottom;
            internal readonly int Width => Right - Left;
            internal readonly int Height => Bottom - Top;
        }

        /// <summary>One screen, in real pixels. Device (\\.\DISPLAY1) is renumbered as screens come and
        /// go; Id names the monitor and the socket it is plugged into, so it is what gets saved.</summary>
        internal sealed record Screen(IntPtr Handle, string Device, string Id, Rect Bounds, Rect WorkArea, bool IsMain);

        internal const int AbmNew = 0, AbmRemove = 1, AbmQueryPos = 2, AbmSetPos = 3;
        internal const int AbnPosChanged = 1, AbnFullScreenApp = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct AppBarData
        {
            internal int Size;
            internal IntPtr Window;
            internal int Callback;
            internal int Edge;
            internal Rect Bounds;
            internal IntPtr Parameter;
        }

        /// <summary>Has this process draw each window at its own screen's scaling. Only works before WPF
        /// loads (EntryPoint.cs).</summary>
        internal static void UseEachScreensScaling() => SetProcessDpiAwarenessContext(new IntPtr(-4));   // per monitor, version 2

        internal static double ScaleOf(IntPtr window) => GetDpiForWindow(window) is var dpi && dpi > 0 ? dpi / 96.0 : 1;

        internal static IReadOnlyList<Screen> Screens()
        {
            var screens = new List<Screen>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, ref Rect _, IntPtr _) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref info))
                    screens.Add(new Screen(monitor, info.Device, IdOf(info.Device), info.Bounds, info.WorkArea, (info.Flags & 1) != 0));
                return true;
            }, IntPtr.Zero);
            return screens;
        }

        internal static Rect BoundsOf(IntPtr window) => GetWindowRect(window, out var bounds) ? bounds : default;

        /// <summary>The whole of the screen a rectangle is on, or most of it.</summary>
        internal static Rect ScreenOf(Rect place)
        {
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            return GetMonitorInfo(MonitorFromRect(ref place, 2), ref info) ? info.Bounds : place;
        }

        private static string IdOf(string device)
        {
            var display = new DisplayDevice { Size = Marshal.SizeOf(typeof(DisplayDevice)) };
            return EnumDisplayDevices(device, 0, ref display, 1) && display.Id.Length > 0 ? display.Id : device;
        }

        /// <summary>A screen's resolution. Asked of the display itself, because Windows gives a window
        /// that isn't scaled per monitor adjusted sizes for the others.</summary>
        internal static (int Width, int Height) ResolutionOf(Screen screen)
        {
            var mode = new DisplayMode { Size = (short)Marshal.SizeOf(typeof(DisplayMode)) };
            return EnumDisplaySettings(screen.Device, -1, ref mode) ? (mode.Width, mode.Height) : (screen.Bounds.Width, screen.Bounds.Height);
        }

        /// <summary>From the registry, because Windows gives an app without a version manifest the number of Windows 8.</summary>
        internal static bool IsWindows11 { get; } =
            int.TryParse(Microsoft.Win32.Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Microsoft\Windows NT\CurrentVersion", "CurrentBuildNumber", null) as string,
                out int build) && build >= 22000;

        /// <summary>Presses and lets go of the Windows key, alone or with another, which is how anything but Explorer
        /// opens Start and the panels beside the clock.</summary>
        internal static void PressWindowsKey(ushort with = 0)
        {
            if (with == 0) Send((0x5B, true), (0x5B, false));
            else Send((0x5B, true), (with, true), (with, false), (0x5B, false));
        }

        /// <summary>Lets go of a Windows key that is held, without Start opening for it.</summary>
        internal static void ReleaseWindowsKeyQuietly(ushort key) => Send((NoKey, true), (NoKey, false), (key, false));

        /// <summary>A key no program knows, so the Windows key held around it counts as part of a shortcut.</summary>
        internal static void PressNothing() => Send((NoKey, true), (NoKey, false));

        /// <summary>Ctrl+V, for the window in front.</summary>
        internal static void PressPaste() => Send((0x11, true), (0x56, true), (0x56, false), (0x11, false));

        /// <summary>Marks the keys sent from here, which KeyHook.cs leaves alone.</summary>
        internal static readonly IntPtr OwnKeys = new(0x4B53);
        private const ushort NoKey = 0xE8;

        private static void Send(params (ushort Key, bool Down)[] moves)
        {
            Input[] keys = [.. moves.Select(move => new Input { Type = 1, Key = move.Key, Flags = move.Down ? 0 : 2, Extra = OwnKeys })];
            SendInput(keys.Length, keys, Marshal.SizeOf(typeof(Input)));
        }

        /// <summary>Puts a window in front although the last click or key went to another program. Windows allows that
        /// only to the one the last input came from, which a mouse event that does nothing makes this one.</summary>
        internal static void GiveKeyboardTo(IntPtr window)
        {
            TakeTurn();
            SetForegroundWindow(window);
        }

        /// <summary>That mouse event alone, for a window about to be put in front some other way.</summary>
        internal static void TakeTurn() => SendInput(1, [new Input()], Marshal.SizeOf(typeof(Input)));

        /// <summary>Out of sight, and out of the pointer's way, without hiding it. WPF sometimes draws into a window
        /// that Windows is still bringing back, and then it stays empty.</summary>
        internal static void Cloak(IntPtr window, bool away)
        {
            int value = away ? 1 : 0;
            DwmSetWindowAttribute(window, 13, ref value, sizeof(int));   // DWMWA_CLOAK
        }

        /// <summary>Out of sight through <see cref="Cloak"/>. Windows does it too, to a window on another virtual desktop.</summary>
        internal static bool IsCloaked(IntPtr window) => DwmGetWindowAttribute(window, 14, out int why, sizeof(int)) == 0 && (why & 1) != 0;   // DWMWA_CLOAKED, DWM_CLOAKED_APP

        /// <summary>One of the windows that stay above all others.</summary>
        internal static bool IsOnTop(IntPtr window) => (ExtendedStyle(window) & 8) != 0;   // WS_EX_TOPMOST

        internal static bool IsShown(IntPtr window) => IsWindowVisible(window) && !IsIconic(window);

        /// <summary>A minimized window that nobody has seen since it opened. All Windows has of it is a small gray card with its
        /// icon, far smaller than the window itself.</summary>
        internal static bool IsUnseen(IntPtr window, double pictureWidth, double pictureHeight)
        {
            var about = new WindowPlacement { Size = Marshal.SizeOf(typeof(WindowPlacement)) };
            return IsIconic(window) && GetWindowPlacement(window, ref about) && pictureWidth < about.Normal.Width / 2.0 && pictureHeight < about.Normal.Height / 2.0;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct WindowPlacement { internal int Size, Flags, Show, MinimizedX, MinimizedY, MaximizedX, MaximizedY; internal Rect Normal; }

        [DllImport("user32.dll")] private static extern bool GetWindowPlacement(IntPtr window, ref WindowPlacement about);

        /// <summary>All of that in words, for a log.</summary>
        internal static string StateOf(IntPtr window)
            => (IsOnTop(window) ? "on top" : "not on top") + (IsShown(window) ? "" : ", hidden") + (IsCloaked(window) ? ", unseen" : "");

        internal static int ProcessOf(IntPtr window) => GetWindowThreadProcessId(window, out int process) == 0 ? 0 : process;

        internal static long ExtendedStyle(IntPtr window) => GetWindowLongPtr(window, -20).ToInt64();

        internal static void AddExtendedStyle(IntPtr window, long style)
            => SetWindowLongPtr(window, -20, new IntPtr(ExtendedStyle(window) | style));

        internal static void RemoveExtendedStyle(IntPtr window, long style)
            => SetWindowLongPtr(window, -20, new IntPtr(ExtendedStyle(window) & ~style));

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct MonitorInfo
        {
            internal int Size;
            internal Rect Bounds, WorkArea;
            internal int Flags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Device;
        }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct DisplayDevice
        {
            internal int Size;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)] internal string Name;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Description;
            internal int State;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Id;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] internal string Key;
        }

        // DEVMODEW, with only the members read here.
        [StructLayout(LayoutKind.Explicit, Size = 220)]
        private struct DisplayMode
        {
            [FieldOffset(68)] internal short Size;
            [FieldOffset(172)] internal int Width;
            [FieldOffset(176)] internal int Height;
        }

        // INPUT on 64-bit Windows, with its keyboard member. 40 bytes, the size of the mouse one.
        [StructLayout(LayoutKind.Explicit, Size = 40)]
        private struct Input
        {
            [FieldOffset(0)] internal int Type;
            [FieldOffset(8)] internal ushort Key;
            [FieldOffset(12)] internal int Flags;
            [FieldOffset(24)] internal IntPtr Extra;
        }

        private delegate bool MonitorCallback(IntPtr monitor, IntPtr dc, ref Rect bounds, IntPtr parameter);

        /// <summary>True while the pointer is in a rectangle, whatever window is under it.</summary>
        internal static bool PointerIn(Rect place)
            => GetCursorPos(out var at) && at.X >= place.Left && at.X < place.Right && at.Y >= place.Top && at.Y < place.Bottom;

        /// <summary>Cuts a window's corners round where Windows won't, or gives it its square ones back with a radius of 0.</summary>
        internal static void CutCorners(IntPtr window, int width, int height, int radius)
            => SetWindowRgn(window, radius > 0 ? CreateRoundRectRgn(0, 0, width + 1, height + 1, 2 * radius, 2 * radius) : IntPtr.Zero, true);   // Windows owns the region after

        [StructLayout(LayoutKind.Sequential)]
        private struct Spot { internal int X, Y; }

        [DllImport("user32.dll")] private static extern bool GetCursorPos(out Spot at);
        [DllImport("user32.dll")] private static extern int SetWindowRgn(IntPtr window, IntPtr region, bool draw);
        [DllImport("gdi32.dll")] private static extern IntPtr CreateRoundRectRgn(int left, int top, int right, int bottom, int width, int height);
        [DllImport("user32.dll")] private static extern bool SetProcessDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern int GetDpiForWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out Rect bounds);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref Rect place, int fallback);
        [DllImport("user32.dll")] private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorCallback callback, IntPtr parameter);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool EnumDisplayDevices(string device, int index, ref DisplayDevice display, int flags);
        [DllImport("user32.dll", EntryPoint = "EnumDisplaySettingsW", CharSet = CharSet.Unicode)] private static extern bool EnumDisplaySettings(string device, int mode, ref DisplayMode settings);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr window, int id, int modifiers, int key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] private static extern int SendInput(int count, Input[] inputs, int size);
        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] internal static extern bool EnableWindow(IntPtr window, bool on);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")] private static extern IntPtr GetWindowLongPtr(IntPtr window, int index);
        [DllImport("user32.dll", EntryPoint = "SetWindowLongPtrW")] private static extern IntPtr SetWindowLongPtr(IntPtr window, int index, IntPtr value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int RegisterWindowMessage(string name);
        [DllImport("user32.dll", SetLastError = true)] internal static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, int flags);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr window, int how);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        [DllImport("dwmapi.dll")] private static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);
        [DllImport("shell32.dll")] internal static extern IntPtr SHAppBarMessage(int message, ref AppBarData data);
    }
}
