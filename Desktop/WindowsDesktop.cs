using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>Explorer's own desktop windows, and a mark that stays on one for as long as it lives.</summary>
    internal interface IDesktopWindows
    {
        IReadOnlyList<IntPtr> All { get; }
        bool IsShown(IntPtr window);
        bool IsMarked(IntPtr window);

        /// <summary>False when Windows won't have it.</summary>
        bool Mark(IntPtr window);
        void Unmark(IntPtr window);
        void Hide(IntPtr window);
        void Show(IntPtr window);
    }

    /// <summary>
    /// Takes Explorer's desktop out of view while KillerShell's is there, and puts it back. The mark on the window is the
    /// record: any KillerShell process can find it after the one that hid it has crashed, and it goes when Explorer does, whose
    /// replacement shows its desktop on its own.
    /// </summary>
    internal sealed class WindowsDesktop(IDesktopWindows windows)
    {
        internal bool IsHidden => windows.All.Any(windows.IsMarked);

        internal void Hide()
        {
            // Marked first. One that is marked and still in view does no harm, and one that is hidden without a mark is lost.
            foreach (var window in windows.All)
                if (windows.IsShown(window) && (windows.IsMarked(window) || windows.Mark(window))) windows.Hide(window);
        }

        /// <summary>True when nothing is left hidden.</summary>
        internal bool Restore()
        {
            foreach (var window in windows.All.Where(windows.IsMarked))
            {
                windows.Show(window);
                if (windows.IsShown(window)) windows.Unmark(window);
            }
            return !IsHidden;
        }

        /// <summary>The real one.</summary>
        internal static WindowsDesktop Real { get; } = new(new ExplorerWindows());

        /// <summary>Whether a window is the desktop Explorer draws, or one of the panes it draws it in.</summary>
        internal static bool Is(IntPtr window) => ExplorerWindows.Find().Contains(window);

        private sealed class ExplorerWindows : IDesktopWindows
        {
            private const string Name = "KillerShell.Hidden";
            private static readonly IntPtr AtTheBack = new(1);

            public IReadOnlyList<IntPtr> All => Find();

            /// <summary>Progman holds the icons. On some versions of Windows the picture, or the icons, are in a WorkerW beside it.</summary>
            internal static IReadOnlyList<IntPtr> Find()
            {
                IntPtr progman = FindWindowEx(IntPtr.Zero, IntPtr.Zero, "Progman", null);
                if (progman == IntPtr.Zero) return [];
                var found = new List<IntPtr> { progman };
                GetWindowThreadProcessId(progman, out int explorer);
                for (IntPtr next = IntPtr.Zero; (next = FindWindowEx(IntPtr.Zero, next, "WorkerW", null)) != IntPtr.Zero;)
                {
                    GetWindowThreadProcessId(next, out int owner);
                    if (owner == explorer) found.Add(next);
                }
                return found;
            }

            public bool IsShown(IntPtr window) => IsWindowVisible(window);
            public bool IsMarked(IntPtr window) => GetProp(window, Name) != IntPtr.Zero;
            public bool Mark(IntPtr window) => SetProp(window, Name, new IntPtr(1));
            public void Unmark(IntPtr window) => RemoveProp(window, Name);
            public void Hide(IntPtr window) => DesktopNative.SetWindowPos(window, IntPtr.Zero, 0, 0, 0, 0, 0x97);          // hide, and nothing else
            public void Show(IntPtr window) => DesktopNative.SetWindowPos(window, AtTheBack, 0, 0, 0, 0, 0x53);            // show at the back, without the focus

            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
            [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
            [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool SetProp(IntPtr window, string name, IntPtr value);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetProp(IntPtr window, string name);
            [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr RemoveProp(IntPtr window, string name);
        }
    }
}
