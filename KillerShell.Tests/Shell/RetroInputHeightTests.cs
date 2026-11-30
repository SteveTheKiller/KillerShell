using System;
using System.Threading.Tasks;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// A Win98 dropdown is 21 to 22px with about 2px over and under its text. The sort dropdown stood 24px on
// 98SE, a hand-set height that left too much room around "modified"; it takes the compact field height
// there, like the file dialog's type list, and keeps 24 on every other theme.
[Trait("Category", "Window")]
public sealed class RetroInputHeightTests
{
    [Fact]
    public Task TheSortDropdownStandsAtTheWin98Height()
        => RuntimeComponentProcess.Run(nameof(RetroInputHeightScenario));
}

public static class RetroInputHeightScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var pane = fixture.Window.Pane;

        foreach (var (theme, height) in new[] { (Theme.SE98, 22.0), (Theme.Dark, 24.0), (Theme.SE98, 22.0) })
        {
            ThemeManager.Apply(theme);
            for (int pass = 0; pass < 3; pass++)
                pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new Action(() => pane.UpdateLayout()));
            Assert.True(pane.SortChoice.IsVisible, $"{theme}: the sort dropdown is not shown");
            Assert.True(Math.Abs(pane.SortChoice.ActualHeight - height) < 0.01,
                $"{theme}: the sort dropdown is {pane.SortChoice.ActualHeight}px, not {height}");
        }
    }
}
