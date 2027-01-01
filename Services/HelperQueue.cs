using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Pipes;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

namespace KillerShell.Services
{
    /// <summary>One request. Cancelled when the row or tile that asked has moved on to another file.</summary>
    internal sealed class HelperTicket<T>(string path, int px, Action<T?> done) where T : class
    {
        private volatile bool _cancelled;
        internal string Path { get; } = path;
        internal int Px { get; } = px;
        internal Action<T?> Done { get; } = done;
        internal bool Cancelled => _cancelled;
        internal void Cancel() => _cancelled = true;
    }

    /// <summary>
    /// Asks about files whose answers come from code other programs install, so none of it runs here. Another
    /// copy of this exe with no window does it (FileThumbnailHelper.cs), one file after another, and one that
    /// hangs or dies is replaced while the window carries on without that answer.
    /// </summary>
    internal abstract class HelperQueue<T> : IDisposable where T : class
    {
        private const int StrikesAllowed = 2;

        // A handler can keep the last file it read open, which would stop that file being deleted.
        private static readonly TimeSpan IdleLimit = TimeSpan.FromSeconds(5), StartLimit = TimeSpan.FromSeconds(20);

        private readonly Func<string, ProcessStartInfo> _start;
        private readonly TimeSpan _limit;
        private readonly int _remembered;
        private readonly object _gate = new();
        private readonly LinkedList<HelperTicket<T>> _waiting = new();
        private readonly Dictionary<string, (string Stamp, T? Answer, LinkedListNode<string> Node)> _known = new(StringComparer.OrdinalIgnoreCase);
        private readonly LinkedList<string> _order = new();
        private readonly Dictionary<string, int> _strikes = new(StringComparer.OrdinalIgnoreCase);
        private bool _working, _disposed;
        private int _failedStarts;

        private protected HelperQueue(Func<string, ProcessStartInfo>? start, TimeSpan limit, int remembered)
        {
            _start = start ?? (arguments => new ProcessStartInfo(typeof(FileThumbnailHelper).Assembly.Location, arguments)
            {
                UseShellExecute = false, CreateNoWindow = true, WindowStyle = ProcessWindowStyle.Hidden,
            });
            _limit = limit;
            _remembered = remembered;
        }

        /// <summary>Reads one answer off the pipe. False when it makes no sense, which ends the process. Null is an ordinary answer.</summary>
        private protected abstract bool TryRead(BinaryReader from, out T? answer);

        /// <summary>The answer from the last time, at once and without looking at the disk. With a stamp, only
        /// when the file hasn't changed since.</summary>
        internal T? Cached(string path, int px, string? stamp = null)
        {
            lock (_gate) return _known.TryGetValue(Key(path, px), out var hit) && (stamp == null || hit.Stamp == stamp) ? hit.Answer : null;
        }

        /// <summary>Answers on another thread, with null when there is nothing to say. The newest request goes
        /// first, because that is what has just scrolled into view.</summary>
        internal HelperTicket<T> Load(string path, int px, Action<T?> done)
        {
            var ticket = new HelperTicket<T>(path, px, done);
            lock (_gate)
            {
                if (_disposed) return ticket;
                _waiting.AddFirst(ticket);
                if (_working) { Monitor.Pulse(_gate); return ticket; }
                _working = true;
            }
            new Thread(Work) { IsBackground = true, Name = GetType().Name }.Start();
            return ticket;
        }

        private void Work()
        {
            HelperProcess? helper = null;
            try
            {
                while (true)
                {
                    HelperTicket<T> ticket;
                    lock (_gate)
                    {
                        while (_waiting.Count == 0)
                        {
                            if (!_disposed && Monitor.Wait(_gate, IdleLimit)) continue;
                            if (_waiting.Count > 0) break;
                            _working = false;
                            return;
                        }
                        if (_disposed) { _working = false; return; }
                        ticket = _waiting.First!.Value;
                        _waiting.RemoveFirst();
                    }
                    if (ticket.Cancelled) continue;
                    T? answer = Find(ticket, ref helper);
                    if (!ticket.Cancelled) ticket.Done(answer);
                }
            }
            finally { helper?.Dispose(); }
        }

        private T? Find(HelperTicket<T> ticket, ref HelperProcess? helper)
        {
            string stamp;
            try
            {
                var file = new FileInfo(ticket.Path);
                // A file kept online would have to be downloaded to be read.
                if (!file.Exists || FileThumbnails.IsOnlineOnly(file.Attributes)) return null;
                stamp = Stamp(file.LastWriteTimeUtc, file.Length);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException) { return null; }

            string key = Key(ticket.Path, ticket.Px), extension = Path.GetExtension(ticket.Path);
            lock (_gate)
                if (_known.TryGetValue(key, out var hit) && hit.Stamp == stamp) return hit.Answer;
            if (_strikes.TryGetValue(extension, out int strikes) && strikes >= StrikesAllowed) return null;

            if (helper == null)
            {
                if (_failedStarts > StrikesAllowed) return null;
                helper = HelperProcess.Start(_start, StartLimit);
                if (helper == null) { _failedStarts++; return null; }
                _failedStarts = 0;
            }
            T? answer = null;
            if (!helper.Ask(ticket.Path, ticket.Px, _limit, from => TryRead(from, out answer)))
            {
                helper.Dispose();
                helper = null;
                _strikes[extension] = strikes + 1;
                answer = null;
            }
            Remember(key, stamp, answer);
            return answer;
        }

