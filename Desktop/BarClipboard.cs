using System;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The clipboard history as the taskbar runs it, which is the only part of KillerShell that is there all day. It takes in
    /// what is copied while the history is on, and lets go of everything the moment it is off.
    /// </summary>
    /// <remarks>Make and use it on the taskbar's own thread, which the shortcut belongs to. What touches the disk is done on
    /// others, one thing after the other.</remarks>
    internal sealed class BarClipboard : IDisposable
    {
        private readonly ClipSettings _settings;
        private readonly BarShortcut _shortcut;
        private readonly Func<Func<IClipboardHeld, Action?>, IDisposable> _listen;
        private readonly WaitHandle _drop;
        private readonly ClipIntake _intake;
        private readonly SerialWork _work;
        private readonly Timer _hourly;
        private readonly RegisteredWaitHandle _told;
        private IDisposable? _listening;
        private (bool On, ClipKeep Keep)? _followed;

        /// <param name="now">In UTC.</param>
        /// <param name="drop">Set by another part of KillerShell that has deleted everything (<see cref="DesktopSession.DropClipboard"/>).
        /// It is closed with this, so nobody takes a taskbar that is gone for one that still keeps the history.</param>
        /// <param name="listen">Hears each copy until it is disposed (<see cref="WindowsClipboard"/>).</param>
        internal BarClipboard(string folder, ClipSettings settings, Func<DateTime> now, BarShortcut shortcut, WaitHandle drop,
            Func<Func<IClipboardHeld, Action?>, IDisposable> listen, Action<Exception> failed)
        {
            _settings = settings;
            _shortcut = shortcut;
            _listen = listen;
            _drop = drop;
            _work = new SerialWork(failed);
            History = new ClipboardHistory(folder, settings, now, later: _work.Do);
            _intake = new ClipIntake(History, settings, now);
            _told = ThreadPool.RegisterWaitForSingleObject(drop, (_, _) => _work.Do(() => History.Clear(pins: true)), null, Timeout.Infinite, executeOnlyOnce: false);
            _hourly = new Timer(_ => _work.Do(History.Sweep), null, TimeSpan.FromHours(1), TimeSpan.FromHours(1));
        }

        internal ClipboardHistory History { get; }

        /// <summary>Opens the card on a screen, to paste into a window. Set by the taskbar, which makes the card.</summary>
        internal Action<DesktopNative.Rect, IntPtr> Open { get; set; } = (_, _) => { };

        /// <summary>What opens the card, or null while the history is off.</summary>
        internal Action<DesktopNative.Rect, IntPtr>? Opener => _settings.On ? Open : null;

        /// <summary>Win+V opens it. Windows keeps the key while there is nothing here to open.</summary>
        internal bool TakesWinV => _settings.On && _settings.WinV;

        /// <summary>Does what the settings say now. For the start, and after every change of a setting.</summary>
        internal void Follow()
        {
            var now = (_settings.On, _settings.Keep);
            if (now.On)
            {
                _shortcut.Claim();   // each time, because another program may have let go of it
                _listening ??= _listen(_intake.Look);
            }
            else
            {
                _shortcut.Release();
                StopListening(wait: false);
            }
            if (now == _followed) return;
            _followed = now;
            _work.Do(History.Sweep);
        }

        /// <param name="wait">Whether to wait for a copy that is being read right now, which can take two seconds.</param>
        private void StopListening(bool wait)
        {
            if (_listening is not { } listening) return;
            _listening = null;
            if (wait) listening.Dispose();
            else Task.Run(listening.Dispose);
        }

        /// <summary>For the end of the taskbar: hears nothing more, and writes what is still to be written.</summary>
        public void Dispose()
        {
            _hourly.Dispose();
            _shortcut.Release();
            StopListening(wait: true);
            _told.Unregister(null);
            _work.Dispose();
            _drop.Dispose();
        }
    }
}
