using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Acts on a sign-out only once it is really happening. WPF shuts the application down as soon as
    /// Windows asks whether it may sign out, and another program can still answer no, so the question
    /// is answered here, ahead of WPF, and only the word that the session is ending is acted on.
    /// </summary>
    internal static class SignOut
    {
        private const int QueryEndSession = 0x11, EndSession = 0x16;

        /// <summary>Call from the application's own thread, before it runs or while it does.</summary>
        internal static void Watch(Application app, Action leave)
        {
            // WPF makes the window that hears this when it starts running, at a higher priority than this.
            if (!Hook(app, leave)) app.Dispatcher.BeginInvoke(DispatcherPriority.Normal, new Action(() => Hook(app, leave)));
        }

        private static bool Hook(Application app, Action leave)
        {
            object? parking = typeof(Application).GetField("_parkingHwnd", BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(app);
            if (parking?.GetType().GetProperty("Handle")?.GetValue(parking) is not IntPtr window || window == IntPtr.Zero) return false;

            SubclassProc proc = null!;
            proc = (hwnd, message, w, l, id, data) =>
            {
                if (message == QueryEndSession) return (IntPtr)1;   // yes, and WPF never hears the question
                if (message == EndSession && w != IntPtr.Zero) leave();
                return DefSubclassProc(hwnd, message, w, l);
            };
            Held = proc;
            return SetWindowSubclass(window, proc, (IntPtr)1, IntPtr.Zero);
        }

        private static SubclassProc? Held;   // Windows calls it for as long as the window lasts

        private delegate IntPtr SubclassProc(IntPtr window, int message, IntPtr w, IntPtr l, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern bool SetWindowSubclass(IntPtr window, SubclassProc proc, IntPtr id, IntPtr data);

        [DllImport("comctl32.dll")]
        private static extern IntPtr DefSubclassProc(IntPtr window, int message, IntPtr w, IntPtr l);
    }
}
