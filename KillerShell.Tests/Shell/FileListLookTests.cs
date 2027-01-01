using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The list with columns: cut headings on the list's own paper, from the start of the rows to their end, and every second row
/// tinted, counted from the top of each group. 98SE has its strip and no stripes. With KILLERSHELL_UI_EVIDENCE set, each theme is saved
/// as a picture.</summary>
public sealed class FileListLookTests
{
    [Fact]
    public Task HeadingsAndStripesFollowTheRows() => RuntimeComponentProcess.Run(nameof(FileListLookScenario), 240000);
}

public static class FileListLookScenario
{
    private static readonly string[] Names =
    [
        "Artwork", "Mixes", "Multitracks", "cover.png", "set list.txt", "tour dates.pdf", "zine.docx", "rough mix 01.wav", "rough mix 02.wav",
        "bass.wav", "drums.wav", "guitar.wav", "vocals.wav", "poster.psd", "invoice.pdf", "contract.pdf", "lyrics.txt", "chords.txt", "stage plot.pdf", "press kit.zip",
    ];

    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true, Room = new Size(1100, 640) };
        var pane = rail.Window.Pane;
        pane.Active.Results.Clear();
        DateTime today = DateTime.Today.AddHours(9);
        for (int i = 0; i < 90; i++)
        {
            string name = i < Names.Length ? Names[i] : "take " + i.ToString("00") + ".wav";
            // Five from today, six from yesterday, and the rest long ago, so a group begins on either kind of row.
            DateTime when = i < 5 ? today.AddMinutes(-7 * i) : i < 11 ? today.AddDays(-1).AddMinutes(-9 * i) : today.AddYears(-3).AddHours(-i);
            pane.Active.Results.Add(new SearchResult
            {
                FileName = name, FilePath = @"C:\Studio\" + name, Directory = @"C:\Studio", IsDirectory = i < 3, SizeBytes = i < 3 ? 0 : 412_000L * i,
                Modified = when, Created = when.AddDays(-2), Seq = i,
            });
        }
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        rail.Settle(400);
        var wrong = new List<string>();
        foreach (bool grouped in new[] { false, true })
        {
            if (grouped)
            {
                rail.Window.ColModified_Click(pane, new RoutedEventArgs());
                rail.Settle(400);
                if (((SearchResult)pane.ResultsList.Items[0]).Modified.Date != DateTime.Today)   // the newest first, for the picture
                {
                    rail.Window.ColModified_Click(pane, new RoutedEventArgs());
                    rail.Settle(400);
                }
                Assert.True(pane.ResultsList.Items.Groups is { Count: > 2 }, "The list has no groups.");
            }
            foreach (string theme in new[] { "Dark", "Light", "Bruised", "SE98" })
            {
                ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), theme), Accent.Blue);
                rail.Settle(400);
                var view = FolderSizeListScenario.Below<ScrollViewer>(pane.ResultsList).First();
                string what = theme + (grouped ? ", grouped" : "");
                foreach (double at in new[] { 0.0, 137, 61, 900, 0 })
                {
                    view.ScrollToVerticalOffset(at);
                    rail.Settle(120);
                    Stripes(pane, theme != "SE98", what + ", scrolled " + at, wrong);
                }
                // A file that goes moves every row below it up by one.
                var gone = pane.Active.Results[1];
                pane.Active.Results.RemoveAt(1);
                rail.Settle(150);
                Stripes(pane, theme != "SE98", what + ", a file gone", wrong);
                pane.Active.Results.Insert(1, gone);
                rail.Settle(150);
                Stripes(pane, theme != "SE98", what + ", the file back", wrong);
                Headings(pane, theme != "SE98", what, wrong);
                pane.ResultsList.SelectedItems.Clear();
                foreach (int i in new[] { 6, 7, 8 }) pane.ResultsList.SelectedItems.Add(pane.ResultsList.Items[i]);
                rail.Settle(200);
                foreach (int i in new[] { 6, 7, 8 })
                    if (!ReferenceEquals(Strip(pane, i)?.Background, pane.FindResource("SelectionBg"))) wrong.Add(what + ": row " + i + " is selected and doesn't show it");
                Views.Write(Picture(rail.Content), "file-list-" + theme + (grouped ? "-groups" : ""));
                pane.ResultsList.SelectedItems.Clear();
            }
        }
        Assert.True(wrong.Count == 0, string.Join("\n", wrong.Take(40)));
    }

    private static RowStrip? Strip(FilePane pane, int index) => pane.ResultsList.ItemContainerGenerator.ContainerFromIndex(index) is ListBoxItem row
        ? FolderSizeListScenario.Below<RowStrip>(row).FirstOrDefault() : null;

    private static void Stripes(FilePane pane, bool striped, string what, List<string> wrong)
    {
        // Where each row stands under its heading, counted here from the groups themselves.
        var places = new Dictionary<object, int>();
        if (pane.ResultsList.Items.Groups is { } groups)
            foreach (System.Windows.Data.CollectionViewGroup group in groups)
                for (int i = 0; i < group.Items.Count; i++) places[group.Items[i]] = i;
        else
            for (int i = 0; i < pane.ResultsList.Items.Count; i++) places[pane.ResultsList.Items[i]] = i;
        int seen = 0;
        for (int i = 0; i < pane.ResultsList.Items.Count; i++)
        {
            if (Strip(pane, i) is not { } strip) continue;
            seen++;
            bool wanted = striped && places[pane.ResultsList.Items[i]] % 2 == 1, has = strip.Background is SolidColorBrush { Color.A: > 0 };
            if (wanted != has) wrong.Add($"{what}: {((SearchResult)pane.ResultsList.Items[i]).FileName} {(has ? "has" : "lacks")} the tint");
        }
        if (seen < 5) wrong.Add($"{what}: only {seen} rows were made");
    }

    private static void Headings(FilePane pane, bool cut, string what, List<string> wrong)
    {
        Assert.Equal(!cut, pane.DetailsHeaderBand.Visibility == Visibility.Visible);
        Assert.Equal(!cut, pane.DetailsHeaderLine.Visibility == Visibility.Visible);
        var heads = FolderSizeListScenario.Below<HeadFace>(pane.DetailsHeader).Where(head => head.ActualWidth > 1)
            .Select(head => (Head: head, At: head.TransformToAncestor(pane))).OrderBy(one => one.At.Transform(new Point()).X).ToList();
        if (!cut || Strip(pane, 0) is not { } row) return;
        Rect strip = row.TransformToAncestor(pane).TransformBounds(new Rect(row.RenderSize));
        var pieces = heads.Select(one => one.Head.Corners().Select(one.At.Transform).ToArray()).ToList();
        double left = pieces[0].Min(p => p.X), right = pieces.Last().Max(p => p.X);
        if (Math.Abs(left - (strip.Left + row.Inset.Left)) > 1) wrong.Add($"{what}: the headings begin at {left:0.0} and the rows at {strip.Left + row.Inset.Left:0.0}");
        if (Math.Abs(right - (strip.Right - row.Inset.Right)) > 1) wrong.Add($"{what}: the headings end at {right:0.0} and the rows at {strip.Right - row.Inset.Right:0.0}");
        for (int i = 1; i < pieces.Count; i++)
        {
            double gap = pieces[i].Min(p => p.X) - pieces[i - 1].Max(p => p.X);
            if (gap is < 1 or > 8) wrong.Add($"{what}: {gap:0.0} px between heading {i} and the next one");
        }
        double high = pieces[0].Max(p => p.Y) - pieces[0].Min(p => p.Y);
        if (high is < 23 or > 27) wrong.Add($"{what}: a heading is {high:0.0} px high");
    }

    private static RenderTargetBitmap Picture(FrameworkElement part)
    {
        var picture = new RenderTargetBitmap((int)part.ActualWidth, (int)part.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        picture.Render(part);
        return picture;
    }
}