        private protected static string Stamp(DateTime modifiedUtc, long length) => modifiedUtc.Ticks + "|" + length;

        private void Remember(string key, string stamp, T? answer)
        {
            lock (_gate)
            {
                if (_known.TryGetValue(key, out var old)) _order.Remove(old.Node);
                _known[key] = (stamp, answer, _order.AddLast(key));
                while (_order.Count > _remembered)
                {
                    _known.Remove(_order.First!.Value);
                    _order.RemoveFirst();
                }
            }
        }

        private static string Key(string path, int px) => px + "|" + path;

        public void Dispose()
        {
            lock (_gate)
            {
                _disposed = true;
                _waiting.Clear();
                Monitor.PulseAll(_gate);
            }
        }
    }

    /// <summary>The other process and the two pipes to it.</summary>
    internal sealed class HelperProcess : IDisposable
    {
        private static readonly IntPtr Job = KillWithThisProcess();

        private readonly Process _process;
        private readonly BinaryWriter _to;
        private readonly BinaryReader _from;

        private HelperProcess(Process process, Stream to, Stream from)
        {
            _process = process;
            _to = new BinaryWriter(to);
            _from = new BinaryReader(from);
        }

        internal static HelperProcess? Start(Func<string, ProcessStartInfo> start, TimeSpan limit)
        {
            var to = new AnonymousPipeServerStream(PipeDirection.Out, HandleInheritability.Inheritable);
            var from = new AnonymousPipeServerStream(PipeDirection.In, HandleInheritability.Inheritable);
            Process? process = null;
            try
            {
                process = Process.Start(start($"{FileThumbnailHelper.Argument} {to.GetClientHandleAsString()} {from.GetClientHandleAsString()}"));
            }
            catch (Exception error) when (error is Win32Exception or IOException or InvalidOperationException) { }
            to.DisposeLocalCopyOfClientHandle();
            from.DisposeLocalCopyOfClientHandle();
            if (process == null) { to.Dispose(); from.Dispose(); return null; }

            var helper = new HelperProcess(process, to, from);
            // At normal priority. Below it, a helper gets no turn at all while other programs use every core.
            try
            {
                if (Job != IntPtr.Zero) AssignProcessToJobObject(Job, process.Handle);
            }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            if (helper.Within(limit, () => helper._from.ReadByte() == 1)) return helper;
            helper.Dispose();
            return null;
        }

        /// <summary>False when the process hung, died or made no sense, which is the end of it.</summary>
        internal bool Ask(string path, int px, TimeSpan limit, Func<BinaryReader, bool> read) => Within(limit, () =>
        {
            _to.Write(px);
            _to.Write(path);
            _to.Flush();
            return read(_from);
        });

        private bool Within(TimeSpan limit, Func<bool> exchange)
        {
            var work = Task.Run(() =>
            {
                try { return exchange(); }
                catch (Exception error) when (error is IOException or ObjectDisposedException or InvalidOperationException or ArgumentException) { return false; }
            });
            return work.Wait(limit) && work.Result;
        }

        public void Dispose()
        {
            // The process first: that breaks the pipes, so a read still waiting on them returns.
            try { if (!_process.HasExited) _process.Kill(); }
            catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
            _process.Dispose();
            foreach (IDisposable pipe in new IDisposable[] { _to, _from })
                try { pipe.Dispose(); } catch (IOException) { }
        }

        /// <summary>Windows ends whatever is in here when this process goes, however it goes.</summary>
        private static IntPtr KillWithThisProcess()
        {
            const int ExtendedLimits = 9;
            const uint KillOnClose = 0x2000;
            IntPtr job = CreateJobObject(IntPtr.Zero, null);
            if (job == IntPtr.Zero) return job;
            var limits = new JobLimits { Flags = KillOnClose };
            SetInformationJobObject(job, ExtendedLimits, ref limits, Marshal.SizeOf<JobLimits>());
            return job;
        }

        // JOBOBJECT_EXTENDED_LIMIT_INFORMATION
        [StructLayout(LayoutKind.Sequential)]
        private struct JobLimits
        {
            public long ProcessTime, JobTime;
            public uint Flags;
            public UIntPtr LeastMemory, MostMemory;
            public uint ProcessLimit;
            public UIntPtr Affinity;
            public uint Priority, Scheduling;
            public ulong Read, Written, Other, ReadBytes, WrittenBytes, OtherBytes;
            public UIntPtr ProcessMemory, JobMemory, PeakProcessMemory, PeakJobMemory;
        }

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateJobObject(IntPtr security, string? name);
        [DllImport("kernel32.dll")] private static extern bool SetInformationJobObject(IntPtr job, int kind, ref JobLimits limits, int size);
        [DllImport("kernel32.dll")] private static extern bool AssignProcessToJobObject(IntPtr job, IntPtr process);
    }
}
