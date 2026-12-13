using System;
using System.Linq;

namespace KillerShell.Desktop
{
    internal enum KeyAnswer
    {
        /// <summary>Windows gets it, as if nothing had looked.</summary>
        Pass,
        /// <summary>Nobody gets it.</summary>
        Swallow,
        /// <summary>The Windows key was pressed by itself and has come up.</summary>
        Menu,
        /// <summary>Win+R.</summary>
        Run,
    }

    /// <summary>Which presses of the Windows key are KillerShell's. Every other shortcut with it stays Windows'.
    /// KeyHook.cs feeds it the keys.</summary>
    /// <param name="isDown">What Windows says is held, not counting the move being asked about. Keys can come up
    /// unheard, on the lock screen for one, so this is asked each time instead of remembered.</param>
    internal sealed class WinKeys(Func<int, bool> isDown)
    {
        internal const string MenuSetting = "TaskbarWinKey", RunSetting = "TaskbarWinR";
        private const int LeftWin = 0x5B, RightWin = 0x5C, R = 0x52;
        private static readonly int[] Modifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5];   // Shift, Ctrl and Alt, left and right

        private bool _alone;
        private bool _tookR;   // Windows never heard of an R taken from it, so only this knows it is held

        internal bool Menu { get; set; }
        internal bool Run { get; set; }

        private bool WinIsDown => isDown(LeftWin) || isDown(RightWin);
        private bool OthersAreDown => Modifiers.Any(isDown);

        internal KeyAnswer Press(int key)
        {
            if (key is LeftWin or RightWin)
            {
                if (isDown(key)) return KeyAnswer.Pass;   // held, and repeating
                _alone = !WinIsDown && !OthersAreDown;
                _tookR = false;
                return KeyAnswer.Pass;
            }
            _alone = false;
            if (key != R) return KeyAnswer.Pass;
            if (_tookR) return KeyAnswer.Swallow;   // still held, whether or not the Windows key is
            if (!Run || !WinIsDown || OthersAreDown) return KeyAnswer.Pass;
            _tookR = true;
            return KeyAnswer.Run;
        }

        internal KeyAnswer Release(int key)
        {
            if (key is LeftWin or RightWin)
            {
                bool alone = _alone;
                _alone = false;
                return alone && Menu ? KeyAnswer.Menu : KeyAnswer.Pass;
            }
            if (key != R || !_tookR) return KeyAnswer.Pass;
            _tookR = false;
            return KeyAnswer.Swallow;
        }
    }
}
