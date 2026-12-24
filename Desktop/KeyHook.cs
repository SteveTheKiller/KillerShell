using System;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Hears the keyboard before Windows does, for the shortcuts Explorer won't give up otherwise. It only listens
    /// while one of them is turned on, on a thread that does nothing else, because all typing waits for its answer.
    /// Windows drops it when this process ends, so a crashed bar can't take the keys with it. Windows keeps it from
    /// hearing keys typed into an administrator's window.
    /// </summary>
    internal sealed class KeyHook
    {
        private const int Keyboard = 13, KeyDown = 0x100, SystemKeyDown = 0x104;

        private readonly WinKeys _keys = new(key => GetAsyncKeyState(key) < 0);
        private readonly SwitchKeys _switch = new(key => GetAsyncKeyState(key) < 0);
        private readonly Action<KeyAnswer> _pressed;
        private readonly Callback _callback;   // kept, or it is collected while Windows still calls it
        private Dispatcher? _thread;

        /// <param name="pressed">Called on the listening thread, and has to come straight back.</param>
        internal KeyHook(Action<KeyAnswer> pressed)
        {
            _pressed = pressed;
            _callback = Hear;
        }

        internal void Listen(bool menu, bool run, bool apps, bool clipboard, bool altTab, bool winTab)
        {
            _keys.Menu = menu;
            _keys.Run = run;
            _keys.Apps = apps;
            _keys.Clipboard = clipboard;
            _switch.AltTab = altTab;
            _switch.WinTab = winTab;
            if (menu || run || apps || clipboard || altTab || winTab) Start();
            else Stop();
        }

        /// <summary>Either Alt is held right now.</summary>
        internal static bool AltIsDown => GetAsyncKeyState(0x12) < 0;

        private void Start()
        {
            if (_thread != null) return;
            using var ready = new ManualResetEventSlim();
            var thread = new Thread(() =>
            {
                _thread = Dispatcher.CurrentDispatcher;
                ready.Set();
                IntPtr hook = SetWindowsHookEx(Keyboard, _callback, GetModuleHandle(null), 0);
                Dispatcher.Run();
                if (hook != IntPtr.Zero) UnhookWindowsHookEx(hook);
            }) { IsBackground = true, Priority = ThreadPriority.Highest, Name = "Windows key" };
            thread.Start();
            ready.Wait();
        }

        private void Stop()
        {
            _thread?.BeginInvokeShutdown(DispatcherPriority.Send);
            _thread = null;
        }

        private IntPtr Hear(int code, IntPtr message, ref KeyMove move)
        {
            if (code < 0 || move.Extra == DesktopNative.OwnKeys) return CallNextHookEx(IntPtr.Zero, code, message, ref move);
            bool press = message.ToInt32() is KeyDown or SystemKeyDown;
            var answer = press ? _keys.Press(move.Key) : _keys.Release(move.Key);
            if (answer == KeyAnswer.Pass) answer = press ? _switch.Press(move.Key) : _switch.Release(move.Key);
            if (answer == KeyAnswer.LetGo) _pressed(answer);
            if (answer is KeyAnswer.Pass or KeyAnswer.LetGo) return CallNextHookEx(IntPtr.Zero, code, message, ref move);

            // Windows opens Start for a Windows key that had no other key in between, and a program its menu bar for such
            // an Alt, so they get one that means nothing.
            if (answer == KeyAnswer.Menu) DesktopNative.ReleaseWindowsKeyQuietly((ushort)move.Key);
            else if (answer is KeyAnswer.Run or KeyAnswer.Files or KeyAnswer.Terminal or KeyAnswer.Clipboard or KeyAnswer.Tasks or KeyAnswer.Next or KeyAnswer.Back) DesktopNative.PressNothing();
            if (answer != KeyAnswer.Swallow) _pressed(answer);
            return new IntPtr(1);
        }

        private delegate IntPtr Callback(int code, IntPtr message, ref KeyMove move);

        [StructLayout(LayoutKind.Sequential)]
        private struct KeyMove
        {
            internal int Key, Scan, Flags, Time;
            internal IntPtr Extra;
        }

        [DllImport("user32.dll", SetLastError = true)] private static extern IntPtr SetWindowsHookEx(int kind, Callback callback, IntPtr module, int thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, ref KeyMove move);
        [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int key);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string? name);
    }
}
