using System;
using System.Collections.Generic;
using KillerShell.Desktop;
using Xunit;

namespace KillerShell.Tests.Desktop;

/// <summary>Hiding the Windows taskbar and putting it back, against an Explorer that is not real: one that can be
/// missing, restart, refuse, and forget what it was told when it crashes.</summary>
public sealed class WindowsTaskbarTests
{
    private const int AutoHide = 1, Plain = 0, OnTop = 2;

    private sealed class Explorer
    {
        internal int State, Saved, Writes, Saves;
        internal long Id = 1;
        internal bool Running = true, Listens = true, KeepsSettings = true, Away, Slid;
        private bool _clear;
        internal readonly Dictionary<string, string> Settings = [];

        internal WindowsTaskbar Taskbar() => new(
            () => Running ? State : null,
            Set,
            () => Running ? Id : 0,
            name => Settings.TryGetValue(name, out string value) ? value : null,
            (name, value) => { Saves++; if (KeepsSettings) Settings[name] = value; },
            view => { if (Running) (Away, _clear) = (view == TaskbarView.Gone, view == TaskbarView.Clear); },
            waitMilliseconds: 30);

        /// <summary>When auto-hide changes, Windows shows a hidden taskbar too and slides it, for everyone to see unless it is see-through.</summary>
        private void Set(int state)
        {
            Writes++;
            if (!Running || !Listens) return;
            if (((State ^ state) & AutoHide) != 0 && !_clear) Slid = true;
            State = state;
        }

        /// <summary>Windows writes the state down only when Explorer closes cleanly.</summary>
        internal void Restart(bool cleanly)
        {
            if (cleanly) Saved = State;
            State = Saved;
            Away = false;   // a new one always shows its taskbar
            Id++;
        }
    }

    [Theory]
    [InlineData(Plain)]
    [InlineData(AutoHide)]      // the user's own choice, which nothing is recorded for
    public void ItIsNotOnTheScreenAtAllUntilItIsPutBack(int original)
    {
        var explorer = new Explorer { State = original };
        explorer.Taskbar().Hide();
        Assert.True(explorer.Away);
        // Another process, after a crash.
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal((false, original), (explorer.Away, explorer.State));
    }

    [Fact]
    public void AKillBeforeItIsSolidAgainIsFinishedByTheNextRestore()
    {
        var settings = new Dictionary<string, string> { [WindowsTaskbar.Gone] = "1" };
        int solid = 0;
        bool killed = true;
        WindowsTaskbar Taskbar() => new(() => Plain, _ => { }, () => 1,
            name => settings.TryGetValue(name, out string value) ? value : null, (name, value) => settings[name] = value,
            view =>
            {
                if (view != TaskbarView.Back) return;
                if (killed) throw new InvalidOperationException("killed");
                solid++;
            });

        Assert.Throws<InvalidOperationException>(() => Taskbar().Restore());
        killed = false;
        Assert.True(Taskbar().Restore());
        Assert.Equal(1, solid);
    }

