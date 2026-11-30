using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The admin tools' bars move below the table with bottom tabs (ToolTabChrome.PlaceBars). On 98SE each bar draws a
// #808080 edge along its foot to divide it from the table; moved down, that foot ran across the selected tab the bar
// opens into, so the edge has to turn over with the bar.
public sealed class RetroToolBarEdgeTests
{
    [Fact]
    public Task ToolBarEdgesTurnOverWithBottomTabs() => RuntimeComponentProcess.Run(nameof(RetroToolBarEdgeScenario));
}

public static class RetroToolBarEdgeScenario
{
    public static void Run()
    {
        RuntimeComponentProcess.StartApplication();
        ThemeManager.Apply(Theme.SE98);
        var processes = new ProcessListControl();
        try
        {
            Check(processes, "Processes");
            Check(new EventViewerControl(), "Events");
            Check(new RegistryEditorControl(), "Registry");
        }
        finally { processes.Shutdown(); }
    }

    private static void Check(Grid tool, string name)
    {
        ToolTabChrome.PlaceBars(tool, true);
        var edges = BarEdges(tool).ToList();
        Assert.True(edges.Count > 0, $"{name}: no #808080 bar edge found");
        Assert.All(edges, e => Assert.True(e.BorderThickness.Top == 1 && e.BorderThickness.Bottom == 0,
            $"{name}: with the tabs at the bottom a bar edge is {e.BorderThickness}, not on the bar's top"));

        ToolTabChrome.PlaceBars(tool, false);
        Assert.All(BarEdges(tool), e => Assert.True(e.BorderThickness.Bottom == 1 && e.BorderThickness.Top == 0,
            $"{name}: with the tabs back on top a bar edge is {e.BorderThickness}, not on the bar's foot"));
    }

    // A bar host's edge layers: hit-test-free borders in #808080 drawing a single horizontal line.
    private static IEnumerable<Border> BarEdges(Grid tool)
    {
        foreach (var host in tool.Children.OfType<Panel>())
            foreach (var edge in host.Children.OfType<Border>())
            {
                var t = edge.BorderThickness;
                if (edge.IsHitTestVisible || t.Left != 0 || t.Right != 0 || t.Top + t.Bottom != 1) continue;
                if (edge.BorderBrush is SolidColorBrush { Color: { R: 128, G: 128, B: 128 } }) yield return edge;
            }
    }
}
