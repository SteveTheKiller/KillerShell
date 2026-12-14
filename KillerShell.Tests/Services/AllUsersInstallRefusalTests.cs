using Xunit;

namespace KillerShell.Tests.Services;

public sealed class AllUsersInstallRefusalTests
{
    private static string? Refusal(bool signed, int exitCode) => App.AllUsersInstallRefusal(signed, exitCode, key => "<" + key + ">");

    // The elevated copy refuses an unsigned exe with 1625, for which Windows' own text is
    // "This installation is forbidden by system policy", and no policy is involved.
    [Theory]
    [InlineData(0)]
    [InlineData(1625)]
    public void AnUnsignedCopyIsToldItIsNotSigned(int exitCode)
        => Assert.Equal("<Str_Dlg_UnsignedAllUsers>", Refusal(signed: false, exitCode));

    [Fact]
    public void ASignedCopyThatIsRefusedIsNotToldItIsUnsigned()
        => Assert.Equal("<Str_About_UpdateHelperRefused>", Refusal(signed: true, 1625));

    [Theory]
    [InlineData(0)]
    [InlineData(5)]
    [InlineData(1618)]
    public void NothingElseIsARefusal(int exitCode) => Assert.Null(Refusal(signed: true, exitCode));
}
