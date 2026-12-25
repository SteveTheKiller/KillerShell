using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Tools;

/// <summary>The Wi-Fi list keeps itself current unless a password is being typed.</summary>
public sealed class WifiTickTests
{
    [Fact]
    public void WithNoPasswordBoxTheListRefreshes()
        => Assert.Equal((true, (string?)null), WifiPage.OnTick(null, typing: false));

    [Fact]
    public void APasswordBeingTypedIsLeftAlone()
        => Assert.Equal((false, (string?)"Cafe"), WifiPage.OnTick("Cafe", typing: true));

    // The sections change places when the connection does, and moving Wi-Fi took the box with it.
    [Theory]
    [InlineData(null, true, true)]
    [InlineData("Cafe", true, false)]
    [InlineData("Cafe", false, true)]   // turned off meanwhile
    [InlineData("Cafe", null, true)]    // no adapter anymore
    public void ThePageStaysInItsPlaceWhileAPasswordIsAskedFor(string? asking, bool? on, bool moves)
        => Assert.Equal(moves, WifiPage.MayMove(asking, on));

    [Fact]
    public void APasswordBoxLeftBehindClosesAndTheListRefreshes()
        => Assert.Equal((true, (string?)null), WifiPage.OnTick("Cafe", typing: false));
}
