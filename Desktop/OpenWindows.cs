using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows.Interop;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>One window with a button. Equal when nothing a button shows has changed.</summary>
    internal sealed record OpenWindow(IntPtr Handle, string Title, IntPtr Screen, bool Flashing, TaskApp App)
    {
        /// <summary>Goes up each time Windows asks for the window's button to be drawn again. A new icon is announced
        /// by nothing else.</summary>
        internal int Redraws { get; init; }
    }

    /// <summary>What the bars need to know about other programs' windows.</summary>
    internal interface IOpenWindows : IDisposable
    {
        IReadOnlyList<OpenWindow> Windows { get; }

        /// <summary>The same windows, the last used first.</summary>
        IReadOnlyList<OpenWindow> Recent { get; }

        /// <summary>The button's window that is in front, or zero.</summary>
        IntPtr InFront { get; }
        event Action? Changed;
    }

    /// <summary>
    /// The open windows, kept up to date. Windows tells a registered shell window about windows opening,
    /// closing, flashing and changing title. Microsoft says that call may go away, so the documented
    /// window events are listened to as well; either one alone keeps the list right. Every message only
    /// asks for a fresh look, so a missed or repeated one does no harm.
    /// </summary>
    internal sealed class OpenWindows : IOpenWindows
    {
        private const int HshellFlash = 0x8006, HshellActivated = 4, HshellRudeActivated = 0x8004, HshellRedraw = 6;
        private const uint EventForeground = 3, EventMoveSizeEnd = 0xB, EventMinimizeStart = 0x16, EventMinimizeEnd = 0x17,
            EventDestroy = 0x8001, EventHide = 0x8003, EventNameChange = 0x800C, EventCloaked = 0x8017, EventUncloaked = 0x8018;

        private static readonly int ShellMessage = DesktopNative.RegisterWindowMessage("SHELLHOOK");
        private static readonly int TaskbarCreated = DesktopNative.RegisterWindowMessage("TaskbarCreated");

        private readonly HwndSource _listener;
        private readonly DispatcherTimer _soon;
        private readonly WinEventCallback _callback;   // held, or the collector takes it from under Windows
        private readonly List<IntPtr> _hooks = [];
        private readonly HashSet<IntPtr> _flashing = [];
        private readonly Dictionary<IntPtr, int> _redraws = [];
        private readonly WindowApps _apps;
        private IReadOnlyList<IntPtr> _order = [], _recent = [];

        internal OpenWindows()
        {
            // Never shown. A shell window has to be a top-level one, so it can't be message-only.
            _listener = new HwndSource(new HwndSourceParameters("KillerShell taskbar") { WindowStyle = 0, ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            _listener.AddHook(Hook);
            RegisterShellHookWindow(_listener.Handle);

            _callback = OnWindowEvent;
            foreach (var (first, last) in new[] { (EventForeground, EventForeground), (EventMoveSizeEnd, EventMoveSizeEnd),
                (EventMinimizeStart, EventMinimizeEnd), (EventDestroy, EventHide), (EventNameChange, EventNameChange), (EventCloaked, EventUncloaked) })
                _hooks.Add(SetWinEventHook(first, last, IntPtr.Zero, _callback, 0, 0, 2));   // out of context, not our own

            // A program starting up sends dozens of these. One look answers them all.
            _soon = new DispatcherTimer(DispatcherPriority.Normal) { Interval = TimeSpan.FromMilliseconds(60) };
            _soon.Tick += (_, _) => { _soon.Stop(); Look(); };
            _apps = new WindowApps(() => _soon.Dispatcher.BeginInvoke(new Action(Ask)));
            Look();
        }

        public IReadOnlyList<OpenWindow> Windows { get; private set; } = [];
        public IReadOnlyList<OpenWindow> Recent => [.. _recent.Select(handle => Windows.First(window => window.Handle == handle))];
        public IntPtr InFront { get; private set; }
        public event Action? Changed;

        public void Dispose()
        {
            _soon.Stop();
            _apps.Dispose();
            foreach (var hook in _hooks) UnhookWinEvent(hook);
            DeregisterShellHookWindow(_listener.Handle);
            _listener.Dispose();
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == TaskbarCreated) RegisterShellHookWindow(_listener.Handle);
            else if (message == ShellMessage)
            {
                int what = wParam.ToInt32();
                if (what == HshellFlash) _flashing.Add(lParam);
                if (what is HshellActivated or HshellRudeActivated) _flashing.Remove(lParam);
                if (what == HshellRedraw) _redraws[lParam] = RedrawsOf(lParam) + 1;
                Ask();
            }
            return IntPtr.Zero;
        }

        private void OnWindowEvent(IntPtr hook, uint what, IntPtr window, int part, int child, uint thread, uint time)
        {
            if (window == IntPtr.Zero || part != 0 || child != 0) return;   // a button or a caret, not a window
            if (what is EventNameChange && !_order.Contains(window)) return; // clocks and spinners rename themselves all day
            Ask();
        }

        private void Ask() { if (!_soon.IsEnabled) _soon.Start(); }

        private int RedrawsOf(IntPtr window) => _redraws.TryGetValue(window, out int count) ? count : 0;

        private void Look()
        {
            var found = new List<IntPtr>();
            var titles = new Dictionary<IntPtr, string>();
            EnumWindows((window, _) =>
            {
                var facts = Read(window);
                if (TaskWindows.GetsButton(facts)) { found.Add(window); titles[window] = facts.Title; }
                return true;
            }, IntPtr.Zero);

            _order = TaskWindows.Order(_order, found);
            _flashing.IntersectWith(_order);
            foreach (var gone in _redraws.Keys.Except(_order).ToList()) _redraws.Remove(gone);
            _apps.Keep(_order);
            IntPtr front = OwnerWithButton(GetForegroundWindow());
            _flashing.Remove(front);
            List<OpenWindow> now = [.. _order.Select(w => new OpenWindow(w, titles[w], MonitorFromWindow(w, 2), _flashing.Contains(w), _apps.Of(w)) { Redraws = RedrawsOf(w) })];
            if (front == InFront && now.SequenceEqual(Windows)) return;
            InFront = front;
            Windows = now;
            _recent = SwitchMoves.Recent(_recent.Count == 0 ? found : _recent, _order, front);   // Windows lists them front to back
            Changed?.Invoke();
        }

        /// <summary>A dialog in front counts as its program's window being in front.</summary>
        private IntPtr OwnerWithButton(IntPtr window)
        {
            for (int i = 0; i < 16 && window != IntPtr.Zero; i++)
            {
                if (_order.Contains(window)) return window;
                window = GetWindow(window, 4);
            }
            return IntPtr.Zero;
        }

        internal static bool GetsButton(IntPtr window) => TaskWindows.GetsButton(Read(window));

        /// <summary>None of these wait for the window's program, so a frozen one can't freeze the bar.
        /// For another program's window, GetWindowText reads the title Windows keeps.</summary>
        private static WindowFacts Read(IntPtr window)
        {
            if (!IsWindowVisible(window)) return new WindowFacts();
            long style = DesktopNative.ExtendedStyle(window);
            return new WindowFacts
            {
                Visible = true,
                Owned = GetWindow(window, 4) != IntPtr.Zero,
                ToolWindow = (style & 0x80) != 0,
                NeverActivates = (style & 0x8000000) != 0,
                AppWindow = (style & 0x40000) != 0,
                Cloaked = DwmGetWindowAttribute(window, 14, out int cloaked, sizeof(int)) == 0 && cloaked != 0,
                ClassName = Text(GetClassName, window),
                Title = Text(GetWindowText, window),
            };
        }

        private static string Text(Func<IntPtr, StringBuilder, int, int> read, IntPtr window)
        {
            var text = new StringBuilder(512);
            return read(window, text, text.Capacity) > 0 ? text.ToString() : "";
        }

        private delegate bool WindowCallback(IntPtr window, IntPtr parameter);
        private delegate void WinEventCallback(IntPtr hook, uint what, IntPtr window, int part, int child, uint thread, uint time);

        [DllImport("user32.dll")] private static extern bool RegisterShellHookWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool DeregisterShellHookWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr SetWinEventHook(uint first, uint last, IntPtr module, WinEventCallback callback, uint process, uint thread, uint flags);
        [DllImport("user32.dll")] private static extern bool UnhookWinEvent(IntPtr hook);
        [DllImport("user32.dll")] private static extern bool EnumWindows(WindowCallback callback, IntPtr parameter);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetWindow(IntPtr window, int relation);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, int fallback);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetWindowText(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("dwmapi.dll")] private static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out int value, int size);
    }
}
