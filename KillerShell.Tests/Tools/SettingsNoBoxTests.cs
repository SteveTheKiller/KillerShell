using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The settings sit straight on the pane under their headings, as in the family's other Settings windows. The pages are
// laid out over a made-up PC and never shown.
public sealed class SettingsNoBoxTests
{
    [Fact]
    public Task NoBoxStandsAroundASetting() => RuntimeComponentProcess.Run(nameof(SettingsNoBoxScenario), 240000);
}

public static class SettingsNoBoxScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            using var pc = new PretendPc();
            var boxed = new List<string>();
            int seen = 0;
            foreach (var entry in SettingsMap.Entries)
            {
                var look = new SettingsLook(entry.Parts[0]);
                PretendPc.FillOwn(look.Dialog);
                look.Dialog.Settings.Refresh();
                look.Settle(350);
                foreach (var setting in look.Parts<FrameworkElement>().Where(part => part is PcRow or CheckBox && Within(part, look.Dialog.Settings)))
                {
                    seen++;
                    // The accent of a ticked box's words would be lost on Trash Polka's ink.
                    if (setting is CheckBox { IsChecked: true, Content: not null } ticked && !ReferenceEquals(ticked.Foreground, app.FindResource("TextBrush")))
                        boxed.Add($"{entry.Parts[0]}: the words of a ticked box aren't in the text's color");
                    if (BoxOver(setting, look.Dialog.Settings) is { } box) boxed.Add($"{entry.Parts[0]}: {setting.GetType().Name} in a {box.ActualWidth:0}x{box.ActualHeight:0} box");
                }
                look.Close();
            }
            Assert.True(seen > 80, "only " + seen + " settings were found");
            Assert.True(boxed.Count == 0, string.Join(Environment.NewLine, boxed.Distinct()));
        }
        finally { app.Shutdown(); }
    }

    private static bool Within(DependencyObject part, DependencyObject page)
    {
        for (var at = part; at != null; at = VisualTreeHelper.GetParent(at)) if (ReferenceEquals(at, page)) return true;
        return false;
    }

    /// <summary>A border around the setting that can be seen, unless it is a table's.</summary>
    private static Border? BoxOver(DependencyObject setting, DependencyObject page)
    {
        Border? found = null;
        for (var at = VisualTreeHelper.GetParent(setting); at != null && !ReferenceEquals(at, page); at = VisualTreeHelper.GetParent(at))
        {
            if (at is ItemsControl) return null;
            if (at is Border box && (Seen(box.Background) || box.BorderThickness != default && Seen(box.BorderBrush))) found ??= box;
        }
        return found;

        static bool Seen(Brush? brush) => brush is { Opacity: > 0 } and not SolidColorBrush { Color.A: 0 };
    }
}
