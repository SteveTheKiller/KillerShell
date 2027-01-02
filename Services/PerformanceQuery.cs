using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

// Every live figure on the Performance page, read in one go.
//
// Windows hands out counters by category: asking for one graphics engine of one program reads the
// list of every program's engines and throws the rest away. A PerformanceCounter object does that
// for each value, so a page with a few hundred of them read the same lists a few hundred times a
// second, and did it on the window's own thread. One query asks for each category once.
namespace KillerShell.Services
{
    internal enum PerformanceMetric
    {
        Processor, ProcessorSpeed, Processes, Threads,
        MemoryAvailable, MemoryCommitted, MemoryFree,
        DiskActive, DiskRead, DiskWrite,
        NetworkSent, NetworkReceived,
        GpuEngine, GpuDedicated, GpuShared,
    }

    /// <summary>One moment's figures, by what they measure and whose they are.</summary>
    internal sealed class PerformanceReading
    {
        private static readonly Dictionary<string, double> None = [];
        private readonly Dictionary<PerformanceMetric, Dictionary<string, double>> _values = [];

        /// <summary>Not a number stands for something that is there but has no figure yet, as a rate has after one look.</summary>
        internal void Set(PerformanceMetric metric, string instance, double value)
        {
            if (!_values.TryGetValue(metric, out var all)) _values[metric] = all = new(StringComparer.Ordinal);
            all[instance] = value;
        }

        internal IReadOnlyDictionary<string, double> All(PerformanceMetric metric)
            => _values.TryGetValue(metric, out var all) ? all : None;

        /// <summary>False when there is no figure, which is not the same as a figure of 0.</summary>
        internal bool TryGet(PerformanceMetric metric, out double value, string instance = "")
            => All(metric).TryGetValue(instance, out value) && !double.IsNaN(value);
    }

    internal interface IPerformanceSource : IDisposable
    {
        /// <summary>Null when nothing can be read; <see cref="Error"/> says why.</summary>
        PerformanceReading? Read();
        string? Error { get; }
    }

    /// <summary>Takes readings away from the window's thread, one at a time.</summary>
    internal sealed class PerformanceSampler(IPerformanceSource? source = null) : IDisposable
    {
        private readonly IPerformanceSource _source = source ?? new PerformanceQuery();
        private bool _reading;

        internal bool Failed { get; private set; }
        internal string Error { get; private set; } = string.Empty;

        /// <summary>Null while an earlier one is still under way, and when nothing can be read.</summary>
        internal async Task<PerformanceReading?> Take()
        {
            if (_reading) return null;
            _reading = true;
            Failed = false;
            try
            {
                var reading = await Task.Run(_source.Read);
                Failed = reading == null;
                Error = _source.Error ?? string.Empty;
                return reading;
            }
            catch (Exception ex)   // a Windows without the counter library
            {
                Failed = true;
                Error = ex.Message;
                return null;
            }
            finally { _reading = false; }
        }

        // Closing waits for a read that is under way, and a network driver can take a second over one.
        public void Dispose() => Task.Run(_source.Dispose);
    }

    /// <summary>The counters of this PC, through one query of Windows' own counter library.</summary>
    internal sealed class PerformanceQuery : IPerformanceSource
    {
        private static readonly (PerformanceMetric Metric, string Path)[] Paths =
        [
            (PerformanceMetric.Processor, @"\Processor(*)\% Processor Time"),
            (PerformanceMetric.ProcessorSpeed, @"\Processor Information(_Total)\% Processor Performance"),
            (PerformanceMetric.MemoryAvailable, @"\Memory\Available MBytes"),
            (PerformanceMetric.MemoryCommitted, @"\Memory\Committed Bytes"),
            (PerformanceMetric.MemoryFree, @"\Memory\Free & Zero Page List Bytes"),
            // "% Disk Time" counts every waiting request and goes into the thousands, so the time a disk did nothing is read (Figure).
            (PerformanceMetric.DiskActive, @"\PhysicalDisk(*)\% Idle Time"),
            (PerformanceMetric.DiskRead, @"\PhysicalDisk(*)\Disk Read Bytes/sec"),
            (PerformanceMetric.DiskWrite, @"\PhysicalDisk(*)\Disk Write Bytes/sec"),
            (PerformanceMetric.NetworkSent, @"\Network Interface(*)\Bytes Sent/sec"),
            (PerformanceMetric.NetworkReceived, @"\Network Interface(*)\Bytes Received/sec"),
            (PerformanceMetric.GpuEngine, @"\GPU Engine(*)\Utilization Percentage"),
            (PerformanceMetric.GpuDedicated, @"\GPU Adapter Memory(*)\Dedicated Usage"),
            (PerformanceMetric.GpuShared, @"\GPU Adapter Memory(*)\Shared Usage"),
        ];

        private const int MoreData = unchecked((int)0x800007D2);        // PDH_MORE_DATA
        private const uint AsDoubleUncapped = 0x00000200 | 0x00008000;  // PDH_FMT_DOUBLE | PDH_FMT_NOCAP100: a turbo clock is over 100 %
        // A rate is measured between two looks. Right after the first one there is next to nothing to measure.
        private const int FirstLook = 250;

