using System.Collections.Generic;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What happens to Alt+Tab and Win+Tab, told as the keys going down (+) and up (-).</summary>
public sealed class SwitchKeysTests
{
    private static readonly Dictionary<string, int> Keys = new()
    {
        ["Tab"] = 9, ["Enter"] = 0x0D, ["Esc"] = 0x1B, ["Left"] = 0x25, ["Up"] = 0x26, ["Right"] = 0x27, ["Down"] = 0x28, ["F4"] = 0x73,
        ["Shift"] = 0xA0, ["Ctrl"] = 0xA2, ["Alt"] = 0xA4, ["RAlt"] = 0xA5, ["LWin"] = 0x5B,
    };

    private readonly HashSet<int> _down = [];
    private readonly SwitchKeys _keys;

    public SwitchKeysTests() => _keys = new SwitchKeys(_down.Contains) { AltTab = true, WinTab = true };

    /// <summary>The answers to a string of key moves. A move in brackets is one that nothing here got to hear of.</summary>
    private string Type(string moves) => string.Join(" ", moves.Split(' ').Select(move =>
    {
        bool missed = move[0] == '(';
        move = move.Trim('(', ')');
        int key = Keys[move.Substring(1)];
        bool press = move[0] == '+';
        string answer = missed ? "missed" : (press ? _keys.Press(key) : _keys.Release(key)).ToString();
        if (!press) _down.Remove(key);
        else if (answer == "Pass") _down.Add(key);   // Windows never hears of a key that was swallowed
        return answer;
    }));

    [Theory]
    [InlineData("+Alt +Tab -Tab -Alt", "Pass Next Swallow LetGo")]
    [InlineData("+RAlt +Tab -Tab -RAlt", "Pass Next Swallow LetGo")]
    [InlineData("+Alt +Tab +Tab +Tab -Tab -Alt", "Pass Next Next Next Swallow LetGo")]   // held down, it keeps going
    [InlineData("+Alt +Tab -Tab +Shift +Tab -Tab -Shift -Alt", "Pass Next Swallow Pass Back Swallow Pass LetGo")]
    [InlineData("+Alt +Tab -Alt -Tab", "Pass Next LetGo Swallow")]
    [InlineData("+Alt +Tab -Tab +Right -Right +Down -Down +Enter -Enter -Alt", "Pass Next Swallow Right Swallow Down Swallow Choose Swallow Pass")]
    [InlineData("+Alt +Tab -Tab +Esc -Esc -Alt", "Pass Next Swallow Cancel Swallow Pass")]
    [InlineData("+Alt +Tab -Tab +Enter +Enter -Enter -Alt", "Pass Next Swallow Choose Swallow Swallow Pass")]   // held a little long
    [InlineData("+Alt +Tab -Tab +Esc +Esc -Esc -Alt", "Pass Next Swallow Cancel Swallow Swallow Pass")]
    [InlineData("+Alt +Tab -Tab +F4 -F4 -Alt", "Pass Next Swallow Swallow Swallow LetGo")]   // not for the window behind
    public void AltAndTabSwitchWindows(string moves, string answers) => Assert.Equal(answers, Type(moves));

    [Theory]
    [InlineData("+Tab -Tab", "Pass Pass")]
    [InlineData("+Ctrl +Tab -Tab -Ctrl", "Pass Pass Pass Pass")]
    [InlineData("+Ctrl +Alt +Tab -Tab -Alt -Ctrl", "Pass Pass Pass Pass Pass Pass")]
    [InlineData("+Alt +F4 -F4 -Alt", "Pass Pass Pass Pass")]
    [InlineData("+Alt +Esc -Esc -Alt", "Pass Pass Pass Pass")]
    public void EveryOtherShortcutStaysWithWindows(string moves, string answers) => Assert.Equal(answers, Type(moves));

    [Theory]
    [InlineData("+LWin +Tab -Tab -LWin", "Pass Tasks Swallow Pass")]
    [InlineData("+LWin +Tab -LWin -Tab", "Pass Tasks Pass Swallow")]
    [InlineData("+LWin +Ctrl +Tab -Tab -Ctrl -LWin", "Pass Pass Pass Pass Pass Pass")]
    public void WinAndTabOpenTheWindowsAndLeaveThemOpen(string moves, string answers) => Assert.Equal(answers, Type(moves));

    [Fact]
    public void AnAltThatCameUpUnheardDoesNotKeepTheKeys()
    {
        // The lock screen or an administrator's window had the keyboard when they came up.
        Assert.Equal("Pass Next missed missed", Type("+Alt +Tab (-Tab) (-Alt)"));
        Assert.Equal("Pass Pass Pass Pass", Type("+Left -Left +Enter -Enter"));
        Assert.Equal("Pass Next Swallow LetGo", Type("+Alt +Tab -Tab -Alt"));
    }

    [Fact]
    public void AShortcutThatWasNotAskedForStaysWithWindows()
    {
        _keys.AltTab = false;
        Assert.Equal("Pass Pass Pass Pass", Type("+Alt +Tab -Tab -Alt"));
        Assert.Equal("Pass Tasks Swallow Pass", Type("+LWin +Tab -Tab -LWin"));
        (_keys.AltTab, _keys.WinTab) = (true, false);
        Assert.Equal("Pass Pass Pass Pass", Type("+LWin +Tab -Tab -LWin"));
    }
}
