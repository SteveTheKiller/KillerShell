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
        internal bool Running = true, Listens = true, KeepsSettings = true;
        internal readonly Dictionary<string, string> Settings = [];

        internal WindowsTaskbar Taskbar() => new(
            () => Running ? State : null,
            state => { Writes++; if (Running && Listens) State = state; },
            () => Running ? Id : 0,
            name => Settings.TryGetValue(name, out string value) ? value : null,
            (name, value) => { Saves++; if (KeepsSettings) Settings[name] = value; },
            waitMilliseconds: 30);

        /// <summary>Windows writes the state down only when Explorer closes cleanly.</summary>
        internal void Restart(bool cleanly)
        {
            if (cleanly) Saved = State;
            State = Saved;
            Id++;
        }
    }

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
    public void ClearAllDataKeepsTheWayBack() => Assert.True(App.SurvivesClearAllData(WindowsTaskbar.Record));
}
