using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>In the view with columns every column's words stand exactly under its heading. With KILLERSHELL_UI_EVIDENCE set, the
/// list is saved as pictures.</summary>
public sealed class HeadingAlignmentTests
{
    [Fact]
    public Task WordsStandUnderTheirHeadings() => RuntimeComponentProcess.Run(nameof(HeadingAlignmentScenario), 180000);
}

public static class HeadingAlignmentScenario
{
    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true };
        var window = rail.Window;
        var pane = window.Pane;
        string[] names = ["Mixes", "Multitracks", "cover.png", "set list.txt", "tour dates.pdf", ".hidden notes.txt", "zine.docx"];
        void Fill()
        {
            pane.Active.Results.Clear();
            for (int i = 0; i < names.Length; i++)
                pane.Active.Results.Add(new SearchResult
                {
                    FileName = names[i], FilePath = @"C:\Studio\" + names[i], Directory = @"C:\Studio", IsDirectory = i < 2, SizeBytes = i < 2 ? 0 : 412_000 * i,
                    Modified = new DateTime(2026, 12, 10 + i, 16, 40, 0), Created = new DateTime(2026, 12, 1, 9, 5, 0), Seq = i,
                });
        }
        Fill();
        pane.ViewDetailsBtn.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        pane.ViewState.CreatedVisible = true;
        var off = new List<string>();
        foreach (double scale in new[] { 1, 1.25, 1.5 })
        {
            VisualTreeHelper.SetRootDpi(rail.Content,new DpiScale(scale, scale));
            // Everything is laid out again at this scale, as in an app that starts on such a screen.
            Fill();
            rail.Settle(100);
            // Rows made without a window behind them don't get its scale, so it is given to all of them once more.
            VisualTreeHelper.SetRootDpi(rail.Content, new DpiScale(3, 3));
            VisualTreeHelper.SetRootDpi(rail.Content, new DpiScale(scale, scale));
            foreach (var part in FolderSizeListScenario.Below<UIElement>(rail.Content)) { part.InvalidateMeasure(); part.InvalidateArrange(); }
            window.UpdateColumnFit();
            for (int density = 0; density < 5; density++)
            {
                pane.ViewState.Density = density;
                rail.Settle(120);
                Check(pane, scale, density, off);
            }
            pane.ViewState.Density = 1;
            foreach (string theme in new[] { "Dark", "Black", "Light" })
            {
                ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), theme), Accent.Blue);
                rail.Settle(300);
                Views.Write(Picture(rail.Content, scale), "file-list-" + theme + "-" + scale.ToString(CultureInfo.InvariantCulture));
            }
        }
        Assert.True(off.Count == 0, string.Join("\n", off));
    }

    private static void Check(FilePane pane, double scale, int density, List<string> off)
    {
        var heads = FolderSizeListScenario.Below<Button>(pane.DetailsHeader).Where(button => button.ActualWidth > 1).ToDictionary(Grid.GetColumn);
        Assert.Superset(new HashSet<int> { 1, 3, 4, 5, 6 }, new HashSet<int>(heads.Keys));
        var row = pane.ResultsList.ItemContainerGenerator.ContainerFromIndex(3);
        Assert.NotNull(row);
        var cells = FolderSizeListScenario.Below<TextBlock>(row!).Where(text => text.Text.Length > 0 && text.IsVisible | text.ActualWidth > 0).ToList();
        foreach (var head in heads)
        {
            var title = FolderSizeListScenario.Below<TextBlock>(head.Value).First(text => text.Text.Any(char.IsLetter));
            var cell = cells.SingleOrDefault(text => Column(text) == head.Key);
            if (cell is null) continue;
            // A short name has all the room it needs, so none of it may be cut.
            if (head.Key == 1)
            {
                var whole = new TextBlock { Text = cell.Text, FontFamily = cell.FontFamily, FontSize = cell.FontSize, UseLayoutRounding = false };
                whole.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (cell.ActualWidth * scale < whole.DesiredSize.Width * scale - 0.5) off.Add($"{scale * 100}% density {density}: {cell.Text} has {cell.ActualWidth} of {whole.DesiredSize.Width}");
            }
            bool right = head.Key == 3;  // numbers end under the end of their heading
            double gap = Math.Round((Edge(title, right) - Edge(cell, right)) * scale, 2);
            if (Math.Abs(gap) > 1) off.Add($"{scale * 100}% density {density}: {title.Text} is {gap} px off");
        }

        double Edge(TextBlock text, bool right)
        {
            double wide = new FormattedText(text.Text, CultureInfo.InvariantCulture, text.FlowDirection, new Typeface(text.FontFamily, text.FontStyle, text.FontWeight, text.FontStretch),
                text.FontSize, Brushes.Black, scale).Width;
            var box = text.TransformToAncestor(pane).TransformBounds(new Rect(text.RenderSize));
            return right ? box.Right : text.TextAlignment == TextAlignment.Right ? box.Right - wide : box.Left;
        }
    }

    // A name stands in a panel of its own in the row.
    private static int Column(TextBlock text) => Grid.GetColumn(text.Parent is DockPanel panel ? panel : text);

    private static System.Windows.Media.Imaging.RenderTargetBitmap Picture(FrameworkElement part, double scale)
    {
        var picture = new System.Windows.Media.Imaging.RenderTargetBitmap((int)(part.ActualWidth * scale), (int)(part.ActualHeight * scale), 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        picture.Render(part);
        return picture;
    }
}
