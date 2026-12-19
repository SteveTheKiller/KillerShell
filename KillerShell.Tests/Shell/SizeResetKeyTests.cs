using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Input;
using KillerShell.Controls;
using Xunit;

namespace KillerShell.Tests.Terminal;

// Windows takes the key-down of Ctrl+Shift+0 for its input language switch, so only the key-up arrives.
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class SizeResetKeyTests
{
    [Fact]
    public Task CtrlShiftZeroResetsTheAppSizeFromItsKeyUp()
        => RuntimeComponentProcess.Run(nameof(SizeResetKeyScenario));
}

public static class SizeResetKeyScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var list = ((FilePane)window.FindName("LeftPane")).ResultsList;
        var scale = window.GetType().GetField("_appScale", BindingFlags.Instance | BindingFlags.NonPublic)!;
        double Size() => (double)scale.GetValue(window)!;
        int[] chord = [ReviewKeys.Control, ReviewKeys.LeftControl, ReviewKeys.Shift, ReviewKeys.LeftShift];

        window.ApplyAppScale(1.2);
        ReviewKeys.Raise(list, Key.D0, Keyboard.PreviewKeyUpEvent, ReviewKeys.Control, ReviewKeys.LeftControl);
        Assert.Equal(1.2, Size());

        ReviewKeys.Raise(list, Key.D0, Keyboard.PreviewKeyUpEvent, chord);
        Assert.Equal(1, Size());

        // Where Windows does send the key-down, its key-up does nothing more.
        ReviewKeys.Raise(list, Key.D0, chord);
        window.ApplyAppScale(1.2);
        ReviewKeys.Raise(list, Key.D0, Keyboard.PreviewKeyUpEvent, chord);
        Assert.Equal(1.2, Size());
    }
}
