using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace KillerShell.Desktop
{
    internal enum KeeperResult { AskedToExit, GaveUp, Replaced }

    /// <summary>A running taskbar, as the keeper sees it.</summary>
    internal interface IBar : IDisposable
    {
        WaitHandle Exited { get; }
        void Kill();
        bool WaitForExit(int milliseconds);
    }

    /// <summary>
    /// Keeps one taskbar running: starts it, starts it again when it crashes or goes silent, and
    /// stops when asked, when it has failed too often, or when the exe on disk is a new one.
    /// </summary>
    /// <remarks>
    /// The bar sets the beat from its own UI thread, so a frozen bar goes quiet even though its
    /// other threads still run. Silence is counted in polls and not read off a clock: after the
    /// PC sleeps, the hours that went by are one missed poll.
    /// </remarks>
    internal sealed class Keeper
    {
        internal const int PollMilliseconds = 2000;
        internal const int SilentPollsAllowed = 5;    // 10 seconds
        internal const int StartPollsAllowed = 30;    // a minute: signing in is when disks are busiest

        private readonly Func<IBar> _start;
        private readonly EventWaitHandle _exit;
        private readonly WaitHandle _beat;
        private readonly FailureLog _failures;
        private readonly Func<bool> _imageReplaced;
        private readonly int _poll, _exitWait;

        private readonly Func<bool> _busy;

        internal Keeper(Func<IBar> start, EventWaitHandle exit, WaitHandle beat, FailureLog failures,
            Func<bool> imageReplaced, int pollMilliseconds = PollMilliseconds, int exitMilliseconds = 5000, Func<bool>? busy = null)
        {
            _busy = busy ?? (() => false);
            _start = start; _exit = exit; _beat = beat; _failures = failures; _imageReplaced = imageReplaced;
            _poll = pollMilliseconds; _exitWait = exitMilliseconds;
        }

        internal KeeperResult Run()
        {
            while (true)
            {
                IBar? bar = null;
                try
                {
                    try { bar = _start(); }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException) { }

                    if (bar != null && Watch(bar) is KeeperResult done)
                    {
                        _exit.Set();   // already set when someone else asked
                        while (!bar.WaitForExit(_exitWait))
                        {
                            if (_busy()) continue;   // a copy or move gets to finish
                            bar.Kill();
                            break;
                        }
                        return done;
                    }
                    bar?.Kill();
                }
                finally { bar?.Dispose(); }
                if (_exit.WaitOne(0)) return KeeperResult.AskedToExit;
                if (!_failures.Record()) return KeeperResult.GaveUp;
            }
        }

        /// <summary>Returns why the keeper should stop, or null when this bar crashed or froze.</summary>
        private KeeperResult? Watch(IBar bar)
        {
            // In this order, because a bar that left when asked has not crashed.
            var signals = new[] { _exit, bar.Exited, _beat };
            int silent = 0, allowed = StartPollsAllowed;
            while (true)
            {
                if (_imageReplaced()) return KeeperResult.Replaced;
                switch (WaitHandle.WaitAny(signals, _poll))
                {
                    case 0: return KeeperResult.AskedToExit;
                    case 1: return null;
                    case 2: silent = 0; allowed = SilentPollsAllowed; break;
                    default: if (++silent >= allowed) return null; break;
                }
            }
        }
    }

    /// <summary>
    /// When the desktop processes last failed. Saved with the settings and shared by the keeper
    /// and the bar: each one restarts the other, so a count kept by either alone would start over
    /// with every restart and never reach the limit.
    /// </summary>
    internal sealed class FailureLog
    {
        private const int Limit = 3;
        private static readonly TimeSpan Window = TimeSpan.FromMinutes(5);

        private readonly Func<string?> _read;
        private readonly Action<string> _write;
        private readonly Func<DateTime> _utcNow;

        internal FailureLog(Func<string?> read, Action<string> write, Func<DateTime> utcNow)
        {
            _read = read; _write = write; _utcNow = utcNow;
        }

        /// <summary>Adds a failure. False when it is one too many; the list is then empty again, so
        /// turning the bar back on starts fresh.</summary>
        internal bool Record()
        {
            DateTime now = _utcNow();
            var recent = new List<DateTime>();
            foreach (string part in (_read() ?? "").Split(','))
                if (long.TryParse(part, NumberStyles.None, CultureInfo.InvariantCulture, out long ticks)
                    && ticks <= DateTime.MaxValue.Ticks)
                {
                    var when = new DateTime(ticks, DateTimeKind.Utc);
                    if (when <= now && now - when < Window) recent.Add(when);
                }
            recent.Add(now);
            bool carryOn = recent.Count < Limit;
            _write(carryOn ? string.Join(",", recent.Select(t => t.Ticks.ToString(CultureInfo.InvariantCulture))) : "");
            return carryOn;
        }
    }

    /// <summary>Notices that an update put another exe at this path while the old one runs on.</summary>
    internal sealed class ImageWatch
    {
        private readonly string _path;
        private readonly (long, DateTime) _original;
        private (long, DateTime) _last;

        internal ImageWatch(string path)
        {
            _path = path;
            _original = _last = Stamp();
        }

        /// <summary>True once a different file has looked the same twice in a row, so a copy still
        /// being written is never started. A missing file is an uninstall or a swap half done.</summary>
        internal bool Replaced()
        {
            var now = Stamp();
            bool settled = now == _last;
            _last = now;
            return settled && now != _original && now != default;
        }

        private (long, DateTime) Stamp()
        {
            try
            {
                var file = new FileInfo(_path);
                return file.Exists ? (file.Length, file.LastWriteTimeUtc) : default;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return default; }
        }
    }
}
