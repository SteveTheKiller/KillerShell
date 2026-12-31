using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.Linq;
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

    private static double[] Share(double room, params int[] byHand)
        => [.. ColumnFit.Share(Set, Need, [.. Enumerable.Range(0, Set.Length).Select(i => byHand.Contains(i))], room).Take(7).Select(width => Math.Round(width, 1))];

    [Fact]
    public void WithRoomNothingChanges() => Assert.Equal(Set.Take(7), Share(1000));

    [Fact]
    public void ADateIsNeverNarrowerThanItsLongestText()
        => Assert.Equal(150, ColumnFit.Share(Set, [0, 200, 80, 60, 150, 90, 120, 0, 0, 0, 0], new bool[11], 2000)[4]);

    [Fact]
    public void EmptyRoomGoesFirstFromTheLocationAndTheNameThenFromTheType()
    {
        Assert.Equal([0, 230, 160, 86, 128, 150, 128], Share(992 - 110));   // half of 60 and half of 160
        Assert.Equal([0, 200, 80, 86, 128, 120, 128], Share(992 - 250));
    }

    [Fact]
    public void TheDatesAreCutLast()
    {
        var tight = Share(992 - 280 - 100);
        Assert.True(tight[1] < 200 && tight[2] < 80 && tight[5] < 90, string.Join(" ", tight));
        Assert.Equal((120, 120), (tight[4], tight[6]));   // whole, without their own empty room
        var least = Share(44 * 4 + 200);
        Assert.Equal([0, 44, 44, 44, 100, 44, 100], least);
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
                Assert.True(ColumnFit.Share(Set, Need, [.. Enumerable.Range(0, Set.Length).Select(i => byHand.Contains(i))], room).Sum() <= room + 0.01, $"{room}: {string.Join(" ", byHand)}");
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

        // A big folder is looked through once, and a pane that has the room for all columns doesn't look at all.
        var many = Enumerable.Range(0, 100_000).Select(i => new SearchResult { FileName = "take " + i + ".wav", FilePath = @"C:\Studio\take " + i + ".wav", Directory = @"C:\Studio" }).ToList();
        pane.Active.Results.Refill(many, () => { });
        var watch = Stopwatch.StartNew();
        pane.ViewState.NeedsChanged();
        double first = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        for (int i = 0; i < 100; i++) pane.ViewState.AvailableWidth = 500 + i;
        double each = watch.Elapsed.TotalMilliseconds / 100;
        seen.Add($"100000 rows {first:0.0} ms, each new width {each:0.00} ms");
        Console.WriteLine(string.Join("\n", seen));
        Assert.True(off.Count == 0, off.Count + "\n" + string.Join("\n", off.Take(25)));
        Assert.True(first < 400 && each < 4, seen.Last());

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
            // Only once the others are down to their least width may a date be cut.
            if ((Cut(4) || Cut(6)) && (widths[0] > 45 || widths[1] > 45 || widths[4] > 45)) off.Add(shown + ": a date is cut");
            if (Cut(1) && !Cut(2) && widths[1] > 110) off.Add(shown + ": the name is cut beside an empty location");
            if (picture) Views.Write(Picture(rail.Content), "columns-" + where.Replace(' ', '-').Replace("%", ""));
        }
    }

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
