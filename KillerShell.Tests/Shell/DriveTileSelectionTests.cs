using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// A selected This PC drive tile is filled with the accent, so every line on it has to read against that fill. The
/// free-space line kept the muted gray it has at rest and vanished into Yellow, Green and Teal.
/// </summary>
[Trait("Category", "Window")]
public sealed class DriveTileSelectionTests
{
    internal const string AccentVariable = "KILLERSHELL_DRIVE_ACCENT";

    [Theory]
    [InlineData("Yellow")]
    [InlineData("Green")]
    [InlineData("Teal")]
    [InlineData("Magenta")]
    public Task SelectedDriveTileTextReadsOnTheAccent(string accent)
    {
        Environment.SetEnvironmentVariable(AccentVariable, accent);
        return RuntimeComponentProcess.Run(nameof(DriveTileSelectionScenario));
    }
}

public static class DriveTileSelectionScenario
{
    public static void Run()
    {
        var accent = (Accent)Enum.Parse(typeof(Accent), Environment.GetEnvironmentVariable(DriveTileSelectionTests.AccentVariable) ?? "Yellow");
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var failures = new List<string>();
        foreach (var theme in new[] { Theme.TrashPolka, Theme.Dark })
        {
            ThemeManager.ApplyAccent(theme, accent);
            ThemeManager.Apply(theme);
            window.FocusPane(pane);
            var navigate = typeof(MainWindow).GetMethod("NavigateTo", BindingFlags.NonPublic | BindingFlags.Instance)!;
            _ = (Task)navigate.Invoke(window, new object[] { MainWindow.ThisPc, true, false, false })!;
            int drives = MainWindow.ListDrives().Count;
            // A phone that is plugged in has a row too.
            ShellWindowFixture.PumpUntil(() => pane.Active!.Results.Count >= drives && pane.Active.Results.Any(r => r.HasDriveSpace),
                diagnostic: () => "rows=" + pane.Active!.Results.Count + " drives=" + drives);
            // A second pass re-lists This PC with new rows, so the listing settles before a row is picked.
            TrashPolkaTabSeamScenario.Settle(window, 500);

            var list = (ListBox)pane.FindName("ResultsList");
            ListBoxItem? item = null;
            SearchResult? drive = null;
            // The theme swap rebuilds the list's containers, so the pick waits until the selected row has one.
            ShellWindowFixture.PumpUntil(() =>
            {
                drive = pane.Active!.Results.First(r => r.HasDriveSpace);
                if (!ReferenceEquals(list.SelectedItem, drive)) { list.SelectedItem = drive; list.ScrollIntoView(drive); }
                item = list.ItemContainerGenerator.ContainerFromItem(drive) as ListBoxItem;
                return item != null && item.IsLoaded;
            }, diagnostic: () => "items=" + list.Items.Count + " status=" + list.ItemContainerGenerator.Status);
            TrashPolkaTabSeamScenario.Settle(window, 300);

            // Trash Polka fills the selection with a solid accent, the other themes with a two-stop gradient, so the
            // text is held to every color the fill passes through.
            var fillBrush = Application.Current.TryFindResource("SelectionBg");
            Color[] fills = fillBrush switch
            {
                SolidColorBrush solid => new[] { solid.Color },
                GradientBrush gradient => gradient.GradientStops.Select(s => s.Color).ToArray(),
                _ => Array.Empty<Color>(),
            };
            Assert.True(fills.Length > 0, $"{theme}/{accent}: SelectionBg is {fillBrush?.GetType().Name ?? "missing"}");
            var texts = Descendants(item!).OfType<TextBlock>().Where(t => t.IsVisible && !string.IsNullOrEmpty(t.Text)).ToArray();
            foreach (string wanted in new[] { KillerShell.Services.BidiText.Isolate(drive!.NameLabel)!, drive.DriveFreeLabel })
            {
                var text = texts.FirstOrDefault(t => t.Text == wanted);
                if (text == null) { failures.Add($"{theme}/{accent}: no visible text \"{wanted}\" on the selected tile"); continue; }
                var ink = (text.Foreground as SolidColorBrush)?.Color ?? Colors.Transparent;
                foreach (var fill in fills)
                {
                    double ratio = Contrast(Over(ink, text.Opacity, fill), fill);
                    Console.WriteLine($"{theme}/{accent} \"{wanted}\": {ink} on {fill} = {ratio:0.00}");
                    if (ratio < 4.5) failures.Add($"{theme}/{accent} \"{wanted}\": {ink} on {fill} is {ratio:0.00}:1, under 4.5:1");
                }
            }
            list.SelectedItem = null;
        }
        Assert.True(failures.Count == 0, string.Join("\n", failures));
    }

    private static Color Over(Color ink, double opacity, Color under)
    {
        double a = ink.A / 255.0 * opacity;
        byte Mix(byte top, byte bottom) => (byte)Math.Round(top * a + bottom * (1 - a));
        return Color.FromRgb(Mix(ink.R, under.R), Mix(ink.G, under.G), Mix(ink.B, under.B));
    }

    private static double Contrast(Color a, Color b)
    {
        static double Channel(byte c)
        {
            double v = c / 255.0;
            return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4);
        }
        static double Luminance(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        yield return root;
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            foreach (var d in Descendants(VisualTreeHelper.GetChild(root, i))) yield return d;
    }
}
