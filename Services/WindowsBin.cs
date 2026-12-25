using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace KillerShell.Services
{
    /// <summary>
    /// Windows' own Recycle Bin, for BinState.cs. The shell sends a message when something in it changes. What changed isn't
    /// read, because every message only asks for a fresh look, so a missed or repeated one does no harm.
    /// </summary>
    internal sealed class WindowsBin : IBinNews
    {
        private static readonly uint News = RegisterWindowMessage("KillerShell_RecycleBinNews"), TaskbarCreated = RegisterWindowMessage("TaskbarCreated");

        private readonly HwndSource _listener;
        private uint _registration;

        /// <summary>Has the bin's pictures follow Windows until the program ends.</summary>
        internal static void Follow(Application app)
        {
            BinState.Follow(() => new WindowsBin());
            app.Exit += (_, _) => BinState.Stop();
        }

        internal WindowsBin()
        {
            // Never shown. Only a top-level window hears that Explorer started again, so it can't be message-only.
            _listener = new HwndSource(new HwndSourceParameters("KillerShell Recycle Bin") { WindowStyle = 0, ExtendedWindowStyle = 0x80, Width = 0, Height = 0 });
            _listener.AddHook(Hook);
            // Explorer sends both, and a program that runs as administrator hears nothing from it unless it says so.
            foreach (uint message in new[] { News, TaskbarCreated }) ChangeWindowMessageFilterEx(_listener.Handle, message, 1, IntPtr.Zero);
            Register();
        }

        public event Action? Heard;

        /// <summary>Whether Windows has agreed to send the news.</summary>
        internal bool IsRegistered => _registration != 0;

        public bool? IsFull()
        {
            var info = new BinInfo { Size = Marshal.SizeOf<BinInfo>() };
            return SHQueryRecycleBin(null, ref info) == 0 ? info.Items > 0 : null;
        }

        public void Dispose()
        {
            Unregister();
            _listener.Dispose();
        }

        private void Register()
        {
            Guid bin = new("B7534046-3ECB-4C18-BE4E-64CD4CB7D6AC");
            if (SHGetKnownFolderIDList(ref bin, 0, IntPtr.Zero, out IntPtr place) != 0) return;
            var entry = new Entry { Place = place };
            _registration = SHChangeNotifyRegister(_listener.Handle, FromFiles | FromShell | NewDelivery, ItemsAndPictures, News, 1, ref entry);
            Marshal.FreeCoTaskMem(place);
        }

        private void Unregister()
        {
            if (_registration != 0) SHChangeNotifyDeregister(_registration);
            _registration = 0;
        }

        private IntPtr Hook(IntPtr window, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == (int)TaskbarCreated)   // Explorer started again and has forgotten who listens
            {
                Unregister();
                Register();
                Heard?.Invoke();
            }
            else if (message == (int)News)
            {
                // The message holds memory until it has been unlocked, also when nobody reads it.
                IntPtr held = SHChangeNotification_Lock(wParam, (uint)lParam.ToInt64(), IntPtr.Zero, IntPtr.Zero);
                if (held != IntPtr.Zero) SHChangeNotification_Unlock(held);
                Heard?.Invoke();
                handled = true;
            }
            return IntPtr.Zero;
        }

        private const int FromFiles = 0x1, FromShell = 0x2, NewDelivery = 0x8000;

        // Items and folders that come, go or change, and a picture that Windows has changed, which is how it announces the
        // bin's own. Never the free space on a drive: that changes all the time.
        // Windows 11 announces a file that went into the bin only with an extended event, 0x4000000.
        private const int ItemsAndPictures = 0x2381F | 0x8000 | 0x4000000;

        [StructLayout(LayoutKind.Sequential)]
        private struct Entry { internal IntPtr Place; internal int Recursive; }

        [StructLayout(LayoutKind.Sequential)]
        private struct BinInfo { internal int Size; internal long Bytes, Items; }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHQueryRecycleBin(string? root, ref BinInfo info);

        [DllImport("shell32.dll")]
        private static extern int SHGetKnownFolderIDList(ref Guid folder, uint flags, IntPtr token, out IntPtr place);

        [DllImport("shell32.dll")]
        private static extern uint SHChangeNotifyRegister(IntPtr window, int sources, int events, uint message, int count, ref Entry entry);

        [DllImport("shell32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHChangeNotifyDeregister(uint registration);

        [DllImport("shell32.dll")]
        private static extern IntPtr SHChangeNotification_Lock(IntPtr change, uint process, IntPtr places, IntPtr what);

        [DllImport("shell32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool SHChangeNotification_Unlock(IntPtr held);

        [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "RegisterWindowMessageW")]
        private static extern uint RegisterWindowMessage(string name);

        [DllImport("user32.dll")]
        [return: MarshalAs(UnmanagedType.Bool)]
        private static extern bool ChangeWindowMessageFilterEx(IntPtr window, uint message, uint action, IntPtr filter);
    }
}