        private readonly object _gate = new();
        private readonly List<(PerformanceMetric Metric, IntPtr Counter)> _counters = [];
        private IntPtr _query, _buffer;
        private int _bufferSize;
        private bool _closed;

        public string? Error { get; private set; }

        public PerformanceReading? Read()
        {
            lock (_gate)
            {
                if (_closed || !Open()) return null;
                var reading = new PerformanceReading();
                // What can't be read this time has no figure, and the page keeps the one it shows.
                if (PdhCollectQueryData(_query) == 0)
                    foreach (var (metric, counter) in _counters) Fill(reading, metric, counter);
                // Windows' own counters for these two walk through every process and cost more than all the others together.
                if (K32GetPerformanceInfo(out var pc, Marshal.SizeOf<PcInfo>()))
                {
                    reading.Set(PerformanceMetric.Processes, "", pc.Processes);
                    reading.Set(PerformanceMetric.Threads, "", pc.Threads);
                }
                return reading;
            }
        }

        private bool Open()
        {
            if (_query != IntPtr.Zero) return true;
            int result = PdhOpenQueryW(null, IntPtr.Zero, out _query);
            if (result == 0)
                foreach (var (metric, path) in Paths)
                {
                    // One that this PC doesn't have costs the page that one figure.
                    int added = PdhAddEnglishCounterW(_query, path, IntPtr.Zero, out var counter);
                    if (added == 0) _counters.Add((metric, counter)); else result = added;
                }
            if (_counters.Count == 0)
            {
                Error = new Win32Exception(result).Message;
                CloseQuery();
                return false;
            }
            Error = null;
            PdhCollectQueryData(_query);
            Thread.Sleep(FirstLook);
            return true;
        }

        private void Fill(PerformanceReading reading, PerformanceMetric metric, IntPtr counter)
        {
            int size = _bufferSize;
            int result = PdhGetFormattedCounterArrayW(counter, AsDoubleUncapped, ref size, out int count, _buffer);
            if (result == MoreData)
            {
                Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
                _bufferSize = 0;
                _buffer = Marshal.AllocHGlobal(size);
                _bufferSize = size;
                result = PdhGetFormattedCounterArrayW(counter, AsDoubleUncapped, ref size, out count, _buffer);
            }
            if (result != 0) return;
            int step = Marshal.SizeOf<Item>();
            for (int i = 0; i < count; i++)
            {
                var item = Marshal.PtrToStructure<Item>(_buffer + i * step);
                bool valid = item.Status is 0 or 1;   // PDH_CSTATUS_VALID_DATA, PDH_CSTATUS_NEW_DATA
                reading.Set(metric, Marshal.PtrToStringUni(item.Name) ?? "", valid ? Figure(metric, item.Value) : double.NaN);
            }
        }

        /// <summary>What a counter's value means for the page. Idle time can come out a little over 100.</summary>
        private static double Figure(PerformanceMetric metric, double value)
            => metric == PerformanceMetric.DiskActive ? PerformanceCounterService.ClampPercent(100 - value) : value;

        public void Dispose()
        {
            lock (_gate)
            {
                _closed = true;
                CloseQuery();
                Marshal.FreeHGlobal(_buffer);
                _buffer = IntPtr.Zero;
                _bufferSize = 0;
            }
        }

        private void CloseQuery()
        {
            if (_query != IntPtr.Zero) PdhCloseQuery(_query);
            _query = IntPtr.Zero;
            _counters.Clear();
        }

        [StructLayout(LayoutKind.Sequential)]
        private struct Item { public IntPtr Name; public uint Status; public double Value; }   // PDH_FMT_COUNTERVALUE_ITEM_W

        [StructLayout(LayoutKind.Sequential)]
        private struct PcInfo   // PERFORMANCE_INFORMATION
        {
            public int Size;
            public IntPtr CommitTotal, CommitLimit, CommitPeak, PhysicalTotal, PhysicalAvailable, SystemCache,
                KernelTotal, KernelPaged, KernelNonpaged, PageSize;
            public int Handles, Processes, Threads;
        }

        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhOpenQueryW(string? source, IntPtr data, out IntPtr query);
        [DllImport("pdh.dll", CharSet = CharSet.Unicode)] private static extern int PdhAddEnglishCounterW(IntPtr query, string path, IntPtr data, out IntPtr counter);
        [DllImport("pdh.dll")] private static extern int PdhCollectQueryData(IntPtr query);
        [DllImport("pdh.dll")] private static extern int PdhGetFormattedCounterArrayW(IntPtr counter, uint format, ref int size, out int count, IntPtr items);
        [DllImport("pdh.dll")] private static extern int PdhCloseQuery(IntPtr query);
        [DllImport("kernel32.dll")] private static extern bool K32GetPerformanceInfo(out PcInfo info, int size);
    }
}
