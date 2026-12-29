using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Shell;

public sealed class CtrlAltChordTests
{
    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern System.IntPtr LoadKeyboardLayout(string pwszKLID, uint flags);

    [Fact]
    public void LayoutAltGrAnswerIsPerLayout()
    {
        Assert.True(new LayoutKeyTextProbe(LoadKeyboardLayout("00000407", 0)).HasAltGr());
        Assert.False(new LayoutKeyTextProbe(LoadKeyboardLayout("00000409", 0)).HasAltGr());
    }

    [Fact]
    public void AltGrLayerNeverRunsAPaneChord()
    {
        // Arrow keys give no character on an AltGr layout, so AltGr+Left is not text and
        // reaches the pane chords unless they refuse it themselves.
        Assert.False(CtrlAltChord.AllowsPaneChord(true, true, rightAltDown: true, layoutHasAltGr: true));
        var german = new LayoutKeyTextProbe(LoadKeyboardLayout("00000407", 0));
        Assert.False(CtrlAltChord.AllowsPaneChord(true, true, true, german.HasAltGr()));
    }

    [Fact]
    public void LeftCtrlAltAndLayoutsWithoutAltGrKeepTheirPaneChords()
    {
        Assert.True(CtrlAltChord.AllowsPaneChord(true, true, rightAltDown: false, layoutHasAltGr: true));
        var us = new LayoutKeyTextProbe(LoadKeyboardLayout("00000409", 0));
        Assert.True(CtrlAltChord.AllowsPaneChord(true, true, true, us.HasAltGr()));
        Assert.True(CtrlAltChord.AllowsPaneChord(true, false, true, true));
    }
}
