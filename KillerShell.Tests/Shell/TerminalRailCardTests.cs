using System.Threading.Tasks;
using System.Windows;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>The terminal button's card keeps the two profile tiles together on a row of their own.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TerminalRailCardTests
{
    [Fact]
    public Task ProfileTilesShareTheLastRow()
        => RuntimeComponentProcess.Run(nameof(TerminalRailCardScenario), 60000);
}

public static class TerminalRailCardScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var menu = window.TerminalRailBtn.ContextMenu;
        window.FillTerminalRailCard(menu);
        menu.PlacementTarget = window;
        menu.IsOpen = true;
        Views.Pump(500);

        double Row(string id) => Views.Tile(menu, id).TranslatePoint(new Point(0, 0), menu).Y;
        Assert.Equal(Row("profile"), Row("manage"), 1);
        Assert.Equal(Row("psadmin"), Row("cmdadmin"), 1);
        Assert.True(Row("profile") > Row("psadmin") + 1, "The profile tiles sit on the admin shells' row.");
        Views.Save(menu, "terminal-rail-card");
        menu.IsOpen = false;
    }
}
