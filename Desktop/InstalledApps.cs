using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Every app Windows has in its own Start menu, Store apps included, from the folder Windows keeps of them.
    /// Reading it takes a good part of a second, so it happens on a thread of its own and the last list stays up meanwhile.
    /// </summary>
    internal sealed class InstalledApps
    {
        private int _reading;

        internal InstalledApps() { }

        /// <summary>A fixed list, for tests.</summary>
        internal InstalledApps(IReadOnlyList<InstalledApp> apps)
        {
            Now = apps;
            _reading = 1;
        }

        internal IReadOnlyList<InstalledApp> Now { get; private set; } = [];

        /// <summary>The list is a different one now. Called on the reading thread.</summary>
        internal event Action? Changed;

        /// <summary>Reads the list again, unless that is already going on.</summary>
        internal void Refresh()
        {
            if (Interlocked.Exchange(ref _reading, 1) == 1) return;
            var thread = new Thread(() =>
            {
                var apps = Read();
                bool changed = apps.Count > 0 && !apps.SequenceEqual(Now);
                if (changed) Now = apps;
                Interlocked.Exchange(ref _reading, 0);
                if (changed) Changed?.Invoke();
            }) { IsBackground = true, Name = "Installed apps" };
            thread.SetApartmentState(ApartmentState.STA);   // the shell's folders expect one
            thread.Start();
        }

        private static IReadOnlyList<InstalledApp> Read()
        {
            var apps = new List<InstalledApp>();
            Guid itemId = typeof(IShellItem2).GUID, listId = typeof(IEnumShellItems).GUID, enumItems = new("94F60519-2850-4924-AA5A-D15E84868039");
            if (SHCreateItemFromParsingName("shell:AppsFolder", IntPtr.Zero, ref itemId, out var folder) != 0) return apps;
            try
            {
                if (folder.BindToHandler(IntPtr.Zero, ref enumItems, ref listId, out object? found) != 0 || found is not IEnumShellItems items) return apps;
                try
                {
                    while (items.Next(1, out var item, out _) == 0 && item != null)
                        try
                        {
                            if (item.GetDisplayName(0, out string name) != 0 || item.GetDisplayName(unchecked((int)0x80018001), out string id) != 0 || name.Length == 0 || id.Length == 0) continue;
                            var target = new PropertyKey { FormatId = new Guid("B9B4B3FC-2B51-4A42-B5D8-324146AFCF25"), PropertyId = 2 };   // PKEY_Link_TargetParsingPath
                            apps.Add(new InstalledApp(id, name, item.GetString(ref target, out string path) == 0 ? path ?? "" : ""));
                        }
                        finally { Marshal.ReleaseComObject(item); }
                }
                finally { Marshal.ReleaseComObject(items); }
            }
            catch (COMException) { /* Explorer is restarting; the next opening reads it */ }
            finally { Marshal.ReleaseComObject(folder); }
            return apps;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct PropertyKey
        {
            internal Guid FormatId;
            internal uint PropertyId;
        }

        [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumShellItems
        {
            [PreserveSig] int Next(int count, out IShellItem2? item, out int fetched);
        }

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IShellItem2
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
            [PreserveSig] int GetParent();
            [PreserveSig] int GetDisplayName(int kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetAttributes();
            [PreserveSig] int Compare();
            [PreserveSig] int GetPropertyStore();
            [PreserveSig] int GetPropertyStoreWithCreateObject();
            [PreserveSig] int GetPropertyStoreForKeys();
            [PreserveSig] int GetPropertyDescriptionList();
            [PreserveSig] int Update();
            [PreserveSig] int GetProperty();
            [PreserveSig] int GetClassId();
            [PreserveSig] int GetFileTime();
            [PreserveSig] int GetInt32();
            [PreserveSig] int GetString(ref PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem2 item);
    }
}
