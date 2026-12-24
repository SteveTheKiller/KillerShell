using System;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;

namespace KillerShell.Desktop
{
    /// <summary>Pastes into another program's window as its user would, with Ctrl+V.</summary>
    internal static class ClipPaste
    {
        private const int Pause = 15, Turns = 130;   // two seconds
        private static readonly int[] Held = [0x0D, 0x10, 0x11, 0x12, 0x5B, 0x5C];   // Enter, Shift, Ctrl, Alt and both Windows keys

        /// <summary>Waits until the window is in front again and the keys that chose the entry are up, because Shift or the Windows
        /// key would make another shortcut of it. False when that didn't happen, and then the entry is only on the clipboard.</summary>
        internal static Task<bool> Into(IntPtr window)
        {
            int program = DesktopNative.ProcessOf(window);
            // The same program is enough: a window with a question open puts that in front.
            return Into(() => Held.Any(key => (GetAsyncKeyState(key) & 0x8000) != 0), () => program != 0 && DesktopNative.ProcessOf(DesktopNative.GetForegroundWindow()) == program,
                DesktopNative.PressPaste, () => Task.Delay(Pause));
        }

        internal static async Task<bool> Into(Func<bool> keysAreDown, Func<bool> isInFront, Action press, Func<Task> wait)
        {
            for (int turn = 0; turn < Turns; turn++)
            {
                if (!keysAreDown() && isInFront())
                {
                    press();
                    return true;
                }
                await wait();
            }
            return false;
        }

        /// <summary>Whether Windows keeps this program's keys from a window, as it does from an administrator's. A window it won't
        /// say anything about belongs to another account, and gets none either.</summary>
        internal static bool IsOutOfReach(IntPtr window)
        {
            int id = DesktopNative.ProcessOf(window);
            if (id == 0) return false;
            using var own = Process.GetCurrentProcess();
            IntPtr process = OpenProcess(0x1000, false, id);   // limited information
            if (process == IntPtr.Zero) return true;
            try { return LevelOf(process) is not { } level || level > (LevelOf(own.Handle) ?? 0); }
            finally { CloseHandle(process); }
        }

        /// <summary>How far Windows trusts a process: 0x2000 for a usual program, 0x3000 for an administrator's. Null when it won't say.</summary>
        private static int? LevelOf(IntPtr process)
        {
            if (!OpenProcessToken(process, 8, out IntPtr token)) return null;   // query only
            IntPtr label = Marshal.AllocHGlobal(256);
            try
            {
                if (!GetTokenInformation(token, 25, label, 256, out _)) return null;   // TokenIntegrityLevel
                IntPtr sid = Marshal.ReadIntPtr(label);
                return Marshal.ReadInt32(GetSidSubAuthority(sid, Marshal.ReadByte(GetSidSubAuthorityCount(sid)) - 1));
            }
            finally
            {
                Marshal.FreeHGlobal(label);
                CloseHandle(token);
            }
        }

        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(IntPtr token, int kind, IntPtr value, int length, out int returned);
        [DllImport("advapi32.dll")] private static extern IntPtr GetSidSubAuthority(IntPtr sid, int index);
        [DllImport("advapi32.dll")] private static extern IntPtr GetSidSubAuthorityCount(IntPtr sid);
    }
}
