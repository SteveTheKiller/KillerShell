using System;
using System.Collections.Generic;

namespace KillerShell.Desktop
{
    /// <summary>Which presses of Alt+Tab and Win+Tab are KillerShell's, and what the keys mean while Alt holds the windows
    /// open. Win+Tab leaves them open with the keyboard in them, so nothing more is taken for it. KeyHook.cs feeds it.</summary>
    /// <param name="isDown">What Windows says is held, not counting the move being asked about.</param>
    internal sealed class SwitchKeys(Func<int, bool> isDown)
    {
        internal const string AltTabSetting = "SwitchAltTab", WinTabSetting = "SwitchWinTab";
        private const int Tab = 9, Enter = 0x0D, Escape = 0x1B, Left = 0x25, Up = 0x26, Right = 0x27, Down = 0x28,
            LeftWin = 0x5B, RightWin = 0x5C, LeftShift = 0xA0, RightShift = 0xA1, LeftControl = 0xA2, RightControl = 0xA3, LeftAlt = 0xA4, RightAlt = 0xA5;

        private readonly HashSet<int> _taken = [];   // Windows never heard of these, so it can't say whether they are held
        private bool _open;

        internal bool AltTab { get; set; }
        internal bool WinTab { get; set; }

        private bool Alt => isDown(LeftAlt) || isDown(RightAlt);
        private bool Win => isDown(LeftWin) || isDown(RightWin);
        private bool Control => isDown(LeftControl) || isDown(RightControl);
        private bool Shift => isDown(LeftShift) || isDown(RightShift);

        internal KeyAnswer Press(int key)
        {
            if (key is >= LeftShift and <= RightAlt or LeftWin or RightWin) return KeyAnswer.Pass;
            if (_open && !Alt) _open = false;   // it came up unheard
            if (key == Tab && !Control)
            {
                if (AltTab && Alt && !Win)
                {
                    _open = true;
                    return Take(key, Shift ? KeyAnswer.Back : KeyAnswer.Next);
                }
                if (WinTab && Win && !Alt) return Take(key, KeyAnswer.Tasks);
            }
            if (!_open)
            {
                if (Alt && _taken.Contains(key)) return KeyAnswer.Swallow;   // the Enter or Escape that ended it, still held
                _taken.Remove(key);
                return KeyAnswer.Pass;
            }
            // The window behind gets none of the others either, or Alt+F4 here would close it.
            var answer = key switch
            {
                Left => KeyAnswer.Left, Right => KeyAnswer.Right, Up => KeyAnswer.Up, Down => KeyAnswer.Down,
                Enter => KeyAnswer.Choose, Escape => KeyAnswer.Cancel, _ => KeyAnswer.Swallow,
            };
            if (answer is KeyAnswer.Choose or KeyAnswer.Cancel) _open = false;
            return Take(key, answer);
        }

        internal KeyAnswer Release(int key)
        {
            if (_taken.Remove(key)) return KeyAnswer.Swallow;
            if (key is not (LeftAlt or RightAlt) || !_open) return KeyAnswer.Pass;
            _open = false;
            return KeyAnswer.LetGo;
        }

        private KeyAnswer Take(int key, KeyAnswer answer)
        {
            _taken.Add(key);
            return answer;
        }
    }
}
