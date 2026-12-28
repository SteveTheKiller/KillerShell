using System;
using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace KillerShell.Services
{
    /// <summary>
    /// Watches the first drawing. WPF loads the graphics driver for it, also when it will draw without the graphics card,
    /// and waits for as long as the driver takes. A driver that hangs there would leave a process with no window that
    /// keeps a processor core busy until somebody ends it. Such a start is ended, and one that opens a window is started
    /// once more, without the graphics card.
    /// </summary>
    /// <remarks>
    /// A driver that hangs while it loads keeps Windows' loader lock. From then on this process can't start a thread, load
    /// a library or end in the usual way. So both threads run, and all they call is looked up, before the drawing starts.
    /// </remarks>
    internal static class DrawingGuard
    {
        /// <summary>Set for a start that follows one that couldn't draw.</summary>
        internal const string Variable = "KILLERSHELL_DRAWING_AGAIN";

        private const int FirstLimit = 10_000;
        private const int SecondLimit = 60_000;   // nothing comes after it, so a slow PC gets its time
        private const int Grace = 5_000;

        /// <summary>This process follows one that couldn't draw, so it leaves the graphics card alone. The programs that
        /// it starts don't get to know.</summary>
        internal static bool Again { get; } = TakeVariable();

        private static bool TakeVariable()
        {
            bool set = Environment.GetEnvironmentVariable(Variable) == "1";
            if (set) Environment.SetEnvironmentVariable(Variable, null);
            return set;
        }

        /// <summary>Everything but the jobs that end by themselves. Whoever started one of those waits for its answer.</summary>
        internal static bool StartsAgain(string[] args)
            => args.Length == 0 || !(args[0].StartsWith("/", StringComparison.Ordinal)
                || args[0] == ProcessRestart.ElevatedArgument
                || UpdateHelper.Is(args)
                || string.Equals(args[0], "--recycle", StringComparison.OrdinalIgnoreCase)
                || string.Equals(args[0], "--elevated-save", StringComparison.OrdinalIgnoreCase));

        /// <summary>The keeper ends a taskbar that hangs and starts another one (Desktop/Keeper.cs). True when that one
        /// should leave the graphics card alone.</summary>
        internal static bool BarGoesWithout(bool oneBefore, bool drew, bool memoryIsTight) => oneBefore && !drew && !memoryIsTight;

        /// <summary>The first drawing of a start with these arguments.</summary>
        internal static void Run(Action draw, string[] args)
        {
            if (Again) App.WriteCrashLog("drawing", new TimeoutException("The graphics driver didn't answer within "
                + FirstLimit / 1000 + " seconds, so KillerShell was started again and draws without the graphics card."));
            string? program = null;
            if (!Again && StartsAgain(args))
                using (var me = Process.GetCurrentProcess()) program = me.MainModule!.FileName;
            Run(draw, Again ? SecondLimit : FirstLimit, program, Marshal.PtrToStringUni(GetCommandLineW()) ?? "", endCode: 1);
        }

        /// <summary>Draws one dot, for a process without a window that nobody would end. Its real work has no time limit.</summary>
        internal static void TryOut()
            => Run(() => _ = new WriteableBitmap(1, 1, 96, 96, PixelFormats.Bgra32, null), SecondLimit, null, "", endCode: 1);

        /// <param name="program">What to start when the drawing takes too long, or null to only end.</param>
        internal static void Run(Action draw, int milliseconds, string? program, string command, int endCode)
        {
            foreach (var method in typeof(DrawingGuard).GetMethods(BindingFlags.Static | BindingFlags.NonPublic))
                if (method.IsDefined(typeof(DllImportAttribute), false)) Marshal.Prelink(method);
            var line = new StringBuilder(command, command.Length + 1);   // Windows may write into it
            var startup = new StartupInfo { Size = Marshal.SizeOf<StartupInfo>() };
            IntPtr self = GetCurrentProcess();
            int state = 0;   // 1: it has drawn. 2: it took too long.

            using var done = new ManualResetEvent(false);
            using var ready = new CountdownEvent(2);
            Thread Watch(int limit, Action late)
            {
                var thread = new Thread(() =>
                {
                    ready.Signal();
                    if (!done.WaitOne(limit)) late();
                }) { IsBackground = true, Name = "First drawing" };
                thread.Start();
                return thread;
            }

            var first = Watch(milliseconds, () =>
            {
                if (Interlocked.CompareExchange(ref state, 2, 0) != 0) return;
                if (program != null)
                {
                    SetEnvironmentVariableW(Variable, "1");
                    CreateProcessW(program, line, IntPtr.Zero, IntPtr.Zero, false, NoConsoleWindow, IntPtr.Zero, null, ref startup, out _);
                }
                TerminateProcess(self, endCode);
            });
            // Starting a program can wait for the loader lock too. This process ends either way.
            var second = Watch(milliseconds + Grace, () => { if (Volatile.Read(ref state) == 2) TerminateProcess(self, endCode); });
            ready.Wait();

            try { draw(); }
            finally
            {
                bool inTime = Interlocked.CompareExchange(ref state, 1, 0) == 0;
                if (!inTime) Thread.Sleep(Timeout.Infinite);   // the next one is already on its way, and this one is ending
                done.Set();
                first.Join();
                second.Join();
            }
        }

        private const uint NoConsoleWindow = 0x08000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct StartupInfo
        {
            public int Size;
            public IntPtr Reserved, Desktop, Title;
            public int X, Y, Width, Height, CharsWide, CharsHigh, Fill, Flags;
            public short Show, ReservedSize;
            public IntPtr ReservedData, Input, Output, Error;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct ProcessInfo { public IntPtr Process, Thread; public int ProcessId, ThreadId; }

        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentProcess();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern IntPtr GetCommandLineW();
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool SetEnvironmentVariableW(string name, string value);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll")] private static extern bool TerminateProcess(IntPtr process, int code);
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool CreateProcessW(string program, StringBuilder command, IntPtr processAccess, IntPtr threadAccess, bool inherit,
            uint flags, IntPtr environment, string? folder, ref StartupInfo startup, out ProcessInfo process);
    }
}
