using System;
using System.Collections.Generic;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>The folders only Windows can list: the apps of the Start menu (Desktop/InstalledApps.cs), the Recycle Bin (RecycleBin.cs), and phones (PortableDevices.cs).</summary>
    internal static class ShellItems
    {
        internal const int FileSystemPath = unchecked((int)0x80058000), ParsingName = unchecked((int)0x80018001);

        /// <summary>The items of a shell folder. Each one belongs to the caller for the length of its turn. Needs an STA thread.</summary>
        internal static IEnumerable<IShellItem2> In(string folder)
        {
            if (At(folder) is not { } parent) yield break;
            try
            {
                foreach (var item in Children(parent))
                    try { yield return item; }
                    finally { Marshal.ReleaseComObject(item); }
            }
            finally { Marshal.ReleaseComObject(parent); }
        }

        /// <summary>The items of a folder already in hand. The caller releases each one.</summary>
        internal static IEnumerable<IShellItem2> Children(IShellItem2 parent)
        {
            Guid listId = typeof(IEnumShellItems).GUID, enumItems = new("94F60519-2850-4924-AA5A-D15E84868039");
            if (parent.BindToHandler(IntPtr.Zero, ref enumItems, ref listId, out object? found) != 0 || found is not IEnumShellItems items) yield break;
            try
            {
                while (items.Next(1, out var item, out _) == 0 && item != null) yield return item;
            }
            finally { Marshal.ReleaseComObject(items); }
        }

        internal static IShellItem2? At(string path)
        {
            Guid itemId = typeof(IShellItem2).GUID;
            return SHCreateItemFromParsingName(path, IntPtr.Zero, ref itemId, out var item) == 0 ? item : null;
        }

        internal static string Name(this IShellItem2 item, int kind) => item.GetDisplayName(kind, out string name) == 0 ? name ?? "" : "";

        internal static string Text(this IShellItem2 item, PropertyKey key) => item.GetString(ref key, out string value) == 0 ? value ?? "" : "";

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        private static extern int SHCreateItemFromParsingName(string path, IntPtr context, ref Guid iid, out IShellItem2 item);

        [StructLayout(LayoutKind.Sequential)]
        internal struct PropertyKey
        {
            internal Guid FormatId;
            internal uint PropertyId;

            internal PropertyKey(string format, uint id)
            {
                FormatId = new Guid(format);
                PropertyId = id;
            }
        }

        [ComImport, Guid("70629033-E363-4A28-A567-0DB78006E6D7"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IEnumShellItems
        {
            [PreserveSig] int Next(int count, out IShellItem2? item, out int fetched);
        }

        // The members called here, with the ones between them standing in for their places.
        [ComImport, Guid("7E9FB0D3-919F-4307-AB2E-9B1860310C93"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IShellItem2
        {
            [PreserveSig] int BindToHandler(IntPtr context, ref Guid handler, ref Guid iid, [MarshalAs(UnmanagedType.IUnknown)] out object? result);
            [PreserveSig] int GetParent();
            [PreserveSig] int GetDisplayName(int kind, [MarshalAs(UnmanagedType.LPWStr)] out string name);
            [PreserveSig] int GetAttributes(uint wanted, out uint found);
            [PreserveSig] int Compare();
            [PreserveSig] int GetPropertyStore();
            [PreserveSig] int GetPropertyStoreWithCreateObject();
            [PreserveSig] int GetPropertyStoreForKeys();
            [PreserveSig] int GetPropertyDescriptionList();
            [PreserveSig] int Update();
            [PreserveSig] int GetProperty();
            [PreserveSig] int GetClassId();
            [PreserveSig] int GetFileTime(ref PropertyKey key, out long time);
            [PreserveSig] int GetInt32();
            [PreserveSig] int GetString(ref PropertyKey key, [MarshalAs(UnmanagedType.LPWStr)] out string value);
            [PreserveSig] int GetUInt32();
            [PreserveSig] int GetUInt64(ref PropertyKey key, out ulong value);
        }
    }
}
