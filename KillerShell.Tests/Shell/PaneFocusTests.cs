using System;
using System.Collections.Generic;
using System.IO.Packaging;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using KillerFamily.Accessibility;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What fills a tab has no frame around it when a key puts the keyboard there. A button and a row keep theirs. Opens no window.</summary>
public sealed class PaneFocusTests
{
    [Fact]
    public Task ThePanesHaveNoFrameAndTheButtonsDo() => RuntimeComponentProcess.Run(nameof(PaneFocusScenario), 120000);
}

public static class PaneFocusScenario
{
    public static void Run()
    {
        PackUriHelper.Create(new Uri("http://localhost/"));
        var app = RuntimeComponentProcess.StartApplication();
        MainWindow? window = null;
        try
        {
            ThemeManager.GetSetting = key => key switch
            {
                "HomeFolder" => System.IO.Path.GetTempPath(),
                "TreePanelOpen" => "1",
                "RememberTabs" or "CheckForUpdatesOnStartup" or "CloseToTray" => "0",
                "EscQuit" => "1",
                _ => null,
            };
            FolderColors.Saved = _ => null;
            ThemeManager.Initialize();
            window = new MainWindow();
            var content = (FrameworkElement)window.Content;
            Views.Pump(500);
            content.Measure(new Size(1000, 640));
            content.Arrange(new Rect(0, 0, 1000, 640));
            content.UpdateLayout();

            // The editor hands the keyboard on to its text at once, so only that one could have a frame.
            var panes = new List<Control> { new TextEditor().TextArea };
            var inside = Under(content).OfType<Control>().Where(control => control.Focusable).ToList();
            panes.AddRange(inside.Where(control => control is ListBox or TreeView));
            Assert.Contains(panes, pane => pane is ListBox);
            Assert.Contains(panes, pane => pane is TreeView);
            Assert.Equal("", Wrong(panes, control => control.FocusVisualStyle == AccessibleControls.PaneFocusStyle));

            var buttons = inside.OfType<Button>().ToList();
            Assert.NotEmpty(buttons);
            Assert.Equal("", Wrong(buttons, control => control.FocusVisualStyle != null && control.FocusVisualStyle != AccessibleControls.PaneFocusStyle));
        }
        finally
        {
            window?.Close();
            app.Shutdown();
        }
    }

    /// <summary>The names of those that aren't as they should be, after what KillerShell does to every control it shows.</summary>
    private static string Wrong(IEnumerable<Control> controls, Func<Control, bool> right)
        => string.Join(", ", controls.Where(control =>
        {
            AccessibleControls.Prepare(control);
            return !right(control);
        }).Select(control => control.GetType().Name + " " + control.Name));

    private static IEnumerable<DependencyObject> Under(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
        {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var below in Under(child)) yield return below;
        }
    }
}
