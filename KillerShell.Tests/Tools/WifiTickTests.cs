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

    [Fact]
    public void APasswordBoxLeftBehindClosesAndTheListRefreshes()
        => Assert.Equal((true, (string?)null), WifiPage.OnTick("Cafe", typing: false));
}
