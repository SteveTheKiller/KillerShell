using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The icon and the name stand in one piece in the title bars and on the cards (Controls/AppMark.cs).</summary>
public sealed class OnePieceMarkTests
{
    [Fact]
    public Task EveryTitleBarHasTheOnePieceAnd98SEKeepsItsRow() => RuntimeComponentProcess.Run(nameof(OnePieceMarkScenario), 120000);
}

public static class OnePieceMarkScenario
{
    public static void Run()
    {
        using var rail = new RailWindow([]) { Last = true };
        var wrong = new List<string>();
        // A closed card isn't laid out, and the mark picks between the piece and the row as it is.
        foreach (string card in new[] { "AboutOverlay", "WhatsNewOverlay" }) ((UIElement)rail.Window.FindName(card)).Visibility = Visibility.Visible;
        foreach (var (theme, art) in new[] { (Theme.Dark, false), (Theme.Dark, true), (Theme.Light, true), (Theme.SE98, true) })
        {
            AppMark.Art = art ? KillerFamily.Controls.WordmarkArt.Own : null;
            ThemeManager.LoadDict(theme, Accent.Blue);
            rail.Settle(300);
            bool piece = art && theme != Theme.SE98;
            string when = theme + (art ? "" : " without the artwork");

            foreach (var (mark, row) in new[] { ("TitleMark", "TitleLogoPanel"), ("AboutMark", "AboutPlainHead"), ("WhatsNewMark", "WhatsNewLogo") })
                Look((AppMark)rail.Window.FindName(mark), (FrameworkElement)rail.Window.FindName(row), mark == "TitleMark" ? piece : art, when + " " + mark, wrong);   // 98SE's cards have it
            // The tip is the whole piece's. In the row, the icon and the letters each have it.
            if (((AppMark)rail.Window.FindName("TitleMark")).ToolTip != null != piece) wrong.Add(when + ": the title bar's tip");
            // The description stands under the piece, or beside the icon in the row.
            if (((UIElement)rail.Window.FindName("AboutPieceText")).Visibility == Visibility.Visible != art) wrong.Add(when + ": the About card's text");

            var happened = new EventLogEntryInfo("Application", "Information", new DateTime(2026, 12, 31), "Studio", 1, "", "Ready.", "", "PC", "", "", "", "", "1", "", "<a/>");
            foreach (var dialog in new Window[]
            {
                new AppSettingsDialog(), new RenameDialog("Example.txt"), new RunDialog(null), new RegistryInputDialog("Name", "Example", "Rename"),
                new MapDriveDialog(@"\\server\share", new[] { "Z:" }), new TerminalProfilesDialog(), new FolderPickerDialog(System.IO.Path.GetTempPath()),
                new RegistryValueEditDialog("Example", Microsoft.Win32.RegistryValueKind.String, "Value"), new EventDetailsDialog(new[] { happened }, 0),
            })
            {
                string name = when + " " + dialog.GetType().Name;
                var body = (FrameworkElement)dialog.Content;
                body.Measure(new Size(700, 500));
                body.Arrange(new Rect(0, 0, 700, 500));
                body.UpdateLayout();
                var icon = (FrameworkElement)dialog.FindName("TitleIcon");
                var row = (FrameworkElement)icon.Parent;
                if (row.Parent is AppMark mark) Look(mark, row, piece, name, wrong);
                else wrong.Add(name + " has no mark");
                dialog.Close();
            }
        }
        AppMark.Art = null;
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    private static void Look(AppMark mark, FrameworkElement row, bool piece, string what, List<string> wrong)
    {
        if (mark.HasPiece != piece) wrong.Add(what + (piece ? " has no piece" : " has a piece"));
        if (row.Visibility == Visibility.Visible == piece) wrong.Add(what + (piece ? " shows the row as well" : " doesn't show its row"));
        // A name after the piece is there only with the piece: the row has its own.
        foreach (var beside in mark.Children.OfType<FrameworkElement>().Where(child => child != row))
            if (beside.Visibility == Visibility.Visible != piece) wrong.Add(what + ": the name after it");
    }
}
