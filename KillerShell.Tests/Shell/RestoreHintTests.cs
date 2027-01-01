using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using KillerShell.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>The button that makes the window large says what it does now: Restore while the window fills the screen.</summary>
[Trait("Category", "Window")]
public sealed class RestoreHintTests
{
    [Fact]
    public Task TheButtonSaysRestoreWhileTheWindowIsMaximized() => RuntimeComponentProcess.Run(nameof(RestoreHintScenario));
}

public static class RestoreHintScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var button = (Button)window.FindName("MaximizeBtn");
        Says("Maximize");
        window.WindowState = WindowState.Maximized;
        Says("Restore");
        LocaleManager.Apply(Locale.De);
        Says("Wiederherstellen");
        window.WindowState = WindowState.Normal;
        Says("Maximieren");

        void Says(string words)
        {
            ShellWindowFixture.PumpUntil(() => Equals(button.ToolTip, words), diagnostic: () => button.ToolTip + ", wanted " + words);
            Assert.Equal(words, UIElementAutomationPeer.CreatePeerForElement(button).GetName());
        }
    }
}
