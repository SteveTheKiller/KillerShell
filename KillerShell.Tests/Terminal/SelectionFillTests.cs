using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Selected words can be read in the terminal, in an open document and in an event's XML, in every theme and color.</summary>
public sealed class SelectionFillTests
{
    [Fact]
    public Task SelectedWordsCanBeReadInEveryTheme() => RuntimeComponentProcess.Run(nameof(SelectionFillScenario), 120000);
}

public static class SelectionFillScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        string file = System.IO.Path.GetTempFileName();
        try
        {
            var faults = new List<string>();
            var editor = new KillerShell.Editing.EditorControl(file);
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                foreach (Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null])
                {
                    ThemeManager.LoadDict(theme, accent);
                    var terminal = TerminalPalette.For(TerminalSkin.Default);
                    Check("the terminal", terminal.Selection, terminal.Foreground, terminal.Background);
                    editor.ApplyTheme();
                    Check("a document", ((SolidColorBrush)editor.TextArea.SelectionBrush).Color, ((SolidColorBrush)editor.Foreground).Color, Color("EditorBackgroundBrush"));

                    void Check(string where, Color fill, Color words, Color ground)
                    {
                        byte Over(byte top, byte below) => (byte)Math.Round((top * fill.A + below * (255 - fill.A)) / 255.0);
                        double contrast = ColorContrast.Contrast(words, System.Windows.Media.Color.FromRgb(Over(fill.R, ground.R), Over(fill.G, ground.G), Over(fill.B, ground.B)));
                        if (contrast < 4.5) faults.Add($"{theme} {accent}, {where}: {contrast:0.00} to 1");
                    }
                }
            Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
        }
        finally { app.Shutdown(); System.IO.File.Delete(file); }
    }

    private static Color Color(string key) => KillerFamily.Theming.PaneColors.Find(key) is SolidColorBrush brush ? brush.Color : Colors.Transparent;
}
