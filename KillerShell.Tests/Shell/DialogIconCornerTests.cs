using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>
/// The app icon in a dialog's title bar sits as far in as the main window's, and on whole pixels, in every dialog that shares
/// the confirm dialog's title bar. The dialogs with a taller bar, and the main window, keep their icon centered.
/// With KILLERSHELL_UI_EVIDENCE set, each window is saved as a picture.
/// </summary>
[Trait("Category", "Window")]
public sealed class DialogIconCornerTests
{
    [Fact]
    public Task TheIconSitsSquareInTheCorner() => RuntimeComponentProcess.Run(nameof(DialogIconCornerScenario), 120000);
}

public static class DialogIconCornerScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        DialogChrome.IconUri = new Uri("pack://application:,,,/KillerShell;component/Resources/ksh-icon.ico");
        var failures = new List<string>();
        foreach (var (theme, across, down) in new[] { (Theme.Dark, 4.0, 2.0), (Theme.SE98, 1.0, 1.0) })
        {
            ThemeManager.LoadDict(theme, theme == Theme.Dark ? Accent.Green : null);
            Views.Pump(300);
            RightToLeftWindowScenario.Capture(fixture.Window, theme + "-main");
            CheckCentered(fixture.Window, theme + " main window", failures);
            foreach (var dialog in new Window[]
            {
                new ConfirmDialog("Delete this folder?", "", "Delete"), new RenameDialog("Example.txt"), new RunDialog(null),
                new RegistryInputDialog("Name", "Example", "Rename"), new MapDriveDialog(@"\\server\share", new[] { "Z:" }), new TerminalProfilesDialog(), new AppSettingsDialog(),
            })
            {
                Show(dialog, fixture.Window, theme);
                var at = At(dialog);
                if (Math.Abs(at.X - across) > 0.01 || Math.Abs(at.Y - down) > 0.01)
                    failures.Add($"{theme} {dialog.GetType().Name}: {at.X:0.##} in and {at.Y:0.##} down, not {across} and {down}");
                dialog.Close();
            }
            foreach (var dialog in new Window[] { new FolderPickerDialog(fixture.Root), new RegistryValueEditDialog("Example", Microsoft.Win32.RegistryValueKind.String, "Value") })
            {
                Show(dialog, fixture.Window, theme);
                CheckCentered(dialog, theme + " " + dialog.GetType().Name, failures);
                dialog.Close();
            }
        }
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures));
    }

    private static void Show(Window dialog, Window owner, Theme theme)
    {
        dialog.Owner = owner;
        dialog.ShowInTaskbar = false;
        dialog.Show();
        Views.Pump(400);
        RightToLeftWindowScenario.Capture(dialog, theme + "-" + dialog.GetType().Name);
    }

    /// <summary>Where the icon starts inside the title bar's own band.</summary>
    private static Point At(Window window)
    {
        var icon = (FrameworkElement)window.FindName("TitleIcon");
        DependencyObject up = VisualTreeHelper.GetParent(icon);
        while (up is not Border) up = VisualTreeHelper.GetParent(up);
        return icon.TransformToAncestor((Visual)up).Transform(new Point(0, 0));
    }

    private static void CheckCentered(Window window, string name, List<string> failures)
    {
        var icon = (FrameworkElement)window.FindName("TitleIcon");
        var row = (FrameworkElement)VisualTreeHelper.GetParent(icon);
        double above = icon.TransformToAncestor(row).Transform(new Point(0, 0)).Y;
        double below = row.ActualHeight - above - icon.ActualHeight;
        // The classic theme's icon is one pixel shorter than its band, and that pixel goes above it.
        if (Math.Abs(above - below) > 1.01) failures.Add($"{name}: {above:0.##} above the icon and {below:0.##} below");
    }
}
