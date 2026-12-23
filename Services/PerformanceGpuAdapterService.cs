using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Threading;

namespace KillerShell.Services
{
    internal static class PerformanceGpuAdapterService
    {
        // DXGI returns adapter names and the exact locally unique IDs in GPU counters.
        // Enumeration is read-only and runs on the existing hardware discovery worker.
        // The IDs of what is no graphics card come back apart, so their counters can be left out.
        internal static (IReadOnlyDictionary<string, string> Names, IReadOnlyCollection<string> NoCardLuids)
            ReadAdapters(CancellationToken cancellationToken)
        {
            var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            var others = new List<string>();
            IntPtr factory = IntPtr.Zero;
            try
            {
                cancellationToken.ThrowIfCancellationRequested();
                var factoryId = new Guid("770aae78-f26f-4dba-a829-253c83d1b387");
                if (CreateDXGIFactory1(ref factoryId, out factory) < 0 || factory == IntPtr.Zero) return (names, others);
                var enumerate = Method<EnumAdapters1>(factory, 12);
                for (uint index = 0; index < 64; index++)
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    IntPtr adapter = IntPtr.Zero;
                    try
                    {
                        if (enumerate(factory, index, out adapter) < 0 || adapter == IntPtr.Zero) break;
                        if (Method<GetDesc1>(adapter, 10)(adapter, out AdapterDescription description) < 0) continue;
                        string luid = "0x" + unchecked((uint)description.LuidHigh).ToString("x8", CultureInfo.InvariantCulture)
                            + "_0x" + description.LuidLow.ToString("x8", CultureInfo.InvariantCulture);
                        if (!IsGraphicsCard(description.Flags, AdapterType(description.LuidLow, description.LuidHigh))) { others.Add(luid); continue; }
                        string name = (description.Description ?? string.Empty).Trim();
                        if (name.Length == 0) continue;
                        names[luid] = name;
                    }
                    finally { if (adapter != IntPtr.Zero) Marshal.Release(adapter); }
                }
            }
            catch (Exception ex) when (ex is not OperationCanceledException)
            {
                // WMI names and explicitly unassigned counter cards remain available on failure.
            }
            finally { if (factory != IntPtr.Zero) Marshal.Release(factory); }
            return (names, others);
        }

        // DXGI always lists the Microsoft Basic Render Driver, a software renderer, last.
        private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;

        /// <param name="flags">What DXGI says about the adapter.</param>
        /// <param name="type">What Windows' graphics kernel says about it, or null when it doesn't answer.</param>
        internal static bool IsGraphicsCard(uint flags, uint? type)
            => (flags & DXGI_ADAPTER_FLAG_SOFTWARE) == 0 && ((type ?? 0) & IndirectDisplayDevice) == 0;

        // A display with no card of its own: Remote Desktop's, a USB display adapter's or a virtual one. Windows gives it an
        // adapter with its own ID, and DXGI can list it under the name of the card that draws for it.
        private const uint IndirectDisplayDevice = 0x40;

        /// <summary>The adapter's D3DKMT_ADAPTERTYPE, or null when Windows doesn't say.</summary>
        internal static uint? AdapterType(uint luidLow, int luidHigh)
        {
            var open = new OpenAdapter { LuidLow = luidLow, LuidHigh = luidHigh };
            if (D3DKMTOpenAdapterFromLuid(ref open) != 0) return null;
            IntPtr value = Marshal.AllocHGlobal(sizeof(uint));
            try
            {
                const int KMTQAITYPE_ADAPTERTYPE = 15;
                Marshal.WriteInt32(value, 0);
                var query = new QueryAdapter { Handle = open.Handle, Type = KMTQAITYPE_ADAPTERTYPE, Data = value, Size = sizeof(uint) };
                return D3DKMTQueryAdapterInfo(ref query) == 0 ? unchecked((uint)Marshal.ReadInt32(value)) : null;
            }
            finally
            {
                Marshal.FreeHGlobal(value);
                D3DKMTCloseAdapter(ref open.Handle);
            }
        }

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int D3DKMTOpenAdapterFromLuid(ref OpenAdapter adapter);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int D3DKMTQueryAdapterInfo(ref QueryAdapter query);

        [DllImport("gdi32.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int D3DKMTCloseAdapter(ref uint handle);

        [StructLayout(LayoutKind.Sequential)]
        private struct OpenAdapter
        {
            internal uint LuidLow;
            internal int LuidHigh;
            internal uint Handle;
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct QueryAdapter
        {
            internal uint Handle;
            internal int Type;
            internal IntPtr Data;
            internal uint Size;
        }

        private static T Method<T>(IntPtr instance, int slot) where T : Delegate
            => Marshal.GetDelegateForFunctionPointer<T>(Marshal.ReadIntPtr(Marshal.ReadIntPtr(instance), slot * IntPtr.Size));

        [DllImport("dxgi.dll", ExactSpelling = true)]
        [DefaultDllImportSearchPaths(DllImportSearchPath.System32)]
        private static extern int CreateDXGIFactory1(ref Guid interfaceId, out IntPtr factory);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int EnumAdapters1(IntPtr factory, uint index, out IntPtr adapter);

        [UnmanagedFunctionPointer(CallingConvention.StdCall)]
        private delegate int GetDesc1(IntPtr adapter, out AdapterDescription description);

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct AdapterDescription
        {
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
            internal string Description;
            internal uint VendorId, DeviceId, SubsystemId, Revision;
            internal UIntPtr DedicatedVideoMemory, DedicatedSystemMemory, SharedSystemMemory;
            internal uint LuidLow;
            internal int LuidHigh;
            internal uint Flags;
        }
    }
}
