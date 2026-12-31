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
using RegistryValueKind = Microsoft.Win32.RegistryValueKind;

namespace KillerShell.Tests.Terminal;

/// <summary>Trash Polka's artwork runs through every pane. One in a card or a small window that kept its plain fill
/// stood in it as a gray box.</summary>
[Trait("Category", "Window")]
public sealed class TrashPolkaCardWindowTests
{
    [Fact]
    public Task NoCardOrSmallWindowHasAGrayPane()
        => RuntimeComponentProcess.Run(nameof(TrashPolkaCardScenario), 180000);
}

public static class TrashPolkaCardScenario
{
    private static readonly List<string> Gray = [];

    public static void Run()
    {
        ThemeManager.ApplyAccent(Theme.TrashPolka, Accent.Red);
        ThemeManager.Apply(Theme.TrashPolka);
        ThemeMotif.EnableForAllWindows();   // as the app does at startup
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        Views.Pump(700);

        Call(window, "ShowAboutOverlay");
        Look(window, "AboutOverlay");
        var notes = ReleaseNotes.FromChangelog("""
            ## [9.9.9] - 2026-01-01

            Contoso Tools 9.9.9 opens faster and remembers more.

            ### Added
            - A longer line about the first thing that is new, so that it takes two rows of the card and the pane has some height.
            - The second thing that is new.
            - The third thing that is new.
            """, "9.9.9");
        Call(window, "ShowWhatsNew", notes!);
        Look(window, "WhatsNewOverlay");
        Call(window, "Shortcuts_Click", window, new RoutedEventArgs());
        Look(window, "ShortcutsOverlay");

        var entry = new EventLogEntryInfo("Application", "Information", new DateTime(2026, 1, 1), "Contoso", 1, "", "Message", "", "", "", "", "", "", "", "", "<Event><System/></Event>");
        var copy = (Window)Activator.CreateInstance(typeof(FileOpDialog), BindingFlags.Instance | BindingFlags.NonPublic, null, ["Str_Fo_Copying"], null)!;
        ((UIElement)copy.FindName("ConflictView")).Visibility = Visibility.Visible;
        ((TextBlock)copy.FindName("ConflictTitle")).Text = "setlist.txt";
        ((TextBlock)copy.FindName("TargetInfo")).Text = ((TextBlock)copy.FindName("SourceInfo")).Text = "12 KB, 1/1/2026";
        var xml = new EventDetailsDialog([entry], 0);
        ((UIElement)xml.FindName("FormattedScroll")).Visibility = Visibility.Collapsed;
        ((UIElement)xml.FindName("XmlHost")).Visibility = Visibility.Visible;
        foreach (var (name, dialog) in new (string, Window)[]
        {
            ("settings", new AppSettingsDialog()), ("confirm", new ConfirmDialog("Delete setlist.txt?", "It can't be brought back.", "Delete", "Cancel")),
            ("event", new EventDetailsDialog([entry], 0)), ("event-xml", xml),
            ("process", new ProcessDetailsDialog([new ProcessInfo(42) { Name = "contoso.exe" }], 0)), ("service", new ServiceDetailsDialog([new ServiceInfo("Contoso")], 0)),
            ("copy-conflict", copy), ("rename", new RenameDialog("setlist.txt")), ("run", new RunDialog(null)), ("map-drive", new MapDriveDialog(@"\\server\share", ["Z:"])),
            ("registry-name", new RegistryInputDialog("Name", "Example", "Rename")), ("registry-value", new RegistryValueEditDialog("Example", RegistryValueKind.String, "text")),
            ("registry-bytes", new RegistryValueEditDialog("Example", RegistryValueKind.Binary, new byte[64])), ("terminal-profiles", new TerminalProfilesDialog()),
            ("folder-picker", new FolderPickerDialog(fixture.Root)), ("file-picker", new FileDialog()),
        })
        {
            dialog.WindowStartupLocation = WindowStartupLocation.Manual;
            dialog.Left = dialog.Top = -24000;
            dialog.ShowActivated = dialog.ShowInTaskbar = false;
            dialog.Show();
            Views.Pump(700);
            Views.Save((FrameworkElement)dialog.Content, "polka-" + name);
            Check((FrameworkElement)dialog.Content, name);
            if (!Inked((FrameworkElement)dialog.Content, dialog.ActualHeight - 40)) Gray.Add(name + ": no artwork around its panes.");
            dialog.Close();
        }
        Assert.True(Gray.Count == 0, string.Join(Environment.NewLine, Gray));
    }

    private static void Call(MainWindow window, string method, params object[] with)
        => typeof(MainWindow).GetMethod(method, BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(window, with);

    private static void Look(MainWindow window, string overlay)
    {
        var card = (FrameworkElement)window.FindName(overlay);
        Views.Pump(900);
        Assert.True(card.IsVisible, overlay + " didn't open.");
        Views.Save(card, "polka-" + overlay.Replace("Overlay", "").ToLowerInvariant());
        Check(card, overlay);
        card.Visibility = Visibility.Collapsed;
        Views.Pump(100);
    }

    /// <summary>Something as big as the window has the artwork. A window's own background can't have it.</summary>
    private static bool Inked(DependencyObject at, double high)
        => at is FrameworkElement part && part.ActualHeight >= high && ThemeMotif.GetPart(part) != MotifPart.None
            || Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(at)).Any(i => Inked(VisualTreeHelper.GetChild(at, i), high));

    /// <summary>Every pane that still has the theme's plain gray. What a person clicks or types in keeps its own fill, and one
    /// under a pane with the artwork, there for its shadow, isn't seen.</summary>
    private static void Check(FrameworkElement root, string name)
    {
        var plain = ((SolidColorBrush)root.FindResource("PaneBrush")).Color;
        bool Covered(FrameworkElement pane) => VisualTreeHelper.GetParent(pane) is Panel panel && panel.Children.OfType<FrameworkElement>()
            .SkipWhile(other => other != pane).Skip(1).Any(over => over.IsVisible && ThemeMotif.GetPart(over) != MotifPart.None && over.RenderSize == pane.RenderSize);
        void Down(DependencyObject at, string where)
        {
            // PaneShade only casts the shadow of the pane right over it, which is looked at by itself.
            if (at is UIElement { IsVisible: false } or ButtonBase or TextBoxBase or PasswordBox or ComboBox or ScrollBar or SlideSwitch or PaneShade) return;
            if (at is FrameworkElement { Name.Length: > 0 } named) where = named.Name;
            var fill = at switch { Border border => border.Background, Panel panel => panel.Background, _ => null };
            if (fill is SolidColorBrush { Color: var color } && color == plain && at is FrameworkElement { ActualWidth: >= 100, ActualHeight: >= 24 } pane && !Covered(pane))
                Gray.Add($"{name}: a gray pane of {pane.ActualWidth:0}x{pane.ActualHeight:0} in {where}.");
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Down(VisualTreeHelper.GetChild(at, i), where);
        }
        Down(root, "");
    }
}
