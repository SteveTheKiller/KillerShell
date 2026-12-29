using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Tests.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The figure in the header of a Performance card stands at the end of the name's line. It only goes under the name while
/// a word of the name has no room beside it. The page is laid out without a window. With KILLERSHELL_UI_EVIDENCE set, it is
/// saved narrow, wide again and wide from the start, at three scalings.
/// </summary>
public sealed class PerformanceHeaderTests
{
    [Fact]
    public Task TheFigureGoesBackBesideTheNameOnceThereIsRoom()
        => RuntimeComponentProcess.Run(nameof(PerformanceHeaderScenario), 120000);
}

public static class PerformanceHeaderScenario
{
    private const string Cpu = "AMD Ryzen 7 7840HS", Ram = "DDR5-4800", Gpu = "NVIDIA GeForce RTX 4070";
    private static readonly (string Name, string Figure)[] Cards = [(Cpu, "32 %"), (Ram, "13.1/15.7 GB (83%)"), (Gpu, "7 %")];
    private const double Wide = 1400;

    public static void Run()
    {
        RuntimeComponentProcess.StartApplication();
        ThemeManager.Apply(Theme.Dark);
        var wrong = new List<string>();
        foreach (double scale in new[] { 1, 1.25, 1.5 })
        {
            string at = (scale * 100).ToString("0", CultureInfo.InvariantCulture);
            void Is(string card, FrameworkElement page, bool under, string when)
            {
                if (IsUnder(page, card) != under) wrong.Add($"{at}%, {card}, {when}: {(under ? "beside" : "under")} the name");
            }

            var first = Page(scale);
            Lay(first, Wide);
            foreach (var (card, _) in Cards) Is(card, first, false, "wide from the start");
            Views.Save(first, $"performance-{at}-wide-from-the-start", scale);

            foreach (var (card, figure) in Cards)
            {
                var page = Page(scale);
                double narrow = Enumerable.Range(0, 60).Select(step => 420.0 - step * 5).First(width => { Lay(page, width); return IsUnder(page, card); });
                Views.Save(page, $"performance-{at}-narrow-{card.Split(' ', '-')[0]}", scale);

                // Another figure at the same width: a short one fits beside the name, the long one doesn't.
                Figure(page, card).Text = "-";
                Lay(page, narrow);
                if (card == Ram) Is(card, page, false, "narrow with a short figure");
                Figure(page, card).Text = figure;
                Lay(page, narrow);
                Is(card, page, true, "narrow with its figure again");

                Lay(page, Wide);
                Is(card, page, false, "wide again");
                Views.Save(page, $"performance-{at}-wide-again-{card.Split(' ', '-')[0]}", scale);
            }
        }
        Assert.Empty(wrong);
    }

    private static PerformanceMonitorControl Page(double scale)
    {
        const string adapter = "0x00000000_0x0000000a";
        var hardware = new PerformanceHardwareInfo(Cpu, Ram, Gpu, "Network", 8, 1, 1, 1000, [], [Gpu], [], new Dictionary<string, string> { [adapter] = Gpu });
        var page = new PerformanceMonitorControl(_ => Task.FromResult(hardware));
        VisualTreeHelper.SetRootDpi(page, new DpiScale(scale, scale));
        typeof(PerformanceMonitorControl).GetMethod("BuildTiles", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(page, [hardware]);
        var use = new Dictionary<string, double> { [adapter] = 7 };
        page.PublishGpuSamples(use.Keys, use, use, use);
        foreach (var (card, figure) in Cards) Figure(page, card).Text = figure;
        return page;
    }

    private static void Lay(FrameworkElement page, double width)
    {
        page.Measure(new Size(width, 900));
        page.Arrange(new Rect(0, 0, width, 900));
        page.UpdateLayout();
        Views.Pump(20);
        page.UpdateLayout();
    }

    /// <summary>Where it is seen, not which cell it is in.</summary>
    private static bool IsUnder(FrameworkElement page, string card)
    {
        var (header, name, figure) = Header(page, card);
        double Top(FrameworkElement part) => part.TransformToAncestor(header).Transform(new Point()).Y;
        return Top(figure) >= Top(name) + name.ActualHeight - 1;
    }

    private static TextBlock Figure(FrameworkElement page, string card) => Header(page, card).Figure;

    private static (Grid Header, TextBlock Name, TextBlock Figure) Header(FrameworkElement page, string card)
    {
        string shown = card.Replace('-', '\u2011');
        var name = Texts(page).First(text => text.Text == shown && text.Parent is Grid { MinHeight: 32 });
        var header = (Grid)name.Parent;
        return (header, name, header.Children.OfType<TextBlock>().Single(text => text != name));
    }

    private static IEnumerable<TextBlock> Texts(DependencyObject root)
    {
        foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
        {
            if (child is TextBlock text) yield return text;
            foreach (var deeper in Texts(child)) yield return deeper;
        }
    }
}
