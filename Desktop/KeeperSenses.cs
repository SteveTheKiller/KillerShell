using System;
using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>Tells from outside whether another program still does something, by the thread it started with. That is the
    /// one its windows are on.</summary>
    internal sealed class ProcessLook(Process process) : IDisposable
    {
        // A thread that stands still is woken now and then all the same, for a few thousand cycles. This is under a
        // thousandth of a second.
        private const ulong Awake = 2_000_000;

        private IntPtr _thread;
        private ulong _cycles;

        /// <summary>What it did since the last call. The first one only starts the count.</summary>
        internal BarSign Take()
        {
            try
            {
                process.Refresh();
                if (process.HasExited) return BarSign.Nothing;
                ProcessThread? first = null;
                bool paging = false;
                foreach (ProcessThread thread in process.Threads)
                {
                    // Any of them: the first one may be waiting for what another is having read back.
                    paging |= thread is { ThreadState: ThreadState.Wait, WaitReason: ThreadWaitReason.PageIn };
                    if (_thread == IntPtr.Zero && (first == null || thread.StartTime < first.StartTime)) first = thread;
                }
                if (first != null) _thread = OpenThread(QueryLimited, false, first.Id);

                bool counting = _cycles != 0, awake = false;
                if (_thread != IntPtr.Zero && QueryThreadCycleTime(_thread, out ulong cycles))
                {
                    awake = counting && cycles - _cycles >= Awake;
                    _cycles = cycles;
                }
                return paging ? BarSign.Paging : awake ? BarSign.Working : BarSign.Nothing;
            }
            catch (Exception error) when (error is InvalidOperationException or Win32Exception) { return BarSign.Nothing; }   // it is ending
        }

        public void Dispose()
        {
            if (_thread != IntPtr.Zero) CloseHandle(_thread);
            _thread = IntPtr.Zero;
        }

        private const int QueryLimited = 0x0800;   // THREAD_QUERY_LIMITED_INFORMATION

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern IntPtr OpenThread(int access, bool inherit, int id);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern bool QueryThreadCycleTime(IntPtr thread, out ulong cycles);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
    }

    /// <summary>How much memory the PC has left.</summary>
    internal static class PcMemory
    {
        internal static bool IsTight() => Read(out var now) && IsTight(now.Load, (long)now.FreeToHandOut, (long)now.AllToHandOut);

        /// <summary>From nine tenths of the memory chips in use, Windows moves programs to the disk. The other two numbers
        /// are what it can still hand out and all it could, page file included.</summary>
        internal static bool IsTight(int load, long free, long all) => load >= 90 || free < all / 20;

        /// <summary>The percentage of the memory chips in use, or 0 when Windows won't say.</summary>
        internal static int Load() => Read(out var now) ? now.Load : 0;

        private static bool Read(out Status now)
        {
            now = new Status { Size = Marshal.SizeOf<Status>() };
            return GlobalMemoryStatusEx(ref now);
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Status
        {
            internal int Size, Load;
            internal ulong All, Free, AllToHandOut, FreeToHandOut, AllAddresses, FreeAddresses, Extended;
        }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", SetLastError = true)] private static extern bool GlobalMemoryStatusEx(ref Status status);
    }
}
