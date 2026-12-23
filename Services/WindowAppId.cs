using System;
using System.Runtime.InteropServices;

namespace KillerShell.Services
{
    /// <summary>The app a window says it belongs to (System.AppUserModel.ID), which taskbars group and picture it by.
    /// Most windows say nothing, and then their program decides.</summary>
    internal static class WindowAppId
    {
        /// <summary>What the window says, or empty.</summary>
        internal static string Of(IntPtr window)
        {
            Guid iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return "";
            var value = new PropVariant();
            var key = AppId;
            try { return store.GetValue(ref key, out value) == 0 && value.Type == Text ? Marshal.PtrToStringUni(value.Pointer) ?? "" : ""; }
            finally
            {
                PropVariantClear(ref value);
                Marshal.ReleaseComObject(store);
            }
        }

        /// <summary>Has the window name an app, or none again. Windows wants that taken back before the window goes.</summary>
        internal static void Set(IntPtr window, string? id)
        {
            Guid iid = typeof(IPropertyStore).GUID;
            if (SHGetPropertyStoreForWindow(window, ref iid, out var store) != 0) return;
            var value = id == null ? new PropVariant() : new PropVariant { Type = Text, Pointer = Marshal.StringToCoTaskMemUni(id) };
            var key = AppId;
            try { store.SetValue(ref key, ref value); }
            finally
            {
                PropVariantClear(ref value);
                Marshal.ReleaseComObject(store);
            }
        }

        private const ushort Text = 31;   // VT_LPWSTR
        private static readonly PropertyKey AppId = new() { FormatId = new Guid("9F4C2855-9F79-4B39-A8D0-E1D42DE1D5F3"), PropertyId = 5 };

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
            [PreserveSig] int SetValue(ref PropertyKey key, ref PropVariant value);
        }

        [DllImport("shell32.dll")]
        private static extern int SHGetPropertyStoreForWindow(IntPtr window, ref Guid iid, out IPropertyStore store);
        [DllImport("ole32.dll")] private static extern int PropVariantClear(ref PropVariant value);
    }
}
