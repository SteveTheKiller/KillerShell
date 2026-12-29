using System.Collections.ObjectModel;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using KillerShell.Models;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What a screen reader is told about a pane's tabs: that they are tabs, their names, and which one is open. The
/// pane's own markup is laid out without a window.</summary>
public sealed class TabAutomationTests
{
    [Fact]
    public Task APanesTabsAreTabsToAScreenReader() => RuntimeComponentProcess.Run(nameof(TabAutomationScenario));
}

/// <summary>Choosing a tab from a screen reader does what a click on it does, in the other pane too.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class TabAutomationWindowTests
{
    [Fact]
    public Task AScreenReaderOpensATabInEitherPane() => RuntimeComponentProcess.Run(nameof(TabAutomationSelectScenario));
}

public static class TabAutomationScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var pane = new FilePane();
            pane.TabBar.Visibility = Visibility.Visible;
            var tabs = new ObservableCollection<SearchTab> { new("Songs") { IsActive = true }, new("Invoices"), new("Letters") };
            pane.TabStrip.ItemsSource = tabs;
            pane.TabStrip.Measure(new Size(600, 40));
            pane.TabStrip.Arrange(new Rect(0, 0, 600, 40));
            pane.TabStrip.UpdateLayout();

            var strip = UIElementAutomationPeer.CreatePeerForElement(pane.TabStrip);
            Assert.NotNull(strip);
            Assert.Equal(AutomationControlType.Tab, strip.GetAutomationControlType());
            Assert.True(strip.IsControlElement());

            var items = strip.GetChildren();
            Assert.Equal([AutomationControlType.TabItem, AutomationControlType.TabItem, AutomationControlType.TabItem], items.Select(item => item.GetAutomationControlType()));
            Assert.Equal(["Songs", "Invoices", "Letters"], items.Select(item => item.GetName()));
            Assert.All(items, item => Assert.True(item.IsControlElement() && item.IsContentElement()));
            Assert.Equal([1, 2, 3], items.Select(item => item.GetPositionInSet()));
            Assert.Equal([3, 3, 3], items.Select(item => item.GetSizeOfSet()));

            bool[] Open() => [.. items.Select(item => ((ISelectionItemProvider)item.GetPattern(PatternInterface.SelectionItem)).IsSelected)];
            Assert.Equal([true, false, false], Open());
            tabs[0].IsActive = false;
            tabs[2].IsActive = true;
            Assert.Equal([false, false, true], Open());

            // A name can hold signs that turn the text around, which must not hide what a file is.
            tabs[1].Title = "one\u202Egnp.exe";
            Assert.Equal("one<U+202E>gnp.exe", items[1].GetName());

            // The x keeps its own button inside the tab.
            Assert.Contains(items[0].GetChildren(), part => part.GetAutomationControlType() == AutomationControlType.Button && part.GetName().Contains("Songs"));

            // A row of tabs that isn't shown, as with a single tab, isn't there for a screen reader either.
            pane.TabBar.Visibility = Visibility.Collapsed;
            Assert.All(items.Append(strip), part => Assert.False(part.IsControlElement() || part.IsContentElement()));
        }
        finally { app.Shutdown(); }
    }
}

public static class TabAutomationSelectScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var left = (FilePane)window.FindName("LeftPane");
        var right = (FilePane)window.FindName("RightPane");
        window.SplitPane();
        ShellWindowFixture.PumpUntil(() => right.IsVisible && right.Active != null);
        foreach (var pane in new[] { left, right })
        {
            window.FocusPane(pane);
            pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            ShellWindowFixture.PumpUntil(() => pane.Tabs.Count >= 2 && pane.TabStrip.ItemContainerGenerator.ContainerFromItem(pane.Tabs[0]) is FrameworkElement { ActualWidth: > 0 });
        }

        // The right pane is in use. A tab of the left one opens there, and that pane is in use then.
        var (before, wanted) = (right.Active, left.Tabs.First(tab => tab != left.Active));
        Select(left, wanted);
        ShellWindowFixture.PumpUntil(() => left.Active == wanted);
        Assert.Same(left, window.Pane);
        Assert.Same(before, right.Active);

        // And in the pane already in use.
        wanted = left.Tabs.First(tab => tab != left.Active);
        Select(left, wanted);
        ShellWindowFixture.PumpUntil(() => left.Active == wanted);
    }

    private static void Select(FilePane pane, SearchTab tab)
    {
        var item = UIElementAutomationPeer.CreatePeerForElement(pane.TabStrip).GetChildren().Single(part => part.GetName() == tab.Title && !IsOpen(part));
        ((ISelectionItemProvider)item.GetPattern(PatternInterface.SelectionItem)).Select();
    }

    private static bool IsOpen(AutomationPeer item) => ((ISelectionItemProvider)item.GetPattern(PatternInterface.SelectionItem)).IsSelected;
}
