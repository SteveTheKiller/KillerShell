using System;
using System.Threading.Tasks;
using System.Windows.Threading;

namespace KillerShell.Services
{
    /// <summary>What Windows says about the Recycle Bin.</summary>
    internal interface IBinNews : IDisposable
    {
        /// <summary>Something in the bin may be different. Comes on the thread that made this.</summary>
        event Action? Heard;

        /// <summary>Whether anything is in it, or null when Windows doesn't say. It can take a third of a second.</summary>
        bool? IsFull();
    }

    /// <summary>
    /// Whether the Recycle Bin has something in it, for its picture. Windows is asked once at the start and then only when
    /// there is news, so a bin at rest costs nothing. Until something is followed the bin counts as empty and nobody asks
    /// about the real one, as in a test or the demo mode.
    /// </summary>
    internal static class BinState
    {
        private static volatile bool _full;   // pictures are asked for on other threads too
        private static IBinNews? _news;
        private static DispatcherTimer? _soon;
        private static bool _looking, _again;

        internal static bool IsFull => _full;

        /// <summary>The bin was filled or emptied. Comes on the thread that called <see cref="Follow"/>.</summary>
        internal static event Action? Changed;

        /// <param name="pause">How long news is collected before the look. Deleting many files is many notices.</param>
        internal static void Follow(Func<IBinNews> bin, TimeSpan? pause = null)
        {
            Stop();
            var news = bin();
            var soon = new DispatcherTimer { Interval = pause ?? TimeSpan.FromMilliseconds(300) };
            soon.Tick += (_, _) => { soon.Stop(); Look(news); };
            (_news, _soon) = (news, soon);
            news.Heard += LookAgain;
            LookAgain();
        }

        /// <summary>Asks Windows again in a moment. The pause isn't started over, or a long delete would put it off to its end.</summary>
        internal static void LookAgain()
        {
            if (_looking) _again = true;
            else _soon?.Start();
        }

        /// <summary>Has to come before the program ends, or Windows still calls while it does.</summary>
        internal static void Stop()
        {
            _soon?.Stop();
            if (_news is { } news)
            {
                news.Heard -= LookAgain;
                news.Dispose();
            }
            (_news, _soon, _looking, _again) = (null, null, false, false);
        }

        private static async void Look(IBinNews news)
        {
            _looking = true;
            bool? full = await Task.Run(news.IsFull);
            if (!ReferenceEquals(news, _news)) return;   // stopped in the meantime

            _looking = false;
            if (_again)   // what came during the look may not be in the answer
            {
                _again = false;
                LookAgain();
            }
            if (full is not { } now || now == _full) return;
            _full = now;
            Changed?.Invoke();
        }
    }
}
