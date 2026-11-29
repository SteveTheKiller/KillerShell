using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The theme and language flyouts are ContextMenus with their own card template. A theme switch
// never reached the parts of that template, so the card kept the color of the first theme it
// was opened under: picking Dark from 98SE left Dark's white text on 98SE's gray card.
[Trait("Category", "Window")]
public sealed class FlyoutCardThemeTests
{
    [Fact]
    public Task FlyoutCardsFollowEveryThemeSwitch() => RuntimeComponentProcess.Run(nameof(FlyoutCardThemeScenario));
}

public static class FlyoutCardThemeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        foreach (var name in new[] { "ThemeFlyout", "LangMenu" })
        {
            var menu = (ContextMenu)window.FindName(name);
            ThemeManager.Apply(Theme.SE98);
            Open(menu);
            AssertCardMatches(menu, name + " opened on 98SE");

            ThemeManager.Apply(Theme.Dark);
            AssertCardMatches(menu, name + " open, 98SE to Dark");

            ThemeManager.Apply(Theme.SE98);
            AssertCardMatches(menu, name + " open, Dark to 98SE");

            Close(menu);
            ThemeManager.Apply(Theme.Light);
            Open(menu);
            AssertCardMatches(menu, name + " switched to Light while closed");
            Close(menu);
        }
    }

    private static void Open(ContextMenu menu)
    {
        menu.IsOpen = true;
        ShellWindowFixture.PumpUntil(() => menu.IsOpen && menu.ActualHeight > 0);
    }

    private static void Close(ContextMenu menu)
    {
        menu.IsOpen = false;
        ShellWindowFixture.PumpUntil(() => !menu.IsOpen);
    }

    private static void AssertCardMatches(ContextMenu menu, string when)
    {
        menu.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new System.Action(() => menu.UpdateLayout()));
        var cardStyle = Application.Current.FindResource("FlyoutCard");
        var card = Find(menu, b => b.Style == cardStyle);
        Assert.True(card is not null, when + ": no FlyoutCard in the menu");
        var expected = (SolidColorBrush)Application.Current.FindResource("MenuBackgroundBrush");
        var actual = Assert.IsAssignableFrom<SolidColorBrush>(card!.Background);
        Assert.True(expected.Color == actual.Color, $"{when}: card is {actual.Color}, theme menu background is {expected.Color}");
    }

    private static Border? Find(DependencyObject root, System.Func<Border, bool> match)
    {
        if (root is Border b && match(b)) return b;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            if (Find(VisualTreeHelper.GetChild(root, i), match) is { } hit) return hit;
        return null;
    }
}
