using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

public sealed class ColumnFitTests
{
    //                                       -, name, location, size, modified, type, created, and four that are hidden
    private static readonly double[] Set = [0, 260, 240, 86, 128, 150, 128, 0, 0, 0, 0];
    private static readonly double[] Need = [0, 200, 80, 60, 120, 90, 120, 0, 0, 0, 0];

    private const double Day = 70;   // a date without its time

    private static double[] Share(double room, params int[] byHand) => Sorted(4, room, byHand);

    private static double[] Sorted(int by, double room, params int[] byHand)
        => [.. ColumnFit.Share(Set, Need, [.. Enumerable.Range(0, Set.Length).Select(i => byHand.Contains(i))], room, Day, by).Take(7).Select(width => Math.Round(width, 1))];

    [Fact]
    public void WithRoomNothingChanges() => Assert.Equal(Set.Take(7), Share(1000));

    [Fact]
    public void ADateIsNeverNarrowerThanItsLongestText()
        => Assert.Equal(150, ColumnFit.Share(Set, [0, 200, 80, 60, 150, 90, 120, 0, 0, 0, 0], new bool[11], 2000, Day, 4)[4]);

    [Fact]
    public void EmptyRoomGoesFirstFromTheLocationAndTheNameThenFromTheType()
    {
        Assert.Equal([0, 230, 160, 86, 128, 150, 128], Share(992 - 110));   // half of 60 and half of 160
        Assert.Equal([0, 200, 80, 86, 128, 120, 128], Share(992 - 250));
    }

    [Fact]
    public void TheLocationAndTheTypeGiveWayBeforeTheNameAndTheDates()
    {
        Assert.Equal([0, 200, 80, 60, 120, 90, 120], Share(670));   // nobody has empty room left
        Assert.Equal([0, 200, 44, 60, 120, 44, 120], Share(588));
    }

    [Fact]
    public void ThenTheDatesDropTheirTimeAndTheOneTheListIsSortedByDoesSoLast()
    {
        foreach (var (by, other) in new[] { (4, 6), (6, 4) })
        {
            var one = Sorted(by, 570);
            Assert.Equal((200, 120, Day), (one[1], one[by], one[other]));
            Assert.True(one[2] > 44 && one[5] > 44, "What the time left over isn't used: " + string.Join(" ", one));
            var both = Sorted(by, 500);
            Assert.Equal((200, Day, Day), (both[1], both[by], both[other]));
        }
    }

    [Fact]
    public void ThenTheNameGetsShorterButKeepsWhatCanBeRead()
    {
        Assert.Equal([0, 150, 44, 60, 70, 44, 70], Share(438));
        var small = Share(400);
        Assert.Equal((140, 60, Day), (small[1], small[3], small[4]));
        Assert.Equal(140, Share(330)[1]);
        Assert.True(Share(200)[1] < 140);
        // A name that is shorter than that doesn't ask for more than it needs.
        Assert.Equal(90, ColumnFit.Share(Set, [0, 90, 80, 60, 120, 90, 120, 0, 0, 0, 0], new bool[11], 380, Day, 4)[1]);
    }

    [Fact]
    public void AWidthSetByHandStays()
    {
        Assert.Equal((260, 80), (Share(992 - 200, 1)[1], Share(992 - 160, 1)[2]));
        Assert.Equal(128, Share(44 * 5 + 128, 4)[4]);
    }

    [Fact]
    public void ItNeverRunsOverTheEdge()
    {
        for (double room = 7 * 24; room < 1100; room += 7)
            foreach (int[] byHand in new int[][] { [], [1], [1, 2, 4], [1, 2, 3, 4, 5, 6] })
                foreach (int by in new[] { 1, 4, 6 })
                    Assert.True(ColumnFit.Share(Set, Need, [.. Enumerable.Range(0, Set.Length).Select(i => byHand.Contains(i))], room, Day, by).Sum() <= room + 0.01, $"{room}: {string.Join(" ", byHand)}");
    }

    [Fact]
    public Task DatesAreWholeInEveryLanguage() => RuntimeComponentProcess.Run(nameof(DateColumnScenario), 280000);
}

