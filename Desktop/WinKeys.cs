using System;
using System.Collections.Generic;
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
        /// <summary>Win+E and Win+Enter.</summary>
        Files, Terminal,
        /// <summary>Win+V.</summary>
        Clipboard,
        /// <summary>Win+Tab.</summary>
        Tasks,
        /// <summary>Alt+Tab, and Shift+Alt+Tab.</summary>
        Next, Back,
        /// <summary>Pressed while Alt holds the windows open.</summary>
        Left, Right, Up, Down, Choose, Cancel,
        /// <summary>The Alt that held them open has come up, which Windows hears too.</summary>
        LetGo,
    }

    /// <summary>Which presses of the Windows key are KillerShell's. Every other shortcut with it stays Windows'.
    /// KeyHook.cs feeds it the keys.</summary>
    /// <param name="isDown">What Windows says is held, not counting the move being asked about. Keys can come up
    /// unheard, on the lock screen for one, so this is asked each time instead of remembered.</param>
    internal sealed class WinKeys(Func<int, bool> isDown)
    {
        internal const string MenuSetting = "TaskbarWinKey", RunSetting = "TaskbarWinR", AppsSetting = "TaskbarWinApps";
        private const int LeftWin = 0x5B, RightWin = 0x5C, R = 0x52, E = 0x45, Enter = 0x0D, V = 0x56;
        private static readonly int[] Modifiers = [0xA0, 0xA1, 0xA2, 0xA3, 0xA4, 0xA5];   // Shift, Ctrl and Alt, left and right

        private bool _alone;
        private readonly HashSet<int> _taken = [];   // Windows never heard of a key taken from it, so only this knows it is held

        internal bool Menu { get; set; }
        internal bool Run { get; set; }
        internal bool Apps { get; set; }
        internal bool Clipboard { get; set; }

        private bool WinIsDown => isDown(LeftWin) || isDown(RightWin);
        private bool OthersAreDown => Modifiers.Any(isDown);

        internal KeyAnswer Press(int key)
        {
            if (key is LeftWin or RightWin)
            {
                if (isDown(key)) return KeyAnswer.Pass;   // held, and repeating
                _alone = !WinIsDown && !OthersAreDown;
                _taken.Clear();
                return KeyAnswer.Pass;
            }
            _alone = false;
            if (_taken.Contains(key)) return KeyAnswer.Swallow;   // still held, whether or not the Windows key is
            var answer = key switch
            {
                R when Run => KeyAnswer.Run, E when Apps => KeyAnswer.Files, Enter when Apps => KeyAnswer.Terminal, V when Clipboard => KeyAnswer.Clipboard, _ => KeyAnswer.Pass,
            };
            if (answer == KeyAnswer.Pass || !WinIsDown || OthersAreDown) return KeyAnswer.Pass;
            _taken.Add(key);
            return answer;
        }

        internal KeyAnswer Release(int key)
        {
            if (key is LeftWin or RightWin)
            {
                bool alone = _alone;
                _alone = false;
                return alone && Menu ? KeyAnswer.Menu : KeyAnswer.Pass;
            }
            return _taken.Remove(key) ? KeyAnswer.Swallow : KeyAnswer.Pass;
        }
    }
}
