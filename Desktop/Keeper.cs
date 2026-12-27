using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;

namespace KillerShell.Desktop
{
    internal enum KeeperResult { AskedToExit, GaveUp, Replaced }

    /// <summary>Nothing: its own thread stands still. Working: that thread runs. Paging: Windows is reading its memory back
    /// from the disk.</summary>
    internal enum BarSign { Nothing, Working, Paging }

    /// <summary>A running taskbar, as the keeper sees it.</summary>
    internal interface IBar : IDisposable
    {
        WaitHandle Exited { get; }

        /// <summary>What it ended with, or null when it still runs or never said.</summary>
        int? ExitCode { get; }

        /// <summary>What it has been doing since the last look, for when its beat is missing.</summary>
        BarSign Look();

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
    /// A quiet bar isn't always a frozen one. With little memory left, Windows has to read the bar back
    /// from the disk before it can answer, and ending it then means reading all of it again. So a bar
    /// that still does something gets much longer than one that stands still.
    /// </remarks>
    internal sealed class Keeper
    {
        internal const int PollMilliseconds = 2000;
        internal const int SilentPollsAllowed = 5;    // 10 seconds
        internal const int StartPollsAllowed = 30;    // a minute: signing in is when disks are busiest
        internal const int WorkingPollsAllowed = 60;  // two minutes: a bar caught in a loop works as well

        private readonly Func<IBar> _start;
        private readonly EventWaitHandle _exit;
        private readonly WaitHandle _beat;
        private readonly FailureLog _failures;
        private readonly Func<bool> _imageReplaced;
        private readonly int _poll, _exitWait;

        private readonly Func<bool> _busy, _moving, _memoryIsTight;
        private readonly Action<string> _note;
        private readonly Action _putBackWindows;
        private readonly int _tightWait;

        // Why the last bar failed, and whether too little memory can be to blame.
        private string _reason = "";
        private bool _tight;

        /// <param name="busy">A file job is open, or its question is. Quitting waits for it.</param>
        /// <param name="moving">Files are being copied, moved or deleted at this moment.</param>
        /// <param name="note">Writes a line into the taskbar's log.</param>
        internal Keeper(Func<IBar> start, EventWaitHandle exit, WaitHandle beat, FailureLog failures,
            Func<bool> imageReplaced, int pollMilliseconds = PollMilliseconds, int exitMilliseconds = 5000, Func<bool>? busy = null,
            Func<bool>? moving = null, Func<bool>? memoryIsTight = null, Action<string>? note = null, int tightMilliseconds = 30000,
            Action? putBackWindows = null)
        {
            _putBackWindows = putBackWindows ?? (() => { });
            _busy = busy ?? (() => false);
            _moving = moving ?? (() => false);
            _memoryIsTight = memoryIsTight ?? (() => false);
            _note = note ?? (_ => { });
            _tightWait = tightMilliseconds;
            _start = start; _exit = exit; _beat = beat; _failures = failures; _imageReplaced = imageReplaced;
            _poll = pollMilliseconds; _exitWait = exitMilliseconds;
        }

        internal KeeperResult Run()
        {
            var whileTight = _failures.Apart();
            while (true)
            {
                IBar? bar = null;
                try
                {
                    try { bar = _start(); }
                    catch (Exception error) when (error is System.ComponentModel.Win32Exception or IOException or InvalidOperationException)
                    {
                        Failed("couldn't be started (" + (error is System.ComponentModel.Win32Exception windows
                            ? "error " + windows.NativeErrorCode.ToString(CultureInfo.InvariantCulture) : error.GetType().Name) + ")", false);
                    }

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
                if (_tight)
                {
                    // Starting over and over takes memory too. After the third in a few minutes it waits for some to come free,
                    // and until then Windows' own taskbar and desktop are there. The next bar hides them again.
                    bool wait = !whileTight.Record();
                    _note(_reason + ", so it is started again. Memory is tight, so it doesn't count as broken"
                        + (wait ? ". Windows' own taskbar and desktop are back for 30 seconds, until the next try" : ""));
                    if (!wait) continue;
                    _putBackWindows();
                    if (_exit.WaitOne(_tightWait)) return KeeperResult.AskedToExit;
                    continue;
                }
                bool carryOn = _failures.Record();
                _note(_reason + (carryOn ? ", so it is started again" : ". That is the third failure in five minutes, so it is turned off"));
                if (!carryOn) return KeeperResult.GaveUp;
            }
        }

        private void Failed(string how, bool paged)
        {
            _reason = "the taskbar " + how;
            _tight = paged || _memoryIsTight();
        }

        /// <summary>Returns why the keeper should stop, or null when this bar crashed or froze.</summary>
        private KeeperResult? Watch(IBar bar)
        {
            // In this order, because a bar that left when asked has not crashed.
            var signals = new[] { _exit, bar.Exited, _beat };
            // Polls without a beat, and those of them in a row in which it did nothing at all.
            int silent = 0, still = 0, allowed = StartPollsAllowed;
            bool paged = false;
            while (true)
            {
                if (_imageReplaced()) return KeeperResult.Replaced;
                switch (WaitHandle.WaitAny(signals, _poll))
                {
                    case 0: return KeeperResult.AskedToExit;
                    case 1:
                        Failed("ended by itself" + (bar.ExitCode is { } code ? " with code " + code.ToString(CultureInfo.InvariantCulture) : ""), paged);
                        return null;
                    case 2: silent = still = 0; paged = false; allowed = SilentPollsAllowed; break;
                    default:
                        var sign = bar.Look();
                        paged |= sign == BarSign.Paging;
                        if (_moving()) { silent = still = 0; break; }   // even a frozen bar's files get where they are going
                        silent++;
                        still = sign == BarSign.Nothing ? still + 1 : 0;
                        if (still >= allowed) Failed("stood still for " + Seconds(still), paged);
                        else if (silent >= WorkingPollsAllowed) Failed("was working but didn't answer for " + Seconds(silent), paged);
                        else break;
                        return null;
                }
            }
        }

        private static string Seconds(int polls) => (polls * PollMilliseconds / 1000).ToString(CultureInfo.InvariantCulture) + " seconds";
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

        /// <summary>An empty list of the same kind that isn't saved.</summary>
        internal FailureLog Apart()
        {
            string? kept = null;
            return new(() => kept, value => kept = value, _utcNow);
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
