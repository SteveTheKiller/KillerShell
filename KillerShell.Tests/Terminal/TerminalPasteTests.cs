using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class TerminalPasteTests
{
    private const string Esc = "\x1b";

    [Fact]
    public void PastedEndMarkerCannotCloseBracketedPaste()
    {
        string sent = TerminalControl.PasteBytes("echo hi" + Esc + "[201~calc.exe\r\n", bracketed: true);

        Assert.Equal(Esc + "[200~echo hi[201~calc.exe\r" + Esc + "[201~", sent);
    }

    [Fact]
    public void ControlCharactersAreDroppedButTabAndLineBreaksStay()
    {
        string sent = TerminalControl.PasteBytes("a\tb\u0007c\u0003d\r\ne\nf\u007f", bracketed: false);

        Assert.Equal("a\tbcd\re\rf", sent);
    }

    [Fact]
    public void EightBitCsiIsDropped()
    {
        string sent = TerminalControl.PasteBytes("x\u009b201~y", bracketed: false);

        Assert.Equal("x201~y", sent);
    }
}
