using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>Esc closes the card over the window, and what is behind the card waits for the next press.</summary>
[Trait("Category", "Window")]
public sealed class CardEscapeTests
{
    [Fact]
    public Task EscClosesTheCardInFront() => RuntimeComponentProcess.Run(nameof(CardEscapeScenario));
}

public static class CardEscapeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        Anim.Enabled = false;
        var filter = ((FilePane)window.FindName("LeftPane")).ResultFilterBar;
        var fonts = (FrameworkElement)window.FindName("FontsOverlay");
        var about = (FrameworkElement)window.FindName("AboutOverlay");
        var keys = (FrameworkElement)window.FindName("ShortcutsOverlay");

        filter.Visibility = Visibility.Visible;
        ShellWindowFixture.Click(window, "FontsRowBtn");
        Assert.True(fonts.IsVisible);
        window.UpdateLayout();

        // An open list of fonts is in front of its card and closes by itself.
        var fontList = (ComboBox)window.FindName("FontAppCombo");
        ShellWindowFixture.PumpUntil(() => fontList.IsLoaded);   // before that it can't open
        fontList.IsDropDownOpen = true;
        Assert.True(fontList.IsDropDownOpen, "The list of fonts didn't stay open.");
        Assert.False(Esc(fontList), "The window took Esc from the open list of fonts.");
        Assert.True(fonts.IsVisible);
        fontList.IsDropDownOpen = false;

        Closes(fonts, "Fonts");
        PaneKeyboardScenario.Raise(window, Key.F12, ModifierKeys.None);
        Closes(about, "About");
        PaneKeyboardScenario.Raise(window, Key.F1, ModifierKeys.None);
        Closes(keys, "the shortcuts");

        Assert.True(Esc(window));
        Assert.False(filter.IsVisible);

        void Closes(FrameworkElement card, string name)
        {
            Assert.True(card.IsVisible, name + " didn't open.");
            Assert.True(Esc(window), "Nothing took Esc over " + name + ".");
            Assert.False(card.IsVisible, "Esc left " + name + " open.");
            Assert.True(filter.IsVisible, "Esc closed the filter bar behind " + name + ".");
        }
        static bool Esc(UIElement on) => PaneKeyboardScenario.Raise(on, Key.Escape, ModifierKeys.None).Handled;
    }
}
