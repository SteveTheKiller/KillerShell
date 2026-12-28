using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What a Settings page shows to be copied, such as an address, looks like any text box when it is selected.</summary>
public sealed class SelectedWordsTests
{
    [Fact]
    public Task WordsToCopyAreSelectedAsInATextBoxInEveryTheme() => RuntimeComponentProcess.Run(nameof(SelectedWordsScenario), 120000);
}

public static class SelectedWordsScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            var make = typeof(PcPage).GetMethod("Value", BindingFlags.Static | BindingFlags.NonPublic)!;
            var faults = new List<string>();
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                foreach (Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null])
                {
                    ThemeManager.LoadDict(theme, accent);
                    var value = Look((TextBox)make.Invoke(null, ["10.0.0.5"])!);
                    var box = Look(new TextBox { Style = (System.Windows.Style)app.FindResource("DarkTextBox") });
                    if (value != box) faults.Add($"{theme} {accent}: {value}, and a text box {box}");
                }
            Assert.True(faults.Count == 0, string.Join(Environment.NewLine, faults));
        }
        finally { app.Shutdown(); }
    }

    private static (Color? Fill, Color? Words, double Strength) Look(TextBox box)
        => ((box.SelectionBrush as SolidColorBrush)?.Color, (box.SelectionTextBrush as SolidColorBrush)?.Color, box.SelectionOpacity);
}
