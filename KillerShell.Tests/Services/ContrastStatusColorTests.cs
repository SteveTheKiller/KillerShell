using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows.Media;
using KillerFamily.Accessibility;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>With a Windows contrast theme on, the marks for "fine" and "look here" take that theme's text color.</summary>
public sealed class ContrastStatusColorTests
{
    [Fact]
    public Task TheGreenAndTheAmberMarkTakeTheTextColor() => RuntimeComponentProcess.Run(nameof(ContrastStatusColorScenario));
}

public static class ContrastStatusColorScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        RuntimeHelpers.RunClassConstructor(typeof(App).TypeHandle);   // it names the colors only KillerShell has
        HighContrastResources.Refresh(true, Brushes.White, Brushes.Black, Brushes.Navy, Brushes.Yellow);
        Assert.Same(Brushes.Black, app.FindResource("OkBrush"));
        Assert.Same(Brushes.Black, app.FindResource("WarnBrush"));
        HighContrastResources.Refresh(false, Brushes.White, Brushes.Black, Brushes.Navy, Brushes.Yellow);
        Assert.NotSame(Brushes.Black, app.FindResource("OkBrush"));
        app.Shutdown();
    }
}
