using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// With the tabs along the bottom, the Registry Editor tab still shows its key tree and value list above its bar.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class RegistryBottomTabsTests
{
    [Fact]
    public Task TheRegistryPageShowsItsTreeWithTabsAtTheBottom()
        => RuntimeComponentProcess.Run(nameof(RegistryBottomTabsScenario));
}

public static class RegistryBottomTabsScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1200;
        window.Height = 800;
        ThemeManager.Apply(Theme.TrashPolka);
        var report = new System.Collections.Generic.List<string>();
        bool failed = false;

        // Bottom first: the elevated window comes up with the saved bottom placement, then opens the tab.
        foreach (bool bottom in new[] { true, false, true })
        {
            window.SetTabPlacement(bottom, persist: false);
            window.OpenRegistryEditor();
            var pane = window.Pane;
            var registry = pane.Active!.Registry!;
            var wait = System.Diagnostics.Stopwatch.StartNew();
            ShellWindowFixture.PumpUntil(() => wait.ElapsedMilliseconds >= 500);
            window.UpdateLayout();
            var tree = MenuBarTabBlendScenario.Descendants<TreeView>(registry).FirstOrDefault();
            string rows = string.Join(", ", registry.Children.OfType<FrameworkElement>()
                .Select(c => $"{c.GetType().Name}@{Grid.GetRow(c)}x{Grid.GetRowSpan(c)} h{c.ActualHeight:0} {c.Visibility}"));
            string defs = string.Join(", ", registry.RowDefinitions.Select(d => $"{d.Height}={d.ActualHeight:0}"));
            string? shots = Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE");
            if (!string.IsNullOrEmpty(shots))
            {
                pane.Dispatcher.Invoke(System.Windows.Threading.DispatcherPriority.Render, new Action(() => { }));
                var bmp = new System.Windows.Media.Imaging.RenderTargetBitmap((int)pane.ActualWidth, (int)Math.Min(260, pane.ActualHeight), 96, 96, System.Windows.Media.PixelFormats.Pbgra32);
                bmp.Render(pane);
                var enc = new System.Windows.Media.Imaging.PngBitmapEncoder();
                enc.Frames.Add(System.Windows.Media.Imaging.BitmapFrame.Create(bmp));
                System.IO.Directory.CreateDirectory(shots);
                using var f = System.IO.File.Create(System.IO.Path.Combine(shots, $"registry-{report.Count}-{(bottom ? "bottom" : "top")}.png"));
                enc.Save(f);
            }
            bool ok = tree != null && tree.IsVisible && tree.ActualHeight > 100 && tree.Items.Count >= 5;
            failed |= !ok;
            report.Add($"tabs {(bottom ? "bottom" : "top")}: page h{registry.ActualHeight:0} visible {registry.IsVisible}; "
                + $"tree {(tree == null ? "missing" : $"h{tree.ActualHeight:0} visible {tree.IsVisible} items {tree.Items.Count}")}; "
                + $"rows [{defs}]; children [{rows}]{(ok ? "" : "  <-- broken")}");
        }

        Assert.False(failed, string.Join(Environment.NewLine, report));
    }
}
