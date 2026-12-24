using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>What Settings, Clear all Data and an uninstall do to the clipboard history, with a folder, settings and a taskbar
/// made for the test.</summary>
public sealed class ClipboardSwitchTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "switch-clip-" + Guid.NewGuid().ToString("N"));
    private readonly Dictionary<string, string> _settings = [];
    private readonly List<string> _steps = [];
    private DateTime _now = new(2026, 12, 24, 9, 0, 0, DateTimeKind.Utc);
    private bool _barRuns, _allowed = true;

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
    }

    private ClipSettings Settings => new(name => _settings.TryGetValue(name, out var value) ? value : null, () => _allowed);

    private ClipboardSwitch Made => new(_folder, Settings, (name, value) => { _steps.Add($"{name}={value} with {Files}"); _settings[name] = value; }, () => _now,
        new ClipboardBar(() => _barRuns, () => _barRuns, () => _steps.Add($"told with {Files}"), held => held));

    private int Files => Directory.Exists(_folder) ? Directory.GetFiles(_folder).Length : 0;

    private ClipboardHistory Copy(params string[] texts)
    {
        var history = new ClipboardHistory(_folder, Settings, () => _now);
        foreach (string text in texts) history.Add(new ClipContent(text));
        return history;
    }

    // The taskbar is told last, so it can't write again what was just deleted.
    [Fact]
    public void TurningItOffSavesThatThenDeletesThenTellsTheTaskbar()
    {
        var history = Copy("one", "two");
        history.Pin(history.Entries[0].Id, true);
        Made.Turn(false);
        Assert.Equal(["ClipboardHistory=0 with 2", "told with 0"], _steps);
        Assert.False(Made.Read().On);
        _steps.Clear();
        Made.Turn(true);
        Assert.Equal(["ClipboardHistory=1 with 0"], _steps);
        Assert.True(Made.Read().On);
    }

    [Fact]
    public void ClearingTakesThePinsToo()
    {
        var history = Copy("one", "two");
        history.Pin(history.Entries[0].Id, true);
        Made.Clear();
        Assert.Equal(["told with 0"], _steps);
        Assert.True(Made.Read().On);
    }

    [Fact]
    public void AShorterTimeIsTheTaskbarsToFollowWhileItRuns()
    {
        Copy("old");
        _now += TimeSpan.FromDays(2);
        Copy("new");
        _barRuns = true;   // it still has in memory what "until restart" takes off the disk
        Made.KeepFor(ClipKeep.Restart);
        Assert.Equal(("restart", 2), (_settings[ClipSettings.KeepSetting], Files));

        _barRuns = false;
        Made.KeepFor(ClipKeep.Day);
        Assert.Equal(("1", 1), (_settings[ClipSettings.KeepSetting], Files));
        Made.KeepFor(ClipKeep.Restart);
        Assert.Equal(0, Files);
    }

    [Fact]
    public void WhatIsTooOldGoesAtAStartOfKillerShell()
    {
        Copy("old");
        _now += TimeSpan.FromDays(8);
        _barRuns = true;   // which does it itself
        Made.Sweep();
        Assert.Equal(1, Files);
        _barRuns = false;
        Made.Sweep();
        Assert.Equal(0, Files);
    }

    [Fact]
    public void ItSaysHowThingsStand()
    {
        Assert.Equal(new ClipboardState(Allowed: true, On: true, ClipKeep.Week, Remote: false, WinV: false, BarIsOn: false, ShortcutWorks: false), Made.Read());
        _barRuns = true;
        Assert.True(Made.Read() is { BarIsOn: true, ShortcutWorks: true });
        Made.TakeRemote(true);
        Made.KeepFor(ClipKeep.Cleared);
        Assert.True(Made.Read() is { Remote: true, Keep: ClipKeep.Cleared });
        Made.TakeRemote(false);
        Assert.False(Made.Read().Remote);
        Made.TakeWinV(true);
        Assert.True(Settings.WinV && Made.Read() is { WinV: true, ShortcutWorks: true });
        Made.TakeWinV(false);
        Assert.False(Made.Read().WinV);
        _allowed = false;
        Assert.True(Made.Read() is { Allowed: false, On: false, ShortcutWorks: false });
    }

    // Everything saved goes with Clear all Data. Without this one it would start keeping copies again, and nobody asked for that.
    [Fact]
    public void ClearAllDataLeavesItOff()
    {
        Assert.True(App.SurvivesClearAllData(ClipSettings.Setting));
        foreach (string other in new[] { ClipSettings.KeepSetting, ClipSettings.RemoteSetting, ClipSettings.WinVSetting, ClipboardCard.SeenSetting }) Assert.False(App.SurvivesClearAllData(other));
    }
}
