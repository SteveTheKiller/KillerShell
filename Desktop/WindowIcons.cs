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

        private readonly BlockingCollection<(Func<ImageSource?> Look, Action<ImageSource?> Found)> _wanted = [];

        internal WindowIcons()
        {
            var thread = new Thread(() =>
            {
                // One window's broken icon must not end the thread, or the process with it: the
                // button keeps its placeholder and the next window still gets asked.
                foreach (var (look, found) in _wanted.GetConsumingEnumerable())
                {
                    ImageSource? icon = null;
                    try { icon = look(); }
                    catch (Exception) { }
                    try { found(icon); }
                    catch (Exception) { }
                }
            }) { IsBackground = true, Name = "Taskbar icons" };
            thread.SetApartmentState(ApartmentState.STA);   // the shell's icon lookup expects one
            thread.Start();
        }

        /// <summary>A window's icon, or with no window its program's. <paramref name="found"/> is called on the icon thread.</summary>
        internal void Ask(IntPtr window, TaskApp app, int pixels, Action<ImageSource?> found)
            => _wanted.Add((() => window == IntPtr.Zero || IsStoreFrame(window) && app.Known ? OfApp(app, pixels) : Find(window, pixels), found));

        /// <summary>A file's icon, or a small picture of it for a photo, as the file list has it.</summary>
        internal void AskFile(string file, int pixels, Action<ImageSource?> found) => _wanted.Add((() => IconCache.For(file, pixels), found));

        public void Dispose() => _wanted.CompleteAdding();

        /// <summary>A Store app's window belongs to Windows, and so does the icon it answers with.</summary>
        private static bool IsStoreFrame(IntPtr window)
        {
            var text = new StringBuilder(64);
            return GetClassName(window, text, text.Capacity) > 0 && text.ToString() == "ApplicationFrameWindow";
        }

        /// <summary>The icon the Start menu has for the program, or the one in its file.</summary>
        private static ImageSource? OfApp(TaskApp app, int pixels)
            => BarConnections.NumberIn(app.Id) != null && app.Path == RemoteConnections.Program(RemoteKind.Ssh) ? IconCache.Art("term_icon", pixels)   // which its tab has too
                : OfId(app.Id, pixels) ?? IconCache.ForProgram(app.Path, Math.Max(pixels, 32));

        /// <summary>The icon the Start menu has for an app ID, which is the only one a Store app may have.</summary>
        internal static ImageSource? OfId(string id, int pixels)
        {
            Guid iid = typeof(IShellItemImageFactory).GUID;
            if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + id,IntPtr.Zero, ref iid, out var item) == 0)
                try
                {
                    if (item.GetImage(new ImageSize { Width = pixels, Height = pixels }, 4, out IntPtr bitmap) == 0)   // an icon, never a thumbnail
                        try
                        {
                            var image = Imaging.CreateBitmapSourceFromHBitmap(bitmap, IntPtr.Zero, Int32Rect.Empty, BitmapSizeOptions.FromEmptyOptions());
                            image.Freeze();
                            return image;
                        }
                        finally { DeleteObject(bitmap); }
                }
                finally { Marshal.ReleaseComObject(item); }
            return null;
        }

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
        [StructLayout(LayoutKind.Sequential)]
        private struct ImageSize { internal int Width, Height; }

        [ComImport, Guid("BCC18B79-BA16-442F-80C4-8A59C30C463B"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItemImageFactory
        {
            [PreserveSig] int GetImage(ImageSize size, int flags, out IntPtr bitmap);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItemImageFactory item);
        [DllImport("gdi32.dll")] private static extern bool DeleteObject(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", EntryPoint = "GetClassLongPtrW")] private static extern IntPtr GetClassLongPtr(IntPtr window, int index);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    }
}
