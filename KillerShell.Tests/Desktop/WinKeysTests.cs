using System.Collections.Generic;
using System.Linq;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What happens to the Windows key and to Win+R, told as the keys going down (+) and up (-).</summary>
public sealed class WinKeysTests
{
    private static readonly Dictionary<string, int> Keys = new()
    {
        ["LWin"] = 0x5B, ["RWin"] = 0x5C, ["R"] = 0x52, ["L"] = 0x4C, ["Ctrl"] = 0xA2, ["Shift"] = 0xA0, ["Alt"] = 0xA4, ["E"] = 0x45, ["Enter"] = 0x0D, ["V"] = 0x56,
    };

    private readonly HashSet<int> _down = [];
    private readonly WinKeys _keys;

    public WinKeysTests() => _keys = new WinKeys(_down.Contains) { Menu = true, Run = true };

    /// <summary>The answers to a string of key moves. A key's own move isn't in what Windows says is down until after.
    /// A move in brackets is one that nothing here got to hear of.</summary>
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
    [InlineData("+LWin -LWin", "Pass Menu")]
    [InlineData("+RWin -RWin", "Pass Menu")]
    [InlineData("+LWin +LWin +LWin -LWin", "Pass Pass Pass Menu")]   // held down, it repeats
    [InlineData("+LWin +L -L -LWin", "Pass Pass Pass Pass")]
    [InlineData("+Ctrl +LWin -LWin -Ctrl", "Pass Pass Pass Pass")]
    [InlineData("+LWin +Shift -Shift -LWin", "Pass Pass Pass Pass")]
    [InlineData("+LWin +RWin -RWin -LWin", "Pass Pass Pass Pass")]
    [InlineData("+R -R", "Pass Pass")]
    public void OnlyTheWindowsKeyByItselfOpensTheMenu(string moves, string answers) => Assert.Equal(answers, Type(moves));

    [Theory]
    [InlineData("+LWin +R -R -LWin", "Pass Run Swallow Pass")]
    [InlineData("+LWin +R -LWin -R", "Pass Run Pass Swallow")]
    [InlineData("+LWin +R +R +R -R -LWin", "Pass Run Swallow Swallow Swallow Pass")]   // held down, it opens one
    [InlineData("+LWin +R -LWin +R +R -R +R -R", "Pass Run Pass Swallow Swallow Swallow Pass Pass")]   // R held longest types nothing
    [InlineData("+LWin +R -R +R -R -LWin", "Pass Run Swallow Run Swallow Pass")]
    [InlineData("+LWin +Shift +R -R -Shift -LWin", "Pass Pass Pass Pass Pass Pass")]   // another shortcut
    [InlineData("+Ctrl +LWin +R -R -LWin -Ctrl", "Pass Pass Pass Pass Pass Pass")]
    [InlineData("+Alt +LWin +R -R -LWin -Alt", "Pass Pass Pass Pass Pass Pass")]
    public void OnlyWinAndROpenTheRunBox(string moves, string answers) => Assert.Equal(answers, Type(moves));

    [Theory]
    [InlineData("+LWin +E -E -LWin", "Pass Files Swallow Pass")]
    [InlineData("+LWin +Enter +Enter -Enter -LWin", "Pass Terminal Swallow Swallow Pass")]
    [InlineData("+LWin +E +R -E -R -LWin", "Pass Files Run Swallow Swallow Pass")]   // each key is let go of by itself
    [InlineData("+E -E +Enter -Enter", "Pass Pass Pass Pass")]
    [InlineData("+Ctrl +LWin +Enter -Enter -LWin -Ctrl", "Pass Pass Pass Pass Pass Pass")]   // Narrator's
    public void WinAndEOrEnterOpenFilesOrATerminal(string moves, string answers)
    {
        _keys.Apps = true;
        Assert.Equal(answers, Type(moves));
    }

    [Fact]
    public void WinAndEStayWithWindowsUntilAskedFor() => Assert.Equal("Pass Pass Pass Pass", Type("+LWin +E -E -LWin"));

    [Theory]
    [InlineData("+LWin +V -V -LWin", "Pass Clipboard Swallow Pass")]
    [InlineData("+RWin +V +V +V -V -RWin", "Pass Clipboard Swallow Swallow Swallow Pass")]   // held down, it opens once
    [InlineData("+LWin +V -LWin +V -V", "Pass Clipboard Pass Swallow Swallow")]   // and types no v into the search box
    [InlineData("+LWin +V -V +V -V -LWin", "Pass Clipboard Swallow Clipboard Swallow Pass")]
    [InlineData("+LWin +Alt +V -V -Alt -LWin", "Pass Pass Pass Pass Pass Pass")]   // the shortcut it always has
    [InlineData("+Ctrl +LWin +V -V -LWin -Ctrl", "Pass Pass Pass Pass Pass Pass")]
    [InlineData("+LWin +Shift +V -V -Shift -LWin", "Pass Pass Pass Pass Pass Pass")]
    [InlineData("+Ctrl +V -V -Ctrl +V -V", "Pass Pass Pass Pass Pass Pass")]
    public void WinAndVOpenTheClipboardHistory(string moves, string answers)
    {
        _keys.Clipboard = true;
        Assert.Equal(answers, Type(moves));
    }

    [Fact]
    public void WinAndVStayWithWindowsUntilAskedFor() => Assert.Equal("Pass Pass Pass Pass", Type("+LWin +V -V -LWin"));

    [Fact]
    public void WhatHappenedOnTheLockScreenIsForgotten()
    {
        // Win+L, and both keys come up where no program can hear them.
        Assert.Equal("Pass Pass missed missed", Type("+LWin +L (-L) (-LWin)"));
        Assert.Equal("Pass Menu", Type("+LWin -LWin"));
        Assert.Equal("Pass Run missed missed", Type("+LWin +R (-R) (-LWin)"));
        Assert.Equal("Pass Run Swallow Pass", Type("+LWin +R -R -LWin"));
    }

    [Fact]
    public void AKeyThatWasNotAskedForStaysWithWindows()
    {
        _keys.Menu = false;
        Assert.Equal("Pass Pass", Type("+LWin -LWin"));
        Assert.Equal("Pass Run Swallow Pass", Type("+LWin +R -R -LWin"));
        (_keys.Menu, _keys.Run) = (true, false);
        Assert.Equal("Pass Pass Pass Pass", Type("+LWin +R -R -LWin"));
        Assert.Equal("Pass Menu", Type("+LWin -LWin"));
    }
}