    [Fact]
    public void NobodySeesItSlideAwayOrBack()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        Assert.Equal((AutoHide, false), (explorer.State, explorer.Slid));
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal((Plain, false, false), (explorer.State, explorer.Away, explorer.Slid));
    }

    [Fact]
    public void ANewExplorerLosesItsTaskbarToo()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Restart(cleanly: false);
        explorer.Taskbar().Hide();
        Assert.True(explorer.Away);
    }

    [Fact]
    public void ItIsBackOnTheScreenEvenWhenWindowsIgnoresTheRest()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Listens = false;
        Assert.False(explorer.Taskbar().Restore());
        Assert.False(explorer.Away);
    }

    [Fact]
    public void AskedForByHandItComesBackOnTheScreenWithNoRecordLeft()
    {
        var explorer = new Explorer { Away = true };
        Assert.True(explorer.Taskbar().ShowAnyway());
        Assert.False(explorer.Away);
    }

    // Two screens side by side, and one below the first. On auto-hide most of a taskbar lies past its own screen's
    // edge, on whatever is there, and only a sliver is still on its own.
    [Theory]
    [InlineData(0, 1032, 1920, 1080, 0)]        // in view
    [InlineData(0, 1078, 1920, 1126, 0)]        // slid away, onto the screen below
    [InlineData(1920, 1078, 3840, 1126, 1)]     // slid away, with nothing below
    [InlineData(0, 2158, 1920, 2206, 2)]
    [InlineData(1918, 0, 1966, 1080, 0)]        // upright on the right edge, onto the screen beside it
    public void ATaskbarBelongsToTheScreenItSlidesOutOn(int left, int top, int right, int bottom, int expected)
    {
        DesktopNative.Rect[] screens = [Rect(0, 0, 1920, 1080), Rect(1920, 0, 3840, 1080), Rect(0, 1080, 1920, 2160)];
        Assert.Equal(expected, WindowsTaskbarWindows.ScreenOf(Rect(left, top, right, bottom), screens));
    }

    private static DesktopNative.Rect Rect(int left, int top, int right, int bottom) => new() { Left = left, Top = top, Right = right, Bottom = bottom };

    [Theory]
    [InlineData(Plain)]
    [InlineData(OnTop)]
    public void ItGoesBackToExactlyWhatItWas(int original)
    {
        var explorer = new Explorer { State = original };
        explorer.Taskbar().Hide();
        Assert.Equal(original | AutoHide, explorer.State);
        // Another process, after a crash: all it has is what was saved.
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(original, explorer.State);
    }

    [Fact]
    public void HidingTwiceStillRemembersTheFirstState()
    {
        var explorer = new Explorer { State = OnTop };
        explorer.Taskbar().Hide();
        // The bar looks again whenever a setting is written, so a second look that wrote one would never end.
        int saves = explorer.Saves;
        explorer.Taskbar().Hide();
        Assert.Equal(saves, explorer.Saves);
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(OnTop, explorer.State);
        saves = explorer.Saves;
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(saves, explorer.Saves);
    }

    [Fact]
    public void AutoHideTheUserAlreadyHadIsLeftAlone()
    {
        var explorer = new Explorer { State = AutoHide };
        explorer.Taskbar().Hide();
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal((AutoHide, 0), (explorer.State, explorer.Writes));
    }

    [Fact]
    public void NothingIsHiddenThatCouldNotBePutBack()
    {
        var explorer = new Explorer { KeepsSettings = false };
        explorer.Taskbar().Hide();
        Assert.Equal((Plain, 0), (explorer.State, explorer.Writes));
    }

    [Fact]
    public void WithExplorerGoneTheRestoreWaitsForTheNextTry()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Running = false;
        Assert.False(explorer.Taskbar().Restore());
        explorer.Running = true;
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(Plain, explorer.State);
    }

    [Fact]
    public void ARestoreWindowsIgnoredIsTriedAgain()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Listens = false;
        Assert.False(explorer.Taskbar().Restore());
        explorer.Listens = true;
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(Plain, explorer.State);
    }

    [Fact]
    public void ItHidesAgainWhenExplorerComesBackWithoutIt()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Restart(cleanly: false);
        Assert.Equal(Plain, explorer.State);
        explorer.Taskbar().Hide();
        Assert.Equal(AutoHide, explorer.State);
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(Plain, explorer.State);
    }

    [Fact]
    public void AnExplorerCrashAfterTheRestoreDoesNotBringTheHidingBack()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Restart(cleanly: true);    // hidden is now what Windows has written down
        explorer.Taskbar().Restore();
        explorer.Restart(cleanly: false);
        Assert.Equal(AutoHide, explorer.State);
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(Plain, explorer.State);
    }

    [Fact]
    public void ThatLeftoverIsNotMistakenForTheUsersOwnChoice()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Restart(cleanly: true);
        explorer.Taskbar().Restore();
        explorer.Restart(cleanly: false);
        explorer.Taskbar().Hide();
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(Plain, explorer.State);
    }

    [Fact]
    public void AutoHideChosenInWindowsAfterTheRestoreStays()
    {
        var explorer = new Explorer();
        explorer.Taskbar().Hide();
        explorer.Taskbar().Restore();
        explorer.State = AutoHide;          // the user, in Windows Settings
        Assert.True(explorer.Taskbar().Restore());
        explorer.Taskbar().Hide();
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(AutoHide, explorer.State);
    }

    [Fact]
    public void AskedForByHandItShowsTheTaskbarWithNoRecordLeft()
    {
        var explorer = new Explorer { State = AutoHide | OnTop };
        Assert.True(explorer.Taskbar().ShowAnyway());
        Assert.Equal(OnTop, explorer.State);
    }

    [Theory]
    [InlineData("nonsense")]
    [InlineData("hidden:")]
    [InlineData("restored:1")]
    public void ADamagedRecordChangesNothing(string record)
    {
        var explorer = new Explorer { State = AutoHide };
        explorer.Settings[WindowsTaskbar.Record] = record;
        Assert.True(explorer.Taskbar().Restore());
        Assert.Equal(AutoHide, explorer.State);
    }

    // It sits on the main monitor. With no bar of ours there, hiding it would leave that monitor with none.
    [Theory]
    [InlineData("1", "main", true)]
    [InlineData("1", "main|side", true)]
    [InlineData("1", "side", false)]
    [InlineData("1", null, false)]      // until one is chosen, the main monitor is left to Windows
    [InlineData("0", "main", false)]
    [InlineData(null, "main", false)]
    public void ItHidesOnlyWhileABarStandsInForIt(string? setting, string? screens, bool wanted)
    {
        DesktopNative.Screen[] both = [Screen("main", true), Screen("side", false)];
        Assert.Equal(wanted, WindowsTaskbar.Wanted(setting, both, screens));
    }

    [Fact]
    public void WithOneMonitorTheBarIsAlwaysOnIt()
        => Assert.True(WindowsTaskbar.Wanted("1", [Screen("main", true)], null));

    private static DesktopNative.Screen Screen(string id, bool main) => new(default, @"\\.\DISPLAY1", id, default, default, main);

    [Fact]
    public void ClearAllDataKeepsTheWayBack()
        => Assert.True(App.SurvivesClearAllData(WindowsTaskbar.Record) && App.SurvivesClearAllData(WindowsTaskbar.Gone));
}
