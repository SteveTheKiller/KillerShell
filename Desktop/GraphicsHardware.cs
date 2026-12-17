using System;
using System.Runtime.InteropServices;

namespace KillerShell.Desktop
{
    /// <summary>
    /// Whether this PC has a graphics adapter Windows can draw with. Without one (a virtual machine with a
    /// display-only adapter, or the Basic Display driver) Windows renders on its Basic Render Driver and gives
    /// no window rounded corners or a shadow, so KillerShell's own windows have to draw theirs.
    /// </summary>
    internal static class GraphicsHardware
    {
        internal static bool Present { get; } = Find();

        /// <summary>Windows' software renderer, which DirectX lists like an adapter.</summary>
        internal static bool IsBasicRender(uint vendor, uint device, uint flags)
            => (flags & SoftwareFlag) != 0 || (vendor == 0x1414 && device == 0x8C);

        private const uint SoftwareFlag = 2;

        private static bool Find()
        {
            try
            {
                if (CreateDXGIFactory1(typeof(IDXGIFactory1).GUID, out var made) != 0) return true;
                var factory = (IDXGIFactory1)made;
                try
                {
                    for (uint i = 0; factory.EnumAdapters1(i, out var adapter) == 0; i++)
                    {
                        try
                        {
                            if (adapter.GetDesc1(out var desc) == 0 && !IsBasicRender(desc.VendorId, desc.DeviceId, desc.Flags)) return true;
                        }
                        finally { Marshal.ReleaseComObject(adapter); }
                    }
                    return false;
                }
                finally { Marshal.ReleaseComObject(factory); }
            }
            catch { return true; }   // can't tell: leave it to Windows, as before
        }

        [DllImport("dxgi.dll")]
        private static extern int CreateDXGIFactory1([In] in Guid riid, [MarshalAs(UnmanagedType.Interface)] out object factory);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct AdapterDesc1
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)] public string Description;
            public uint VendorId, DeviceId, SubSysId, Revision;
            public UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            public uint LuidLow; public int LuidHigh;
            public uint Flags;
        }

        [ComImport, Guid("770aae78-f26f-4dba-a829-253c83d1b387"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIFactory1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();   // IDXGIObject
            void EnumAdapters(); void MakeWindowAssociation(); void GetWindowAssociation(); void CreateSwapChain(); void CreateSoftwareAdapter();   // IDXGIFactory
            [PreserveSig] int EnumAdapters1(uint index, out IDXGIAdapter1 adapter);
        }

        [ComImport, Guid("29038f61-3839-4626-91fd-086879011a05"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        private interface IDXGIAdapter1
        {
            void SetPrivateData(); void SetPrivateDataInterface(); void GetPrivateData(); void GetParent();   // IDXGIObject
            void EnumOutputs(); void GetDesc(); void CheckInterfaceSupport();   // IDXGIAdapter
            [PreserveSig] int GetDesc1(out AdapterDesc1 desc);
        }
    }
}