/// <summary>A search's columns with the dates as each language writes them, in a window that is never put on the screen.</summary>
public static class DateColumnScenario
{
    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true };
        var window = rail.Window;
        var pane = window.Pane;
        string[] names = ["Multitracks", "cover.png", "set list for the last show of the year.txt", "tour dates.pdf", "zine.docx", "a.txt"];
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        var off = new List<string>();
        var seen = new List<string>();
        int days = 0;

        // A big folder is looked through once, and a pane that has the room for all columns doesn't look at all. This comes
        // before the other lists: without a window behind it WPF never unloads their rows, and every one still follows the widths.
        pane.ViewState.CreatedVisible = true;
        pane.ViewState.LocationHidden = false;
        var many = Enumerable.Range(0, 100_000).Select(i => new SearchResult { FileName = "take " + i + ".wav", FilePath = @"C:\Studio\take " + i + ".wav", Directory = @"C:\Studio" }).ToList();
        pane.Active.Results.Refill(many, () => { });
        rail.Settle(100);
        // In this thread's own time on the processor, so other programs don't count.
        double start = Spent();
        pane.ViewState.NeedsChanged();
        double first = Spent() - start;
        start = Spent();
        for (int i = 0; i < 100; i++) pane.ViewState.AvailableWidth = 500 + i;
        double each = (Spent() - start) / 100;
        string speed = $"100000 rows {first:0.0} ms, each new width {each:0.00} ms";
        seen.Add(speed);

        foreach (double scale in new[] { 1, 1.25, 1.5 })
        {
            VisualTreeHelper.SetRootDpi(rail.Content, new DpiScale(scale, scale));
            foreach (Locale language in Enum.GetValues(typeof(Locale)))
            {
                var culture = CultureInfo.CreateSpecificCulture(LocaleManager.FileFor(language) ?? "en-US");
                CultureInfo.CurrentCulture = culture;
                LocaleManager.Apply(language);
                window.FlowDirection = LayoutDirection.Current;
                foreach (bool preview in new[] { false, true })
                {
                    // The button goes from off to the bottom, to the right, and back to off.
                    for (int i = 0; i < 3 && (pane.DetailsPaneOpen, pane.DetailsPaneOnRight) != (preview, preview); i++)
                        pane.DetailsPaneBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    foreach (var room in new[] { new Size(1000, 700), new Size(600, 520) })
                    {
                        rail.Room = room;
                        pane.Active.Results.Clear();
                        for (int i = 0; i < names.Length; i++)
                            pane.Active.Results.Add(new SearchResult
                            {
                                FileName = names[i], FilePath = @"C:\Studio\" + names[i], Directory = @"C:\Studio", IsDirectory = i < 1, SizeBytes = 412_000 * i,
                                Modified = new DateTime(2026, 12, 20 + i, 22, 48, 0), Created = new DateTime(2026, 10, 28, 10, 48, 0), Seq = i,
                            });
                        pane.ViewState.CreatedVisible = true;
                        pane.ViewState.LocationHidden = false;
                        pane.ViewState.NeedsChanged();
                        rail.Settle(100);
                        window.UpdateColumnFit();
                        rail.Settle(100);
                        Check($"{language} {scale * 100}% {room.Width}{(preview ? " preview" : "")}", language is Locale.EnUS or Locale.De or Locale.Ar);
                    }
                }
            }
        }
        CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
        LocaleManager.Apply(Locale.EnUS);

        Console.WriteLine(string.Join("\n", seen));
        Assert.True(days > 0, "No window was small enough for a date without its time.");
        Assert.True(off.Count == 0, off.Count + "\n" + string.Join("\n", off.Take(25)));
        Assert.True(first < 400 && each < 4, speed);

        void Check(string where, bool picture)
        {
            var row = pane.ResultsList.ItemContainerGenerator.ContainerFromIndex(2);
            Assert.NotNull(row);
            var cells = FolderSizeListScenario.Below<TextBlock>(row!).Where(text => text.Text.Length > 0).ToList();
            double[] widths = Widths(pane.ViewState);
            string shown = where + ": " + string.Join(" ", widths.Select(width => Math.Round(width)));
            seen.Add(shown);
            bool Cut(int column)
            {
                var cell = cells.First(text => Grid.GetColumn(text.Parent is DockPanel panel ? panel : text) == column);
                var whole = new TextBlock { Text = cell.Text, FontFamily = cell.FontFamily, FontSize = cell.FontSize, UseLayoutRounding = false };
                TextOptions.SetTextFormattingMode(whole, TextOptions.GetTextFormattingMode(cell));
                VisualTreeHelper.SetRootDpi(whole, VisualTreeHelper.GetDpi(pane));   // rows made without a window don't know their scale
                whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                return widths[column - 1] - 10 < whole.DesiredSize.Width - 0.1;   // ten are between it and the next one
            }
            // A date that has no room for its time shows only the day. It is only cut once the location and the type are as good as gone.
            bool tiny = widths[1] < 25 && widths[4] < 25;
            if (!tiny && (Cut(3) || Cut(4) || Cut(6))) off.Add(shown + ": a size or a date is cut");
            var rowData = Assert.IsType<SearchResult>(Assert.IsAssignableFrom<ListBoxItem>(row).DataContext);
            foreach (var (column, date) in new[] { (4, rowData.Modified), (6, rowData.Created) })
            {
                var cell = cells.First(text => Grid.GetColumn(text) == column);
                string whole = BidiText.Date(SearchResult.DateLabel(date))!, day = BidiText.Date(date.ToString("d", CultureInfo.CurrentCulture))!;
                if (cell.Text == day ? !whole.Equals(cell.ToolTip) : cell.Text != whole || cell.ToolTip != null)
                    off.Add($"{shown}: column {column} shows {cell.Text} and says {cell.ToolTip}");
                if (cell.Text == day) days++;
            }
            // It is sorted by the first one, which only drops its time after the other has.
            if (cells.First(text => Grid.GetColumn(text) == 4).ToolTip != null && cells.First(text => Grid.GetColumn(text) == 6).ToolTip == null)
                off.Add(shown + ": the date it is sorted by lost its time first");
            if (Cut(1) && widths[0] < 139 && widths.Skip(1).Any(width => width > 25)) off.Add(shown + ": the name can't be read");
            if (Cut(1) && widths[0] > 141 && (widths[1] > 45 || widths[4] > 45)) off.Add(shown + ": the name is cut before the location and the type");
            // A heading that doesn't fit ends with three dots, and its arrow stays.
            foreach (var heading in FolderSizeListScenario.Below<Button>(pane.DetailsHeader).Where(button => button.IsVisible && button.ActualWidth > 0))
            {
                var words = FolderSizeListScenario.Below<TextBlock>(heading).Single(text => text.FontFamily.Source != "Segoe MDL2 Assets");
                double end = words.TransformToAncestor(heading).TransformBounds(new Rect(words.RenderSize)).Right;
                if (end > heading.ActualWidth + 0.5 || words.TextTrimming != TextTrimming.CharacterEllipsis) off.Add($"{shown}: the heading {words.Text} runs out of its column");
            }
            if (picture) Views.Write(Picture(rail.Content), "columns-" + where.Replace(' ', '-').Replace("%", ""));
        }
    }

    /// <summary>The milliseconds this thread has had on the processor.</summary>
    private static double Spent()
    {
        GetThreadTimes(GetCurrentThread(), out _, out _, out long kernel, out long user);
        return (kernel + user) / 10000.0;
    }

    [DllImport("kernel32.dll")] private static extern IntPtr GetCurrentThread();
    [DllImport("kernel32.dll")] private static extern bool GetThreadTimes(IntPtr thread, out long created, out long ended, out long kernel, out long user);

    private static double[] Widths(ResultsViewState view)
        => [view.NameWidth.Value, view.LocationWidth.Value, view.SizeWidth.Value, view.ModifiedWidth.Value, view.TypeWidth.Value, view.CreatedWidth.Value];

    private static System.Windows.Media.Imaging.RenderTargetBitmap Picture(FrameworkElement part)
    {
        double scale = VisualTreeHelper.GetDpi(part).DpiScaleX;
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(part.ActualWidth * scale), (int)(part.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(part);
        return picture;
    }
}
