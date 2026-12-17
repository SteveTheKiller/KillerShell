using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

/// <summary>The touchpad is written as a whole, so quick switches must build on each other, not on the last read.</summary>
public sealed class TouchpadDraftTests
{
    private static readonly TouchpadState Read = new(10, Tap: true, TwoFingerTap: true, Natural: false, WithMouse: true);

    [Fact]
    public void ASecondSwitchBeforeWindowsAnswersKeepsTheFirst()
    {
        var draft = new TouchpadDraft();
        draft.Shown(Read);
        draft.Change(pad => pad with { Tap = false });
        var second = draft.Change(pad => pad with { Natural = true });
        Assert.Equal(Read with { Tap = false, Natural = true }, second);
    }

    [Fact]
    public void WhatWindowsSaysWinsOnceItAnswers()
    {
        var draft = new TouchpadDraft();
        draft.Shown(Read);
        draft.Change(pad => pad with { Tap = false });
        draft.Shown(Read with { Speed = 4 });   // another program changed it meanwhile
        Assert.Equal(Read with { Speed = 4, Natural = true }, draft.Change(pad => pad with { Natural = true }));
    }

    [Fact]
    public void WithNoTouchpadReadThereIsNothingToChange()
        => Assert.Null(new TouchpadDraft().Change(pad => pad with { Tap = false }));
}
