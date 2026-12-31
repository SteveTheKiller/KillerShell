using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>What a button on the taskbar says with its color can be told apart, and its words can be read, in every theme and accent.</summary>
public sealed class BarColorTests
{
    [Fact]
    public Task EveryStateOfAButtonIsToldApart() => RuntimeComponentProcess.Run(nameof(BarColorScenario), 120000);
}

public static class BarColorScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var faults = new List<string>();
        try
        {
            foreach (Theme theme in Enum.GetValues(typeof(Theme)))
                foreach (Accent? accent in ThemeManager.SupportsAccents(theme) ? Enum.GetValues(typeof(Accent)).Cast<Accent?>() : [null])
                {
                    ThemeManager.LoadDict(theme, accent);
                    if (theme == Theme.SE98)
                    {
                        Assert.Same(app.FindResource("TextBrush"), app.FindResource("BarFrontTextBrush"));
                        Assert.Same(app.FindResource("SelectionFg"), app.FindResource("BarAttentionTextBrush"));
                        continue;
                    }
                    Color Of(string key) => ColorContrast.Middle(app.FindResource(key));
                    void Apart(string one, string other, double least)
                    {
                        double closest = BarColors.Along(app.FindResource(other)).Min(color => ColorContrast.Apart(Of(one), color));
                        if (closest < least) faults.Add($"{theme} {accent}: {one} and {other} are {closest:0} apart");
                    }
                    void Reads(string words, string on)
                    {
                        double contrast = ColorContrast.Contrast(Of(words), Of(on));
                        if (contrast < (on == "BarHoverBrush" && theme is Theme.Decay or Theme.Sepulchre ? 4.2 : 4.5)) faults.Add($"{theme} {accent}: {words} on {on} has a contrast of {contrast:0.0}");
                    }
                    Apart("BarPaperBrush", "FooterBackgroundBrush", 3.5);
                    Apart("BarHoverBrush", "FooterBackgroundBrush", 9);
                    Apart("BarHoverBrush", "BarPaperBrush", 6);
                    Apart("BarHoverBrush", "SelectionBg", theme == Theme.Decay ? 4.5 : 6);   // as far as its words can still be read
                    Apart("BarPressedBrush", "BarHoverBrush", 6);
                    // An amber or a red accent is the close call.
                    Apart("BarAttentionBrush", "SelectionBg", 22);
                    Apart("BarAttentionBrush", "BarAdminFrontBrush", 22);
                    Apart("BarAdminFrontBrush", "SelectionBg", 14);
                    Apart("BarAdminBrush", "BarPaperBrush", 14);
                    Apart("BarAdminHoverBrush", "BarAdminBrush", 6);
                    foreach (string on in new[] { "BarPaperBrush", "BarHoverBrush", "BarPressedBrush", "BarAdminBrush", "BarAdminHoverBrush" }) Reads("TextBrush", on);
                    Reads("BarFrontTextBrush", "SelectionBg");
                    Reads("BarAttentionTextBrush", "BarAttentionBrush");
                    Reads("BarAdminFrontTextBrush", "BarAdminFrontBrush");
                }
            Assert.True(faults.Count == 0, faults.Count + " faults\n" + string.Join("\n", faults));
        }
        finally { app.Shutdown(); }
    }
}
