using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>With KILLERSHELL_UI_EVIDENCE set, each window and menu is saved as a picture.</summary>
[Trait("Category", "Window")]
public sealed class CaptionRowAndMenuEdgeTests
{
    [Fact]
    public Task TheDetailsFolderCopyAndRegistryWindowsKeepTheirTitleBarsHeight() => RuntimeComponentProcess.Run(nameof(CaptionRowScenario), 90000);

    [Fact]
    public Task TheLanguageAndThemeMenusOpenBesideTheSidebarAtTheScreensEdgeToo() => RuntimeComponentProcess.Run(nameof(MenuEdgeScenario), 90000);
}

public static class CaptionRowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        AppMark.Art = KillerFamily.Controls.WordmarkArt.Own;
        var wrong = new List<string>();
        foreach (var theme in new[] { Theme.Dark, Theme.SE98 })
        {
            ThemeManager.LoadDict(theme, theme == Theme.Dark ? Accent.Green : null);
            Views.Pump(300);
            var happened = new EventLogEntryInfo("Application", "Information", new DateTime(2026, 12, 31), "Studio", 1, "", "Ready.", "", "PC", "", "", "", "", "1", "", "<a/>");
            var copy = (FileOpDialog)Activator.CreateInstance(typeof(FileOpDialog), BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { "Str_Op_Copying" }, null)!;
            typeof(FileOpDialog).GetField("_finished", BindingFlags.Instance | BindingFlags.NonPublic)!.SetValue(copy, true);
            foreach (var (dialog, height) in new (Window, double)[]
            {
                (new EventDetailsDialog(new[] { happened }, 0), 40), (new ProcessDetailsDialog(new[] { new ProcessInfo(42) { Name = "Example" } }, 0), 40),
                (new ServiceDetailsDialog(new[] { new ServiceInfo("Example") }, 0), 40), (new FolderPickerDialog(fixture.Root), 40),
                (copy, 36), (new RegistryValueEditDialog("Example", Microsoft.Win32.RegistryValueKind.String, "Value"), 36),
            })
            {
                string name = theme + " " + dialog.GetType().Name;
                dialog.Owner = fixture.Window;
                dialog.ShowInTaskbar = false;
                dialog.Show();
                Views.Pump(400);
                var mark = Find<AppMark>(dialog).First();
                var band = Up<Border>(mark);
                var row = ((Grid)band.Parent).RowDefinitions[0];
                var close = Find<Button>(band).Last();
                var root = (FrameworkElement)dialog.Content;
                double Middle(FrameworkElement part) => part.TransformToAncestor(band).TransformBounds(new Rect(part.RenderSize)) is var at ? at.Top + at.Height / 2 : 0;
                var piece = (FrameworkElement)typeof(AppMark).GetField("_piece", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(mark)!;
                Note($"{name}: bar {row.ActualHeight}, name's middle {(mark.HasPiece ? Middle(piece) : Middle(mark)):0.0}, X's middle {Middle(close):0.0}, "
                    + $"name {mark.TranslatePoint(new Point(), band).X:0.0} in, X {band.ActualWidth - close.TranslatePoint(new Point(close.ActualWidth, 0), band).X:0.0} in");
                if (theme == Theme.Dark && Math.Abs(row.ActualHeight - height) > 0.01) wrong.Add($"{name}: {row.ActualHeight}, not {height}");
                // The name at the main window's spot, and the X as far in as the text under it.
                double left = mark.TranslatePoint(new Point(), band).X, right = band.ActualWidth - close.TranslatePoint(new Point(close.ActualWidth, 0), band).X;
                var (nameIn, closeIn) = theme == Theme.SE98 ? (1, 2) : (4, height == 40 ? 16 : 14);
                if (Math.Abs(left - nameIn) > 0.01 || Math.Abs(right - closeIn) > 0.01) wrong.Add($"{name}: name {left} in and X {right} in, not {nameIn} and {closeIn}");
                // 98SE's own caption, with the frame above it.
                if (theme == Theme.SE98 && Math.Abs(band.ActualHeight - 20) > 0.01) wrong.Add($"{name}: {band.ActualHeight}, not 20");
                Views.Save(root, name.Replace(' ', '-'));
                dialog.Close();
            }
        }
        AppMark.Art = null;
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    internal static void Note(string line)
    {
        Console.WriteLine(line);
        if (Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE") is { Length: > 0 } folder) System.IO.File.AppendAllText(System.IO.Path.Combine(folder, "numbers.txt"), line + Environment.NewLine);
    }

    internal static T Up<T>(DependencyObject part) where T : DependencyObject
    {
        do part = VisualTreeHelper.GetParent(part); while (part is not T);
        return (T)part;
    }

    internal static IEnumerable<T> Find<T>(DependencyObject root) where T : DependencyObject
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            if (child is T found) yield return found;
            foreach (var deeper in Find<T>(child)) yield return deeper;
        }
    }
}

public static class MenuEdgeScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        var root = (FrameworkElement)window.Content;
        var host = (FrameworkElement)window.FindName("PaneHost");
        Rect screen = SystemParameters.WorkArea;
        var wrong = new List<string>();
        foreach (double wide in new[] { 1140.0, 700.0 })
            foreach (string where in new[] { "middle", "right edge" })
            {
                window.Width = wide;
                window.Left = where == "middle" ? screen.Left + (screen.Width - wide) / 2 : screen.Right - wide;
                window.Top = screen.Top + 20;
                Views.Pump(400);
                foreach (var (button, menu) in new[] { ("LangButton", "LangMenu"), ("ThemeButton", "ThemeFlyout") })
                {
                    var card = (ContextMenu)window.FindName(menu);
                    string name = $"{menu}, {wide} wide, {where}";
                    Views.Click((Button)window.FindName(button));
                    Views.Pump(700);
                    var face = CaptionRowScenario.Find<Border>(card).First(border => border.Style == (Style)window.FindResource("FlyoutCard"));
                    Point from = root.PointFromScreen(face.PointToScreen(new Point())), to = root.PointFromScreen(face.PointToScreen(new Point(face.ActualWidth, face.ActualHeight)));
                    Rect pane = host.TransformToAncestor(root).TransformBounds(new Rect(host.RenderSize));
                    Point onScreen = face.PointToScreen(new Point(face.ActualWidth, 0));
                    string said = $"{name}: {from.X - pane.Left:0.0} from the sidebar, {pane.Bottom - to.Y:0.0} above the foot, {to.X - from.X:0} x {to.Y - from.Y:0}, right side at {onScreen.X:0} of {screen.Right:0}";
                    CaptionRowScenario.Note(said);
                    // A menu wider than the room beside the sidebar may only give way by what it needs.
                    if (Math.Abs(pane.Bottom - to.Y - 8) > 1.1 || (Math.Abs(from.X - pane.Left - 8) > 1.1 && Math.Abs(onScreen.X - screen.Right) > 1.1)) wrong.Add(said);
                    Picture(root, face, from, name);
                    card.IsOpen = false;
                    Views.Pump(300);
                }
            }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
    }

    // The window with the menu where it stands on the screen.
    private static void Picture(FrameworkElement root, FrameworkElement face, Point at, string name)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) return;
        var drawing = new DrawingVisual();
        using (var context = drawing.RenderOpen())
        {
            context.DrawImage(Views.Picture(root), new Rect(root.RenderSize));
            context.DrawImage(Views.Picture(face), new Rect(at, face.RenderSize));
        }
        var bitmap = new System.Windows.Media.Imaging.RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(drawing);
        Views.Write(bitmap, name.Replace(", ", "-").Replace(' ', '-'));
    }
}
