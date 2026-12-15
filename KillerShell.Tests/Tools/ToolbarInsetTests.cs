using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using KillerShell.Controls;
using KillerShell.Editing;
using KillerShell.Models;
using KillerShell.Terminal;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// Every tab's toolbar holds its controls 4px from the bar's top, left and right edges, as the folder bar
/// does (Steve, 2026-11-29). Measured on the laid-out controls, not read from the source's numbers.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class ToolbarInsetTests
{
    [Fact]
    public Task EveryToolbarSitsFourPixelsIn()
        => RuntimeComponentProcess.Run(nameof(ToolbarInsetScenario));
}

public static class ToolbarInsetScenario
{
    private const double Inset = 4;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1200;
        window.Height = 800;
        var pane = window.Pane;
        pane.NewTabBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var folder = pane.Active;
        window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
        var report = new List<string>();
        bool failed = false;

        foreach (var theme in new[] { Theme.TrashPolka, Theme.Dark })
        {
            ThemeManager.Apply(theme);
            void Check(string name, SearchTab tab, Func<FrameworkElement> bar, Func<FrameworkElement>? row = null,
                bool headingFirst = false)
            {
                if (!pane.Tabs.Contains(tab)) pane.Tabs.Add(tab);
                MenuBarTabBlendScenario.SelectTab(pane, tab);
                window.SetMenuBar(pane, hidden: false, animate: false, persist: false);
                window.UpdateLayout();
                var host = bar();
                ShellWindowFixture.PumpUntil(() => host.IsVisible && host.ActualWidth > 0,
                    diagnostic: () => name + " bar never showed");
                window.UpdateLayout();
                // Buttons, fields and the bar's own readouts and path boxes: whatever sits nearest an edge.
                var boxes = MenuBarTabBlendScenario.Descendants<FrameworkElement>(row?.Invoke() ?? host)
                    .Where(c => c is ButtonBase or TextBox or ComboBox
                                    || (c is TextBlock t && !string.IsNullOrWhiteSpace(t.Text))
                                    || (c is Border b && b.BorderThickness.Left > 0 && b.IsHitTestVisible && b.Child != null))
                    .Where(c => c.IsVisible && c.ActualWidth > 0 && c.ActualHeight > 0)
                    .Select(c => c.TransformToAncestor(host).TransformBounds(new Rect(c.RenderSize)))
                    .Where(r => r.Top < 40)
                    .ToList();
                if (boxes.Count == 0) { report.Add(theme + " " + name + ": no controls"); failed = true; return; }
                double left = boxes.Min(r => r.Left), top = boxes.Min(r => r.Top), right = host.ActualWidth - boxes.Max(r => r.Right);
                // A bar that opens with the page's heading lines it up with the page, so its left is not an inset.
                bool ok = (headingFirst || Math.Abs(left - Inset) < 0.6) &&Math.Abs(top - Inset) < 0.6 && Math.Abs(right - Inset) < 0.6;
                failed |= !ok;
                report.Add($"{theme} {name}: left {left:0.#} top {top:0.#} right {right:0.#}{(ok ? "" : "  <-- not 4")}");
            }

            Check("Folder", folder, () => pane.LocationRow);
            var editor = new SearchTab("Document") { Editor = new EditorControl("inset-test.txt") };
            Check("Editor", editor, () => pane.EditorBarRow);
            var shell = new SearchTab("Terminal") { Term = new TerminalControl(TerminalSkin.Lcd) };
            Check("Terminal", shell, () => pane.TerminalBarRow);
            var processes = new ProcessListControl();
            Check("Processes", new SearchTab("Processes") { Procs = processes }, () => BarOf(processes));
            var events = new EventViewerControl();
            Check("Events", new SearchTab("Events") { Events = events }, () => BarOf(events));
            var registry = new RegistryEditorControl();
            Check("Registry", new SearchTab("Registry") { Registry = registry }, () => BarOf(registry));
            var settings = new PcSettingsControl();
            Check("PC Settings", new SearchTab("PC Settings") { PcSettings = settings }, () => BarOf(settings), headingFirst: true);
            var storage = new StorageAnalyzerControl(System.IO.Path.GetTempPath());
            // Storage's bar is its first row, laid straight on the page: measured from the page's edges.
            Check("Storage", new SearchTab("Storage") { Storage = storage }, () => storage, () => BarOf(storage));
        }

        Assert.False(failed, string.Join(Environment.NewLine, report));
    }

    // The tool's main bar: the wrapped face in its first row.
    private static FrameworkElement BarOf(Grid tool)
        => tool.Children.OfType<Grid>().First(g => Grid.GetRow(g) == 0 && Grid.GetRowSpan(g) == 1);
}
