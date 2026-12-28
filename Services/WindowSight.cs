using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using KillerShell.Desktop;

namespace KillerShell.Services
{
    /// <summary>
    /// Whether anybody can see a window, for what is drawn on every frame. When Windows doesn't say, it can be seen.
    /// </summary>
    internal static class WindowSight
    {
        internal static bool CanBeSeen(IntPtr window)
            => !ScreenIsOff && !IsHidden(Hidden(window)) && !IsLocked(ReadSession().Flags) && !IsCovered(Frame(window), InFrontOf(window));

        /// <summary>True when the windows in front leave nothing of this one.</summary>
        internal static bool IsCovered(DesktopNative.Rect window, IEnumerable<DesktopNative.Rect> inFront)
        {
            if (window.Width <= 0 || window.Height <= 0) return false;
            var showing = new List<DesktopNative.Rect> { window };
            foreach (var over in inFront)
            {
                var left = new List<DesktopNative.Rect>();
                foreach (var part in showing) Without(part, over, left);
                if (left.Count == 0) return true;
                showing = left;
            }
            return false;
        }

        // Up to four pieces of a part stay: above, below, left and right of what lies over it.
        private static void Without(DesktopNative.Rect part, DesktopNative.Rect over, List<DesktopNative.Rect> left)
        {
            if (over.Left >= part.Right || over.Right <= part.Left || over.Top >= part.Bottom || over.Bottom <= part.Top) { left.Add(part); return; }
            int top = Math.Max(part.Top, over.Top), bottom = Math.Min(part.Bottom, over.Bottom);
            void Keep(int l, int t, int r, int b) { if (r > l && b > t) left.Add(new() { Left = l, Top = t, Right = r, Bottom = b }); }
            Keep(part.Left, part.Top, part.Right, top);
            Keep(part.Left, bottom, part.Right, part.Bottom);
            Keep(part.Left, top, over.Left, bottom);
            Keep(over.Right, top, part.Right, bottom);
        }

        // Only windows that surely hide what is behind them. One that can be see-through, or has a shape of its own, is left out.
        private static IEnumerable<DesktopNative.Rect> InFrontOf(IntPtr window)
        {
            const long clickedThrough = 0x20, layered = 0x80000, drawsItself = 0x200000;   // WS_EX_TRANSPARENT, WS_EX_LAYERED, WS_EX_NOREDIRECTIONBITMAP
            window = GetWindow(window, 3);   // GW_HWNDPREV
            for (int looked = 0; window != IntPtr.Zero && looked < 5000; looked++, window = GetWindow(window, 3))   // the order can change on the way
                if (IsWindowVisible(window) && !IsIconic(window) && !IsHidden(Hidden(window))
                    && (DesktopNative.ExtendedStyle(window) & (clickedThrough | layered | drawsItself)) == 0
                    && GetWindowRgnBox(window, out _) == 0)
                    yield return Frame(window);
        }

        // Without the unseen border around a window that is there to be dragged.
        private static DesktopNative.Rect Frame(IntPtr window)
            => DwmGetWindowAttribute(window, 9, out DesktopNative.Rect frame, Marshal.SizeOf<DesktopNative.Rect>()) == 0 ? frame : default;   // DWMWA_EXTENDED_FRAME_BOUNDS

        private static int Hidden(IntPtr window) => DwmGetWindowAttribute(window, 14, out int why, sizeof(int)) == 0 ? why : 0;   // DWMWA_CLOAKED

        /// <summary>For any reason: its own app, or Windows for one on another virtual desktop.</summary>
        internal static bool IsHidden(int why) => why != 0;

        internal static bool IsLocked(int flags) => flags == 0;   // WTS_SESSIONSTATE_LOCK

        /// <summary>This session's number and lock state, or -1 for both.</summary>
        internal static (int Id, int Flags) ReadSession()
        {
            if (!WTSQuerySessionInformationW(IntPtr.Zero, -1, 25, out IntPtr answer, out int size)) return (-1, -1);   // WTSSessionInfoEx
            try { return size >= 20 && Marshal.ReadInt32(answer) == 1 ? (Marshal.ReadInt32(answer, 8), Marshal.ReadInt32(answer, 16)) : (-1, -1); }
            finally { WTSFreeMemory(answer); }
        }

        internal static bool IsOff(int state) => state == 0;

        // Windows only tells when the screen goes on or off, and once right away. It is asked once, for as long as the process runs.
        private static volatile bool _screenIsOff;
        private static readonly PowerCallback Told = OnPower;
        private static readonly bool Asked = AskAboutTheScreen();

        private static bool ScreenIsOff => Asked && _screenIsOff;

        private static bool AskAboutTheScreen()
        {
            var screen = new Guid("2B84C20E-AD23-4DDF-93DB-05FFBD7EFCA5");   // GUID_SESSION_DISPLAY_STATUS
            var ask = new PowerAsk { Callback = Told };
            return PowerSettingRegisterNotification(ref screen, 2, ref ask, out _) == 0;   // DEVICE_NOTIFY_CALLBACK
        }

        private static uint OnPower(IntPtr context, uint what, IntPtr setting)
        {
            if (what == 0x8013 && setting != IntPtr.Zero) _screenIsOff = IsOff(Marshal.ReadInt32(setting, 20));   // PBT_POWERSETTINGCHANGE
            return 0;
        }

        private delegate uint PowerCallback(IntPtr context, uint what, IntPtr setting);

        [StructLayout(LayoutKind.Sequential)]
        private struct PowerAsk { public PowerCallback Callback; public IntPtr Context; }

        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, uint which);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern int GetWindowRgnBox(IntPtr window, out DesktopNative.Rect box);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out DesktopNative.Rect value, int size);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll")] private static extern bool WTSQuerySessionInformationW(IntPtr server, int session, int what, out IntPtr answer, out int size);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("wtsapi32.dll")] private static extern void WTSFreeMemory(IntPtr memory);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("powrprof.dll")] private static extern uint PowerSettingRegisterNotification(ref Guid setting, uint flags, ref PowerAsk ask, out IntPtr handle);
    }
}
