using System;
using System.Windows.Interop;

namespace KillerShell.Desktop
{
    /// <summary>Windows' shortcuts for the whole PC, and where it is written down whether one was given.</summary>
    internal interface IHotKeys
    {
        /// <summary>Win+Alt and a key. Windows gives it to whoever asks first, and to nobody twice.</summary>
        bool Take(int id, char key);
        void Give(int id);
        string? Read(string setting);
        void Save(string setting, string value);
    }

    /// <summary>One of the taskbar's own shortcuts. Another program can already have it. Settings only names it when it works.</summary>
    /// <param name="id">What Windows calls it by. The next number is for a try.</param>
    /// <param name="setting">"0" when the running taskbar was refused the shortcut.</param>
    internal sealed class BarShortcut(char key, int id, string setting, IHotKeys keys)
    {
        /// <summary>Win+Alt+X, which moves the keyboard to the taskbar. Win+T is Windows' own taskbar, and Windows takes
        /// Win+Alt+T and Win+Alt+W too. An S looks like a 5 in the interface font.</summary>
        internal static BarShortcut Taskbar { get; } = new('X', 1, "TaskbarShortcut", new WindowsHotKeys());

        /// <summary>Win+Alt+V, which opens the clipboard history.</summary>
        internal static BarShortcut Clipboard { get; } = new('V', 3, "ClipboardShortcut", new WindowsHotKeys());

        private bool _held;

        internal string Setting => setting;

        /// <summary>Takes the shortcut for this process unless it has it, and writes down whether Windows gave it.</summary>
        internal void Claim()
        {
            if (_held) return;
            _held = keys.Take(id, key);
            Say(_held);
        }

        internal void Release()
        {
            if (!_held) return;
            _held = false;
            keys.Give(id);
        }

        internal bool IsPressed(in MSG message) => message.message == 0x312 && message.wParam == new IntPtr(id);

        /// <summary>Whether the shortcut works now, or would once the taskbar takes it.</summary>
        internal bool Works(bool held)
        {
            if (held) return keys.Read(setting) != "0";
            if (!keys.Take(id + 1, key)) return false;
            keys.Give(id + 1);
            return true;
        }

        /// <summary>Tries it for a taskbar that is about to start, until that says for itself.</summary>
        internal void Foretell() => Say(Works(held: false));

        // Only when it changed: the taskbar hears of every setting that is written.
        private void Say(bool works)
        {
            string value = works ? "1" : "0";
            if (keys.Read(setting) != value) keys.Save(setting, value);
        }

        private sealed class WindowsHotKeys : IHotKeys
        {
            private const int AltWindowsOnce = 0x4009;

            public bool Take(int id, char key) => DesktopNative.RegisterHotKey(IntPtr.Zero, id, AltWindowsOnce, key);
            public void Give(int id) => DesktopNative.UnregisterHotKey(IntPtr.Zero, id);
            public string? Read(string setting) => App.GetSetting(setting);
            public void Save(string setting, string value) => App.SetSetting(setting, value);
        }
    }
}
