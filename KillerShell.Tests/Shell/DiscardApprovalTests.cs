using System.Collections.Generic;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

// An update asks about unsaved documents before the new version is prepared, which can take a minute, and the window
// stays open meanwhile. What the user agreed to lose then is not what they have typed since.
public sealed class DiscardApprovalTests
{
    private readonly Dictionary<string, object?> _unsaved = [];
    private readonly List<string> _asked = [];
    private readonly DiscardApproval<string> _approval = new();
    private bool _answer = true;

    private bool Confirm() => _approval.Confirm([.. _unsaved.Keys], tab => _unsaved[tab], tab => { _asked.Add(tab); return _answer; });

    [Fact]
    public void AnAnswerHoldsWhileTheDocumentStaysAsItWas()
    {
        _unsaved["notes"] = "one"; _unsaved["saved"] = null;
        Assert.True(Confirm());
        Assert.True(Confirm());
        Assert.Equal(["notes"], _asked);
    }

    [Fact]
    public void ADocumentChangedSinceIsAskedAboutAgainAndTheOthersAreNot()
    {
        _unsaved["notes"] = "one"; _unsaved["list"] = "one";
        Assert.True(Confirm());
        _asked.Clear();
        _unsaved["notes"] = "two"; _unsaved["new"] = "one";
        Assert.True(Confirm());
        Assert.Equal(["notes", "new"], _asked);
    }

    [Fact]
    public void ANoTakesBackEveryEarlierYes()
    {
        _unsaved["notes"] = "one";
        Assert.True(Confirm());
        _unsaved["list"] = "one"; _answer = false;
        Assert.False(Confirm());
        _asked.Clear(); _answer = true;
        Assert.True(Confirm());
        Assert.Equal(["notes", "list"], _asked);
    }

    [Fact]
    public void ACanceledExitForgetsTheAnswers()
    {
        _unsaved["notes"] = "one";
        Assert.True(Confirm());
        _approval.Forget();
        Assert.True(Confirm());
        Assert.Equal(["notes", "notes"], _asked);
    }
}
