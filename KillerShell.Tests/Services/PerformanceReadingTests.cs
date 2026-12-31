using System;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>What the Performance page reads each second: everything in one go, and never on the window's own thread.</summary>
    public sealed class PerformanceReadingTests
    {
        [Fact]
        public void OneReadBringsEveryPartOfThePc()
        {
            using var source = new PerformanceQuery();
            var reading = source.Read();
            Assert.True(reading != null, source.Error);

            Assert.True(reading!.TryGet(PerformanceMetric.Processor, out double use, "_Total"));
            Assert.InRange(use, 0, 100.5);
            Assert.True(reading.TryGet(PerformanceMetric.MemoryAvailable, out double megabytes));
            Assert.True(megabytes > 0);
            Assert.True(reading.TryGet(PerformanceMetric.Processes, out double processes));
            Assert.InRange(processes, Process.GetProcesses().Length * 0.5, Process.GetProcesses().Length * 2.0);
            Assert.True(reading.TryGet(PerformanceMetric.Threads, out double threads) && threads > processes);
        }

        // The page knows its disks and network adapters by the names PerformanceCounterCategory gives them.
        [Theory]
        [InlineData("PhysicalDisk", (int)PerformanceMetric.DiskRead)]
        [InlineData("Network Interface", (int)PerformanceMetric.NetworkSent)]
        [InlineData("Processor", (int)PerformanceMetric.Processor)]
        public void DisksAdaptersAndProcessorsKeepTheirNames(string category, int metric)
        {
            using var source = new PerformanceQuery();
            var names = source.Read()!.All((PerformanceMetric)metric).Keys;
            Assert.Equal(new PerformanceCounterCategory(category).GetInstanceNames().OrderBy(n => n), names.OrderBy(n => n));
        }

        [Fact]
        public void AValueThatIsNotThereYetIsNoReadingButKeepsItsName()
        {
            var reading = new PerformanceReading();
            reading.Set(PerformanceMetric.GpuEngine, "card", double.NaN);
            Assert.False(reading.TryGet(PerformanceMetric.GpuEngine, out _, "card"));
            Assert.Contains("card", reading.All(PerformanceMetric.GpuEngine).Keys);
            Assert.False(reading.TryGet(PerformanceMetric.DiskRead, out _, "no such disk"));
        }

        [Fact]
        public void AClosedSourceReadsNothing()
        {
            var source = new PerformanceQuery();
            source.Dispose();
            source.Dispose();
            Assert.Null(source.Read());
        }

        [Fact]
        public async Task OneReadAtATimeAndNeverOnTheCallersThread()
        {
            using var source = new SlowSource();
            var sampler = new PerformanceSampler(source);
            int caller = Environment.CurrentManagedThreadId;

            var first = sampler.Take();
            Assert.True(source.Started.Wait(5000));
            Assert.Null(await sampler.Take());   // the first is still reading
            Assert.Equal(1, source.Reads);

            source.Go.Set();
            Assert.NotNull(await first);
            Assert.NotEqual(caller, source.Thread);
            Assert.NotNull(await sampler.Take());
            Assert.Equal(2, source.Reads);
        }

        // The page says why instead of showing zeros.
        [Theory]
        [InlineData(false)]
        [InlineData(true)]
        public async Task AReadThatCannotBeMadeKeepsItsReason(bool throws)
        {
            var sampler = new PerformanceSampler(new NoSource(throws));
            Assert.Null(await sampler.Take());
            Assert.True(sampler.Failed);
            Assert.Equal("no counters here", sampler.Error);
        }

        private sealed class NoSource(bool throws) : IPerformanceSource
        {
            public string? Error => "no counters here";
            public PerformanceReading? Read() => throws ? throw new DllNotFoundException(Error) : null;
            public void Dispose() { }
        }

        private sealed class SlowSource : IPerformanceSource
        {
            internal readonly ManualResetEventSlim Started = new(), Go = new();
            internal int Reads, Thread;
            public string? Error => null;
            public PerformanceReading? Read()
            {
                Interlocked.Increment(ref Reads);
                Thread = Environment.CurrentManagedThreadId;
                Started.Set();
                Go.Wait(5000);
                return new PerformanceReading();
            }
            public void Dispose() { }
        }
    }
}
