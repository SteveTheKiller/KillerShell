using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// A long name in the folder picker ends in "..." at its own end. In a right-to-left window an English name
/// used to lose its beginning instead ("...Quarterly re"), in the list, the places and the line beside the buttons.
/// With KILLERSHELL_UI_EVIDENCE set, each view is saved as a picture.
/// </summary>
[Trait("Category", "Window")]
public sealed class FolderPickerLongNameTests
{
    [Fact]
    public Task ALongNameIsCutOffAtItsOwnEnd() => RuntimeComponentProcess.Run(nameof(FolderPickerLongNameScenario), 120000);

    [Fact]
    public Task ALongNameInTheFileListIsCutOffAtItsOwnEnd() => RuntimeComponentProcess.Run(nameof(FileListLongNameScenario), 120000);
}

public static class FileListLongNameScenario
{
    public static void Run() => FolderPickerLongNameScenario.RunFileList();
}

public static class FolderPickerLongNameScenario
{
    private const string English = "Quarterly budget figures and the notes that go with them for the whole team and everyone else who asked for a copy";
    private const string Arabic = "تقرير المبيعات الشهرية والملاحظات الخاصة بها لجميع أعضاء الفريق ولكل من طلب نسخة من التقرير";

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        string folder = Directory.CreateDirectory(Path.Combine(fixture.Root, "names")).FullName;
        foreach (string name in new[] { English, Arabic, "Docs" }) Directory.CreateDirectory(Path.Combine(folder, name));
        foreach (var (locale, direction) in new[] { (Locale.EnUS, FlowDirection.LeftToRight), (Locale.Ar, FlowDirection.RightToLeft) })
        {
            LocaleManager.Apply(locale);
            ShellWindowFixture.PumpUntil(() => fixture.Window.FlowDirection == direction);
            Open(fixture.Window, folder, direction);
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void Open(Window owner, string folder, FlowDirection direction)
    {
        var dialog = new FolderPickerDialog(folder) { Owner = owner, ShowInTaskbar = false };
        Exception? failure = null;
        owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                var list = (ListBox)dialog.FindName("FolderList");
                var places = (ListBox)dialog.FindName("PlacesList");
                ShellWindowFixture.PumpUntil(() => dialog.IsLoaded && list.Items.Count == 3 && places.Items.Count > 0);
                places.ItemsSource = null;
                places.Items.Clear();
                foreach (string name in new[] { English, Arabic, "Docs" }) places.Items.Add(new PickerPlace("\uE8B7", name, folder));
                foreach (string view in new[] { "ViewListBtn", "ViewIconsBtn", "ViewDetailsBtn" })
                {
                    ((Button)dialog.FindName(view)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    for (int row = 0; row < 3; row++)
                    {
                        list.SelectedIndex = row;
                        Views.Pump(300);
                        var name = (TextBlock)dialog.FindName("SelName");
                        Check(name, direction, view);
                        if (name.Text.Contains("Quarterly")) RightToLeftWindowScenario.Capture(dialog, direction + "-" + view);
                    }
                    foreach (var box in new[] { list, places })
                    {
                        var names = RightToLeftWindowScenario.Descendants<TextBlock>(box)
                            .Where(text => text.Text.Contains("Quarterly") || text.Text.Contains("تقرير")).ToArray();
                        Assert.True(names.Length >= 2, $"{view}: {names.Length} names in {box.Name}");
                        foreach (var name in names) Check(name, direction, view + " " + box.Name);
                    }
                }
            }
            catch (Exception error) { failure = error; }
            finally { dialog.Close(); }
        }));
        dialog.ShowDialog();
        if (failure != null) throw failure;
    }

    /// <summary>The window's own file list, in its three views.</summary>
    internal static void RunFileList()
    {
        using var fixture = new ShellWindowFixture();
        LayoutDirection.Install();
        foreach (string name in new[] { English, Arabic, "Docs" }) Directory.CreateDirectory(Path.Combine(fixture.Root, name));
        var pane = (KillerShell.FilePane)fixture.Window.FindName("LeftPane");
        ShellWindowFixture.PumpUntil(() => pane.ResultsList.Items.Count >= 3);
        foreach (var (locale, direction) in new[] { (Locale.EnUS, FlowDirection.LeftToRight), (Locale.Ar, FlowDirection.RightToLeft) })
        {
            LocaleManager.Apply(locale);
            ShellWindowFixture.PumpUntil(() => fixture.Window.FlowDirection == direction);
            foreach (string view in new[] { "ViewListBtn", "ViewIconsBtn", "ViewDetailsBtn" })
            {
                ((Button)pane.FindName(view)).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Views.Pump(500);
                var names = RightToLeftWindowScenario.Descendants<TextBlock>(pane.ResultsList)
                    .Where(text => text.Text.Contains("Quarterly") || text.Text.Contains("تقرير")).ToArray();
                Assert.True(names.Length >= 2, $"{view}: {names.Length} names in the file list");
                RightToLeftWindowScenario.Capture(fixture.Window, "files-" + direction + "-" + view);
                foreach (var name in names) Check(name, direction, view + " file list");
                if (view != "ViewIconsBtn") continue;
                // Both lines of a tile's name fit inside the tile at every density, so a g on the second keeps its tail.
                int before = pane.ViewState.Density;
                for (int density = 0; density <= 4; density++)
                {
                    pane.ViewState.Density = density;
                    Views.Pump(200);
                    foreach (var name in RightToLeftWindowScenario.Descendants<TextBlock>(pane.ResultsList).Where(text => text.Text.Contains("Quarterly")))
                    {
                        double lines = 2 * name.FontSize * name.FontFamily.LineSpacing;
                        var tile = (FrameworkElement)ItemsControl.ContainerFromElement(pane.ResultsList, name);
                        double bottom = name.TransformToAncestor(tile).Transform(new Point(0, 0)).Y + lines;
                        Assert.True(name.ActualHeight >= lines - 0.5 && bottom <= tile.ActualHeight + 0.5,
                            $"density {density}: two lines need {lines:0.0}, the name has {name.ActualHeight:0.0} and ends at {bottom:0.0} of {tile.ActualHeight:0.0}");
                    }
                    RightToLeftWindowScenario.Capture(fixture.Window, "density-" + direction + "-" + density);
                }
                pane.ViewState.Density = before;
            }
        }
        LocaleManager.Apply(Locale.EnUS);
    }

    private static void Check(TextBlock name, FlowDirection window, string where)
    {
        var expected = name.Text.Contains("تقرير") ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
        Assert.True(name.FlowDirection == expected, $"{where}, {window}: \"{name.Text}\" reads {name.FlowDirection}");
        // The row it sits in, or its own panel for the line beside the buttons: a panel stacked sideways grows
        // with the name, so measuring only that would miss a name the row cuts off.
        DependencyObject room = System.Windows.Media.VisualTreeHelper.GetParent(name);
        for (var up = room; up != null; up = System.Windows.Media.VisualTreeHelper.GetParent(up))
            if (up is ListBoxItem) { room = up; break; }
        Assert.True(name.ActualWidth < ((FrameworkElement)room).ActualWidth + 0.5, $"{where}, {window}: \"{name.Text}\" runs past its room");
    }
}
