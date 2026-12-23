using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Finds which program each window belongs to, on a thread of its own, and remembers the answer until the
    /// window closes. Nothing here waits on the bar's thread, so a frozen program can't hold up the bar.
    /// </summary>
    internal sealed class WindowApps : IDisposable
    {
        private readonly BlockingCollection<IntPtr> _wanted = [];
        private readonly ConcurrentDictionary<IntPtr, TaskApp> _known = new();
        private readonly ConcurrentDictionary<IntPtr, bool> _asked = new();   // waiting in the queue

        /// <param name="found">Called on the finding thread when a window's program turns up.</param>
        internal WindowApps(Action found)
        {
            var thread = new Thread(() =>
            {
                foreach (var window in _wanted.GetConsumingEnumerable())
                {
                    var app = Find(window);
                    if (app.Known) _known[window] = app;
                    _asked.TryRemove(window, out _);
                    if (app.Known) found();
                }
            }) { IsBackground = true, Name = "Taskbar programs" };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
        }

        /// <summary>The window's program, or Unknown while it is being looked up.</summary>
        internal TaskApp Of(IntPtr window)
        {
            if (_known.TryGetValue(window, out var app)) return app;
            if (_asked.TryAdd(window, true)) _wanted.Add(window);
            return TaskApp.Unknown;
        }

        /// <summary>Forgets closed windows, because Windows gives their numbers to new ones. A window that had no
        /// answer is asked about again next time: a Store app's frame opens before the app inside it.</summary>
        internal void Keep(IReadOnlyList<IntPtr> open)
        {
            foreach (var gone in _known.Keys.Except(open).ToList()) _known.TryRemove(gone, out _);
        }

        public void Dispose() => _wanted.CompleteAdding();

        private static TaskApp Find(IntPtr window)
        {
            string own = IdOfWindow(window);
            IntPtr inside = ClassOf(window) == "ApplicationFrameWindow" ? FindWindowEx(window, IntPtr.Zero, "Windows.UI.Core.CoreWindow", null) : window;
            int id = 0;
            if (inside != IntPtr.Zero) GetWindowThreadProcessId(inside, out id);
            return Find(own, id);
        }

        /// <summary>The program a process belongs to, whether or not it has a window.</summary>
        internal static TaskApp OfProcess(int process) => Find("", process);

        private static TaskApp Find(string own, int id)
        {
            string process = "", path = "";
            bool escalated = false;
            IntPtr handle = id == 0 ? IntPtr.Zero : OpenProcess(0x1000, false, id);   // limited information, granted even for an administrator's
            if (handle != IntPtr.Zero)
            {
                try
                {
                    process = Read((StringBuilder text, ref int length) => GetApplicationUserModelId(handle, ref length, text) == 0);
                    path = Read((StringBuilder text, ref int length) => QueryFullProcessImageName(handle, 0, text, ref length));
                    escalated = !AllElevated.Value && IsElevated(handle);
                }
                finally { CloseHandle(handle); }
            }
            string app = TaskApp.IdFrom(own, process, path);
            return app.Length == 0 ? TaskApp.Unknown : new TaskApp(app, NameOf(own.Length > 0 ? own : process, path), path) { Escalated = escalated };
        }

        /// <summary>With User Account Control off, or on the built-in Administrator account, every program is an
        /// administrator's, the taskbar too. Being one is nothing special there.</summary>
        private static readonly Lazy<bool> AllElevated = new(() => { using var own = Process.GetCurrentProcess(); return IsElevated(own.Handle); });

        /// <summary>Windows answers for this account's programs. One of another account is refused, and counts as no.</summary>
        private static bool IsElevated(IntPtr process)
        {
            if (!OpenProcessToken(process, 8, out IntPtr token)) return false;   // query only
            try { return GetTokenInformation(token, 20, out int elevated, sizeof(int), out _) && elevated != 0; }
            finally { CloseHandle(token); }
        }

        /// <summary>The name the Start menu has for the app, or the one in its file.</summary>
        private static string NameOf(string appId, string path)
        {
            if (appId.Length > 0)
            {
                Guid iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(@"shell:AppsFolder\" + appId, IntPtr.Zero, ref iid, out var item) == 0)
                    try { if (item.GetDisplayName(0, out string name) == 0 && name.Length > 0) return name; }
                    finally { Marshal.ReleaseComObject(item); }
            }
            if (path.Length == 0) return appId;
            try
            {
                if (FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 } described) return described;
            }
            catch (IOException) { /* the program was removed while running */ }
            return Path.GetFileNameWithoutExtension(path);
        }

        private static string IdOfWindow(IntPtr window)
        {
            Guid iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return "";
            var value = new PropVariant();
            try
            {
                var key = new PropertyKey { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };
                return store.GetValue(ref key, out value) == 0 && value.Type == 31 ? Marshal.PtrToStringUni(value.Pointer) ?? "" : "";
            }
            finally
            {
                PropVariantClear(ref value);
                Marshal.ReleaseComObject(store);
            }
        }

        private static string ClassOf(IntPtr window)
        {
            var text = new StringBuilder(256);
            return GetClassName(window, text, text.Capacity) > 0 ? text.ToString() : "";
        }

        private delegate bool Reader(StringBuilder text, ref int length);

        private static string Read(Reader read)
        {
            var text = new StringBuilder(1024);
            int length = text.Capacity;
            return read(text, ref length) ? text.ToString() : "";
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            internal Guid FormatId;
            internal uint PropertyId;
        }

        [StructLayout(LayoutKind.Explicit, Size = 24)]
        private struct PropVariant
        {
            [FieldOffset(0)] internal ushort Type;
            [FieldOffset(8)] internal IntPtr Pointer;
        }

        [ComImport, Guid("886D8EEB-8CF2-4446-8D02-CDBA1DBDCF99"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IPropertyStore
        {
            [PreserveSig] int GetCount(out uint count);
            [PreserveSig] int GetAt(uint index, out PropertyKey key);
            [PreserveSig] int GetValue(ref PropertyKey key, out PropVariant value);
        }

        [ComImport, Guid("43826D1E-E718-42EE-BC55-A1E261C37BFE"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, out IntPtr result);
            [PreserveSig] int GetParent(out IShellItem parent);
            [PreserveSig] int GetDisplayName(int kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, out IPropertyStore store);
        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem item);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern int GetClassName(IntPtr window, StringBuilder text, int length);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string? title);
        [DllImport("user32.dll")] private static extern int GetWindowThreadProcessId(IntPtr window, out int process);
        [DllImport("kernel32.dll")] private static extern IntPtr OpenProcess(int access, bool inherit, int process);
        [DllImport("kernel32.dll")] private static extern bool CloseHandle(IntPtr handle);
        [DllImport("advapi32.dll")] private static extern bool OpenProcessToken(IntPtr process, int access, out IntPtr token);
        [DllImport("advapi32.dll")] private static extern bool GetTokenInformation(IntPtr token, int kind, out int value, int length, out int returned);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern int GetApplicationUserModelId(IntPtr process, ref int length, StringBuilder id);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
        private static extern bool QueryFullProcessImageName(IntPtr process, int flags, StringBuilder path, ref int length);
    }
}
