using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KillerShell.Services
{
    /// <summary>
    /// Hears each time something is copied, and hands the clipboard over while it is held open. All of it happens on a thread
    /// of its own: some programs only make their copy when it is asked for, and the taskbar must not wait for that.
    /// </summary>
    internal sealed class WindowsClipboard : IDisposable
    {
        private const int Update = 0x31D, Registered = 0xC000;
        private const int Pause = 80, Tries = 30;

        /// <summary>The formats that are a number for Windows, among those that are memory to copy. The others of them can be handles.</summary>
        private static readonly (string Name, uint Number)[] Numbered = [(ClipFormats.Dib, 8), (ClipFormats.Text, 13), (ClipFormats.Files, 15)];

        private readonly Func<IClipboardHeld, Action?> _look;
        private readonly Thread _thread;
        private Dispatcher? _dispatcher;
        private HwndSource? _window;
        private DispatcherTimer? _soon;
        private uint _seen;
        private int _tries;

        /// <param name="look">Called on the listening thread, once for each change. What is there already isn't a change. What it returns
        /// is done after the clipboard was closed.</param>
        internal WindowsClipboard(Func<IClipboardHeld, Action?> look)
        {
            _look = look;
            using var ready = new ManualResetEventSlim();
            _thread = new Thread(() => Listen(ready)) { IsBackground = true, Name = "Clipboard history" };
            _thread.SetApartmentState(ApartmentState.STA);
            _thread.Start();
            ready.Wait();
        }

        private void Listen(ManualResetEventSlim ready)
        {
            _dispatcher = Dispatcher.CurrentDispatcher;
            // The program that copies puts one format after the other, so there is a moment to wait. The same goes for a try that
            // found another program at the clipboard.
            _soon = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(Pause) };
            _soon.Tick += (_, _) => Look();
            _seen = GetClipboardSequenceNumber();
            _window = new HwndSource(new HwndSourceParameters("KillerShell clipboard") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });   // for messages only
            _window.AddHook(Hook);
            AddClipboardFormatListener(_window.Handle);
            ready.Set();
            Dispatcher.Run();
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wide, IntPtr low, ref bool handled)
        {
            if (message == Update)
            {
                _tries = 0;
                _soon?.Start();
            }
            return IntPtr.Zero;
        }

        private void Look()
        {
            if (_window == null || _soon == null) return;
            if (GetClipboardSequenceNumber() == _seen) { _soon.Stop(); return; }   // a program that says the same copy twice
            if (!OpenClipboard(_window.Handle))
            {
                if (++_tries >= Tries) _soon.Stop();
                return;
            }
            _soon.Stop();
            try
            {
                Action? then;
                try { then = _look(new Held()); }
                finally
                {
                    // Before anyone else can copy, or that copy would be missed. It is a new number when the reading itself made the
                    // program put its copy there.
                    _seen = GetClipboardSequenceNumber();
                    CloseClipboard();
                }
                then?.Invoke();
            }
            // Nothing of a copy may end the taskbar, and nothing of it goes into the log.
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or System.Security.Cryptography.CryptographicException or ExternalException or OutOfMemoryException) { App.WriteCrashLog("clipboard history", error); }
        }

        public void Dispose()
        {
            _dispatcher?.BeginInvoke(DispatcherPriority.Send, new Action(() =>
            {
                _soon?.Stop();
                if (_window is { } window)
                {
                    _window = null;
                    RemoveClipboardFormatListener(window.Handle);
                    window.Dispose();
                }
                Dispatcher.CurrentDispatcher.BeginInvokeShutdown(DispatcherPriority.Send);
            }));
            _thread.Join(2000);   // or it is waiting for a slow program, and ends with the process
        }

        /// <summary>Puts something on the clipboard in place of what is there. False when another program doesn't let go of it.</summary>
        /// <param name="window">One of this process. Windows takes nothing from a caller without a window.</param>
        internal static bool Put(IntPtr window, IReadOnlyList<(string Format, byte[] Data)> parts)
        {
            for (int tries = 0; !OpenClipboard(window); tries++)
            {
                if (tries == 15) return false;
                Thread.Sleep(20);
            }
            try
            {
                if (!EmptyClipboard()) return false;
                foreach (var (format, data) in parts)
                    if (!Set(NumberOf(format), data)) return false;
                return true;
            }
            finally { CloseClipboard(); }
        }

        internal static uint NumberOf(string format)
        {
            foreach (var (name, number) in Numbered) if (name == format) return number;
            return RegisterClipboardFormat(format);
        }

        internal static string NameOf(uint format)
        {
            foreach (var (known, number) in Numbered) if (number == format) return known;
            var name = new StringBuilder(256);
            return format >= Registered && GetClipboardFormatName(format, name, name.Capacity) > 0 ? name.ToString() : "#" + format.ToString(System.Globalization.CultureInfo.InvariantCulture);
        }

        private static bool Set(uint format, byte[] data)
        {
            IntPtr memory = GlobalAlloc(2, new UIntPtr((uint)Math.Max(1, data.Length)));   // movable, as the clipboard wants it
            if (memory == IntPtr.Zero) return false;
            IntPtr place = GlobalLock(memory);
            if (place != IntPtr.Zero)
            {
                Marshal.Copy(data, 0, place, data.Length);
                GlobalUnlock(memory);
                if (SetClipboardData(format, memory) != IntPtr.Zero) return true;   // it is Windows' now
            }
            GlobalFree(memory);
            return false;
        }

        /// <summary>The clipboard between OpenClipboard and CloseClipboard.</summary>
        private sealed class Held : IClipboardHeld
        {
            private readonly Dictionary<string, uint> _formats = [];

            internal Held()
            {
                for (uint format = EnumClipboardFormats(0); format != 0; format = EnumClipboardFormats(format)) _formats[NameOf(format)] = format;
                Owner = ProgramOf(GetClipboardOwner());
            }

            public string Owner { get; }
            public IReadOnlyList<string> Formats => [.. _formats.Keys];

            public byte[]? Read(string format, long most)
            {
                if (!_formats.TryGetValue(format, out uint number) || number < Registered && Array.TrueForAll(Numbered, one => one.Number != number)) return null;
                IntPtr memory = GetClipboardData(number);
                if (memory == IntPtr.Zero) return null;
                ulong size = GlobalSize(memory).ToUInt64();
                if (size > (ulong)Math.Min(most, int.MaxValue)) return null;
                IntPtr place = GlobalLock(memory);
                if (place == IntPtr.Zero) return null;
                try
                {
                    byte[] data = new byte[(int)size];
                    Marshal.Copy(place, data, 0, data.Length);
                    return data;
                }
                finally { GlobalUnlock(memory); }
            }

            private static string ProgramOf(IntPtr window)
            {
                if (window == IntPtr.Zero || GetWindowThreadProcessId(window, out int id) == 0) return "";
                IntPtr process = OpenProcess(0x1000, false, id);   // limited information, granted for an administrator's too
                if (process == IntPtr.Zero) return "";
                try
                {
                    var path = new StringBuilder(1024);
                    int length = path.Capacity;
                    return QueryFullProcessImageName(process, 0, path, ref length) ? Path.GetFileNameWithoutExtension(path.ToString()) : "";
                }
                finally { CloseHandle(process); }
            }
        }

        [DllImport("user32.dll")] private static extern bool AddClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")] private static extern bool RemoveClipboardFormatListener(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetClipboardSequenceNumber();
        [DllImport("user32.dll")] private static extern bool OpenClipboard(IntPtr window);
        [DllImport("user32.dll")] private static extern bool CloseClipboard();
        [DllImport("user32.dll")] private static extern bool EmptyClipboard();
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardOwner();
        [DllImport("user32.dll")] private static extern uint EnumClipboardFormats(uint after);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClipboardFormatName(uint format, StringBuilder name, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern uint RegisterClipboardFormat(string name);
        [DllImport("user32.dll")] private static extern IntPtr GetClipboardData(uint format);
        [DllImport("user32.dll")] private static extern IntPtr SetClipboardData(uint format, IntPtr memory);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalAlloc(uint how, UIntPtr size);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalFree(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr GlobalLock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern bool GlobalUnlock(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern UIntPtr GlobalSize(IntPtr memory);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern bool QueryFullProcessImageName(IntPtr process, int how, StringBuilder path, ref int length);
    }
}
