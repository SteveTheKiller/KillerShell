using System;
using System.Collections.Concurrent;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Finds each window's icon on a thread of its own. Asking a window for its icon waits for the
    /// program to answer, so the question has a time limit and is never asked from the bar's thread.
    /// </summary>
    internal sealed class WindowIcons : IDisposable
    {
        private const int GetIcon = 0x7F, AnswerWithin = 500;

        private readonly BlockingCollection<(IntPtr Window, int Pixels, Action<ImageSource?> Found)> _wanted = [];

        internal WindowIcons()
        {
            var thread = new Thread(() =>
            {
                foreach (var (window, pixels, found) in _wanted.GetConsumingEnumerable()) found(Find(window, pixels));
            }) { IsBackground = true, Name = "Taskbar icons" };
            thread.SetApartmentState(ApartmentState.STA);   // the shell's icon lookup expects one
            thread.Start();
        }

        /// <summary><paramref name="found"/> is called on the icon thread.</summary>
        internal void Ask(IntPtr window, int pixels, Action<ImageSource?> found) => _wanted.Add((window, pixels, found));

        public void Dispose() => _wanted.CompleteAdding();

        private static ImageSource? Find(IntPtr window, int pixels)
        {
            // Small first at ordinary scaling, where the big one would be shrunk to fit.
            int[] kinds = pixels <= 16 ? [2, 0, 1] : [1, 2, 0];
            foreach (int kind in kinds)
                if (SendMessageTimeout(window, GetIcon, new IntPtr(kind), IntPtr.Zero, 2, AnswerWithin, out var icon) != IntPtr.Zero
                    && FromHandle(icon) is { } own) return own;
            int[] classIcons = pixels <= 16 ? [-34, -14] : [-14, -34];
            foreach (int which in classIcons)
                if (FromHandle(GetClassLongPtr(window, which)) is { } shared) return shared;
            return IconCache.ForProgram(ProgramOf(window), Math.Max(pixels, 32));
        }

        private static BitmapSource? FromHandle(IntPtr icon)
        {
            if (icon == IntPtr.Zero) return null;
            try
            {
                // The icon stays the window's own; this copies its pixels.
                var image = Imaging.CreateBitmapSourceFromHIcon(icon, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                image.Freeze();
                return image;
            }
            catch (Exception error) when (error is COMException or ArgumentException or System.ComponentModel.Win32Exception) { return null; }
        }

        private static string ProgramOf(IntPtr window)
        {
            GetWindowThreadProcessId(window, out int id);
            IntPtr process = OpenProcess(0x1000, false, id);   // limited information, granted even for an administrator's
            if (process == IntPtr.Zero) return "";
            try
            {
                var path = new StringBuilder(1024);
                int length = path.Capacity;
                return QueryFullProcessImageName(process, 0, path, ref length) ? path.ToString() : "";
            }
            finally { CloseHandle(process); }
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessageTimeout(IntPtr window, int message, IntPtr wParam, IntPtr lParam, int flags, int milliseconds, out IntPtr result);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    }
}
