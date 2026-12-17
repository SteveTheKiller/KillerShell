using System;
using System.Collections.Concurrent;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    /// <summary>Pausing a real copy of a real file, the way the progress window does: the copy waits inside its own progress report.</summary>
    public sealed class PauseGateTests : IDisposable
    {
        private const int Megabytes = 24;

        private readonly string _root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "ks-pause-" + Guid.NewGuid().ToString("N"))).FullName;
        private readonly string _file, _to;
        private readonly PauseGate _gate = new();
        private readonly CancellationTokenSource _stop = new();
        private readonly ConcurrentQueue<long> _seen = new();

        public PauseGateTests()
        {
            _file = Path.Combine(_root, "big.bin");
            _to = Directory.CreateDirectory(Path.Combine(_root, "to")).FullName;
            var bytes = new byte[Megabytes << 20];
            new Random(7).NextBytes(bytes);
            File.WriteAllBytes(_file, bytes);
        }

        public void Dispose() { _stop.Dispose(); Directory.Delete(_root, true); }

        [Fact]
        public async Task APausedCopyStandsStillUntilItIsResumed()
        {
            var copy = CopyPausedPartway();
            int reports = _seen.Count;

            Assert.False(await Ends(copy, 600));
            Assert.Equal(reports, _seen.Count);
            Assert.Empty(Directory.GetFiles(_to, "big.bin"));

            _gate.Toggle();
            Assert.True(await Ends(copy, 20000));
            Assert.Equal(1, (await copy).Succeeded);
            Assert.Equal(File.ReadAllBytes(_file), File.ReadAllBytes(Path.Combine(_to, "big.bin")));
        }

        [Fact]
        public async Task CancelingAPausedCopyEndsItAndLeavesNothingBehind()
        {
            var copy = CopyPausedPartway();

            _stop.Cancel();

            Assert.True(await Ends(copy, 20000));
            Assert.True((await copy).Canceled);
            Assert.Empty(Directory.GetFileSystemEntries(_to));
            Assert.True(File.Exists(_file));
        }

        [Fact]
        public void ASlowCopyStillReportsOften()
        {
            // Each report takes longer than a quarter second, so waiting for four megabytes every time would leave too few of them.
            Copy(progress => { if (progress.BytesDone > 0) { _seen.Enqueue(progress.BytesDone); Thread.Sleep(260); } });

            Assert.True(_seen.Distinct().Count() > Megabytes / 4 + 2, "reports: " + string.Join(", ", _seen));
        }

        private static async Task<bool> Ends(Task task, int milliseconds) => await Task.WhenAny(task, Task.Delay(milliseconds)) == task;

        private Task<FileOpResult> CopyPausedPartway()
        {
            var partway = new ManualResetEventSlim();
            // A thread of its own: in the full suite every pool thread can be busy with other tests for longer than the
            // wait below, and the copy would not start in time.
            var copy = Task.Factory.StartNew(() => Copy(progress =>
            {
                _seen.Enqueue(progress.BytesDone);
                if (progress.BytesDone > 0 && !partway.IsSet) { _gate.Toggle(); partway.Set(); }
                _gate.WaitWhilePaused(_stop.Token);
            }), CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
            Assert.True(partway.Wait(20000));
            Assert.True(_gate.IsPaused);
            Assert.True(_seen.Last() < (long)Megabytes << 20);
            return copy;
        }

        private FileOpResult Copy(Action<FileOpProgress> onProgress)
            => FileOps.CopyOrMove([_file], _to, false, _ => ConflictChoice.Cancel, onProgress, _stop.Token);
    }
}
