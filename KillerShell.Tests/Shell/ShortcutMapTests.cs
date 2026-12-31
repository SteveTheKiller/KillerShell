using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class ShortcutMapTests
{
    [Fact]
    public Task ModifierLayersShowPaneAndDetailsShortcuts()
        => RuntimeComponentProcess.Run(nameof(ShortcutMapScenario));
}

public static class ShortcutMapScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        PaneKeyboardScenario.Raise(window, Key.F1, ModifierKeys.None);
        ShellWindowFixture.Click(window, "KsViewKeyboardBtn");
        var host = (StackPanel)window.FindName("ShortcutKeyboardHost");
        // The function row reads the way Windows uses it, with the tools one modifier away.
        VerifyLabels(host, "Str_Ks_Address", "Str_Ks_SwitchPane", "Str_Ks_MenuBar", "Str_Ks_Compact");
        RightToLeftWindowScenario.Capture(window, "shortcut-map");
        var buttons = Descendants(host).OfType<Button>().ToArray();
        buttons.Single(button => Equals(button.Content, "SHIFT")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        // In a folder tab Shift+F3 works on the chosen folder, so the key says that instead of naming the tool.
        VerifyLabels(host, "Str_Menu_AnalyzeStorage", "Str_Ks_SwitchPane", "Str_Ks_Performance", "Str_KS_ReleaseNotes");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-shift");
        buttons.Single(button => Equals(button.Content, "CTRL+SHIFT")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VerifyLabels(host, "Str_Ks_StorageAdmin", "Str_Ks_SplitPane", "Str_Ks_RedoFiles");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-ctrlshift");
        // The keys every Killer app has.
        buttons.Single(button => Equals(button.Content, "ALT+SHIFT")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VerifyLabels(host, "Str_Ks_Theme", "Str_Ks_Language");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-altshift");
        var ctrlAlt = buttons.SingleOrDefault(button => Equals(button.Content, "CTRL+ALT"));
        Assert.NotNull(ctrlAlt);
        ctrlAlt!.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VerifyLabels(host, "Str_Ks_GoPaneSide");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-ctrlalt");

        buttons.Single(button => Equals(button.Content, "CTRL")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        VerifyLabels(host, "Str_Ks_CloseTab", "Str_Tray_Exit");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-ctrl");
        PaneKeyboardScenario.Raise(window, Key.LeftAlt, ModifierKeys.Control | ModifierKeys.Alt);
        VerifyLabels(host, "Str_Ks_GoPaneSide");
        PaneKeyboardScenario.Raise(window, Key.LeftShift, ModifierKeys.Control | ModifierKeys.Alt | ModifierKeys.Shift);
        VerifyLabels(host, "Str_Ks_MoveTabSide");
        RightToLeftWindowScenario.Capture(window, "shortcut-map-ctrlaltshift");
    }

    private static void VerifyLabels(DependencyObject host, params string[] keys)
    {
        // A key has a short name on it. The whole sentence is what a screen reader says, behind the shortcut.
        var spoken = Descendants(host).Select(System.Windows.Automation.AutomationProperties.GetName).ToArray();
        foreach (string key in keys) Assert.Contains(spoken, name => name.EndsWith("   " + MainWindow.LocStatic(key), System.StringComparison.Ordinal));
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var descendant in Descendants(child)) yield return descendant;
        }
    }
}
