using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using KillerShell.Models;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// Tabs move both ways between a pane's strip and its overflow list. A row dragged out of the list
// lands in the strip where it is dropped and becomes the active tab; a strip tab dropped on the
// chevron goes into the list, and if it was active its neighbor takes over. Drop slots count only
// the tabs the strip shows: dividing the strip by every tab put the caret in the wrong place once
// some of them were in the list.
[Trait("Category", "Window")]
public sealed class TabOverflowDragTests
{
    [Fact]
    public Task AnOverflowTabDroppedOnTheStripLandsWhereItWasDropped()
        => RuntimeComponentProcess.Run(nameof(OverflowToStripScenario));

    [Fact]
    public Task AStripTabDroppedOnTheChevronGoesIntoTheList()
        => RuntimeComponentProcess.Run(nameof(StripToOverflowScenario));

    [Fact]
    public Task DropSlotsCountOnlyTheTabsTheStripShows()
        => RuntimeComponentProcess.Run(nameof(OverflowDropSlotScenario));
}

internal static class OverflowDragSetup
{
    public static FilePane Crowded(ShellWindowFixture fixture)
    {
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        window.Width = 800;
        window.FocusPane(pane);
        for (int i = 0; i < 12; i++)
        {
            int expected = pane.Tabs.Count + 1;
            ((IInvokeProvider)UIElementAutomationPeer.CreatePeerForElement(pane.NewTabBtn)
                .GetPattern(PatternInterface.Invoke)).Invoke();
            ShellWindowFixture.PumpUntil(() => pane.Tabs.Count == expected);
        }
        for (int i = 0; i < pane.Tabs.Count; i++) pane.Tabs[i].Title = "Tab " + i;
        ShellWindowFixture.PumpUntil(() => pane.TabOverflowBtn.IsVisible && pane.Tabs.Count(t => !t.IsStripVisible) >= 2);
        Settle(pane);
        return pane;
    }

    public static void Settle(FilePane pane)
    {
        for (int pass = 0; pass < 3; pass++)
            pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Background, new System.Action(() => pane.UpdateLayout()));
    }

    public static SearchTab[] Visible(FilePane pane) => pane.Tabs.Where(t => t.IsStripVisible).ToArray();

    public static Rect StripBox(FilePane pane, SearchTab tab)
    {
        var c = (FrameworkElement)pane.TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
        return c.TransformToAncestor(pane.TabStrip).TransformBounds(new Rect(c.RenderSize));
    }
}

public static class OverflowToStripScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = OverflowDragSetup.Crowded(fixture);
        var before = OverflowDragSetup.Visible(pane);
        int hiddenBefore = pane.Tabs.Count(t => !t.IsStripVisible);
        var moving = pane.Tabs.First(t => !t.IsStripVisible);

        // Dropped on the left half of the second strip tab: it lands between the first and second.
        Rect second = OverflowDragSetup.StripBox(pane, before[1]);
        window.DropOverflowTabOnStrip(pane, moving, new Point(second.Left + 4, second.Top + second.Height / 2));
        OverflowDragSetup.Settle(pane);

        var after = OverflowDragSetup.Visible(pane);
        Assert.True(moving.IsStripVisible, "The dropped tab is still in the overflow list");
        Assert.Same(moving, pane.Active);
        int at = System.Array.IndexOf(after, moving);
        Assert.True(at > 0 && ReferenceEquals(after[at - 1], before[0]) && ReferenceEquals(after[at + 1], before[1]),
            "Strip after the drop: " + string.Join(", ", after.Select(t => t.Title)));
        Assert.Equal(before.Length, after.Length);
        Assert.Equal(hiddenBefore, pane.Tabs.Count(t => !t.IsStripVisible));
    }
}

public static class StripToOverflowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = OverflowDragSetup.Crowded(fixture);
        var before = OverflowDragSetup.Visible(pane);
        var active = pane.Active;

        // A tab that is not the active one: it leaves the strip and the active tab stays.
        var idle = before.First(t => !ReferenceEquals(t, active));
        window.DropStripTabOnOverflow(pane, idle);
        OverflowDragSetup.Settle(pane);
        Assert.False(idle.IsStripVisible, "The idle tab is still in the strip");
        Assert.Same(active, pane.Active);
        Assert.Equal(before.Length, OverflowDragSetup.Visible(pane).Length);

        // The active tab: it leaves the strip and its strip neighbor becomes active.
        var strip = OverflowDragSetup.Visible(pane);
        int i = System.Array.IndexOf(strip, active);
        var heir = i + 1 < strip.Length ? strip[i + 1] : strip[i - 1];
        window.DropStripTabOnOverflow(pane, active);
        OverflowDragSetup.Settle(pane);
        Assert.False(active.IsStripVisible, "The active tab is still in the strip");
        Assert.Same(heir, pane.Active);
        Assert.True(heir.IsStripVisible);
        Assert.Equal(before.Length, OverflowDragSetup.Visible(pane).Length);
    }
}

public static class OverflowDropSlotScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var pane = OverflowDragSetup.Crowded(fixture);
        var strip = OverflowDragSetup.Visible(pane);

        // Right half of the last strip tab: the slot right after it.
        Rect last = OverflowDragSetup.StripBox(pane, strip.Last());
        int slot = MainWindow.InsertIndexForPoint(pane, new Point(last.Right - 4, last.Top + last.Height / 2));
        Assert.Equal(pane.Tabs.IndexOf(strip.Last()) + 1, slot);

        // Left half of the first strip tab: the slot right before it.
        Rect first = OverflowDragSetup.StripBox(pane, strip[0]);
        slot = MainWindow.InsertIndexForPoint(pane, new Point(first.Left + 4, first.Top + first.Height / 2));
        Assert.Equal(pane.Tabs.IndexOf(strip[0]), slot);
    }
}
