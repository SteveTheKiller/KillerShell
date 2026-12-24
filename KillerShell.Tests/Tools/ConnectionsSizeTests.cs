using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The Remote connections page while its window is resized, a pixel at a time. How many columns it has depends on whether it
// scrolls, whether it scrolls on how wide its texts are, and how wide those are on the scroll bar, so it could go around in
// circles. No window is shown.
public sealed class ConnectionsSizeTests
{
    [Fact]
    public Task ItComesToRestAtEverySize() => RuntimeComponentProcess.Run(nameof(ConnectionsSizeScenario), 120000);
}

public static class ConnectionsSizeScenario
{
    private const int Bar = 12, Step = 8, Lowest = 380, Highest = 780;
    private static readonly string[][] Lists = [["", "", "", "", ""], ["", "Fairview", "Fairview", "Fairview", "Lab"]];
    private static readonly List<string> Wrong = [];
    private static ConnectionsControl _page = null!;
    private static ScrollViewer _view = null!;
    private static Grid _tiles = null!;
    private static int _rounds;

    public static void Run()
    {
        var clock = Stopwatch.StartNew();
        var app = RuntimeComponentProcess.StartApplication();
        int widths = 0;
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            RemoteConnections.Installed = _ => true;
            Open(Lists[0]);
            var wraps = Wrapping();
            widths = wraps.Count;
            foreach (string[] groups in Lists)
            {
                Open(groups);
                foreach (int wide in wraps)
                    // Going around takes long, so a few of them say enough.
                    if (Wrong.Count < 6) Sweep(groups.Count(group => group.Length > 0) + " in groups, " + wide + "x", wide);
            }
        }
        finally { app.Shutdown(); }
        Assert.True(Wrong.Count == 0, clock.ElapsedMilliseconds + " ms.\n" + string.Join("\n", Wrong.Take(12)));
        Assert.Equal(2, widths);
    }

    private static void Sweep(string where, int wide)
    {
        bool fits = false;
        var before = Look(Lowest);
        for (int high = Lowest + Step; high <= Highest && Wrong.Count < 6; high += Step)
        {
            var now = Look(high);
            // Every pixel where something changes within a step, since that is where it could go around.
            if (now != before) for (int each = high - Step + 1; each < high && Wrong.Count < 6; each++) Look(each, twice: true);
            if (now.Scrolls && fits) Wrong.Add(where + high + ": it scrolls, and when it was lower it fit");
            fits |= !now.Scrolls;
            before = now;
        }
        if (!fits) Wrong.Add(where + Highest + ": still a scroll bar");

        (int Columns, bool Scrolls) Look(int high, bool twice = false)
        {
            _rounds = 0;
            var first = Lay(wide, high);
            if (_rounds > 20) Wrong.Add(where + high + ": went around " + _rounds + " times");
            if (first.Scrolls && _view.ScrollableHeight == 0) Wrong.Add(where + high + ": a scroll bar with nothing to scroll");
            if (twice && Lay(wide, high) is var again && again != first) Wrong.Add(where + high + ": " + first + " and then " + again);
            return first;
        }
    }

    private static void Open(string[] groups)
    {
        string? saved = null;
        var list = new RemoteConnections(() => saved, value => saved = value);
        for (int i = 0; i < groups.Length; i++) Assert.Equal(RemoteField.None, list.Put(new RemoteConnection { Address = "fairview-pc" + i, Group = groups[i] }));
        _page = new ConnectionsControl(list) { UseLayoutRounding = true };   // as in the window
        _page.SetResourceReference(System.Windows.Documents.TextElement.FontFamilyProperty, "UiFont");
        _page.Refresh();
        Views.Pump(15);
        Lay(900, 700);
        _view = Parts<ScrollViewer>().Single(view => view.Content is StackPanel);
        foreach (var card in Cards()) card.SizeChanged += (_, _) => _rounds++;
        _tiles = (Grid)Parts<Border>().First(part => AutomationProperties.GetAutomationId(part).StartsWith("Connection:")).Parent;
    }

    /// <summary>Up to two widths at which a scroll bar takes the room that the texts under the list need to stay as low as they are.</summary>
    private static List<int> Wrapping()
    {
        var high = new Dictionary<int, double>();
        for (int wide = 850; wide <= 1160; wide += Bar)
        {
            Lay(wide, 3000);
            high[wide] = Cards().Sum(card => card.ActualHeight);
        }
        var found = high.Keys.Where(wide => high.TryGetValue(wide - Bar, out double narrow) && narrow > high[wide] + 1).ToList();
        return found.Count < 2 ? found : [found[0], found[found.Count - 1]];
    }

    private static (int Columns, bool Scrolls) Lay(double wide, double high)
    {
        var size = new Size(wide, high);
        _page.Measure(size);
        _page.Arrange(new Rect(size));
        _page.UpdateLayout();
        return (_tiles?.ColumnDefinitions.Count ?? 0, _view?.ComputedVerticalScrollBarVisibility == Visibility.Visible);
    }

    private static IEnumerable<Border> Cards() => ((StackPanel)_view.Content).Children.OfType<Border>();

    private static IEnumerable<T> Parts<T>() where T : DependencyObject => MenuBarTabBlendScenario.Descendants<T>(_page);
}
