using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>A picture of every page of Settings over a made-up PC, without a window. KILLERSHELL_UI_LOOK says which look, as in
/// "Dark EnUS 100 whole": the theme, the language, Windows' scaling, and "usual", "whole" for a page that scrolls drawn whole, or the window's height.
/// KILLERSHELL_UI_FOLD has the keys of headings with commas between, those to open after a + and those to fold after a -, KILLERSHELL_UI_SCROLL how far the page is scrolled, and KILLERSHELL_UI_APPSIZE the app's size in percent.</summary>
public sealed class SettingsSheetTests
{
    [EvidenceFact]
    public Task EveryPageOfSettings() => RuntimeComponentProcess.Run(nameof(SettingsSheetScenario), 240000);
}

public static class SettingsSheetScenario
{
    public static void Run()
    {
        string[] wanted = (Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark EnUS 100 usual").Split(' ');
        var theme = (Theme)Enum.Parse(typeof(Theme), wanted[0]);
        if (!Enum.TryParse(Environment.GetEnvironmentVariable("KILLERSHELL_UI_ACCENT"), out Accent accent)) accent = Accent.Blue;
        double scale = double.Parse(wanted[2], CultureInfo.InvariantCulture) / 100;
        string[] only = [.. wanted.Skip(4)];
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            LayoutDirection.Install();
            ThemeManager.GetSetting = name => name == KillerShell.Controls.FoldSection.Setting ? Environment.GetEnvironmentVariable("KILLERSHELL_UI_FOLD") : null;
            ThemeManager.LoadDict(theme, accent);
            LocaleManager.Apply((Locale)Enum.Parse(typeof(Locale), wanted[1]));
            ThemeManager.LoadDict(theme, accent);   // a new language loads the current theme again
            using var pc = new PretendPc();
            foreach (var entry in SettingsMap.Entries)
            {
                bool other = only.Contains(entry.Parts[0] + ":other");   // the page as it is less often
                if (only.Length > 0 && !other && !only.Contains(entry.Parts[0])) continue;
                pc.Clock = other ? TimeSyncState.Off : TimeSyncState.On;
                pc.NextName = other ? "NEW-PC" : "OFFICE-PC";
                pc.HasBattery = !other;
                pc.Locked = other ? PowerTime.Screen : null;
                var look = new SettingsLook(null);
                look.Dialog.Settings.Open(entry.Parts[0], unfold: false);   // as its tab does
                look.Dialog.FlowDirection = LayoutDirection.Current;   // a window takes it as it opens, and this one never does
                PretendPc.FillOwn(look.Dialog);
                if (scale != 1) VisualTreeHelper.SetRootDpi((FrameworkElement)look.Dialog.Content, new DpiScale(scale, scale));
                look.Dialog.Settings.Refresh();
                look.Settle(350);
                if (other)
                {
                    foreach (var join in MenuBarTabBlendScenario.Descendants<Button>(look.Dialog.Settings).Where(one => AutomationProperties.GetAutomationId(one) == "Join:Example Cafe").ToList()) Views.Click(join);
                    look.Dialog.TaskbarWhich.Visibility = Visibility.Visible;
                    look.Settle(250);
                }
                if (double.TryParse(wanted[3], NumberStyles.None, CultureInfo.InvariantCulture, out double high)) look.Dialog.Height = high;
                if (wanted[3] == "usual") look.Dialog.OpenTall(1032);   // as on a screen of 1920x1080
                if (wanted[3] == "whole") look.Dialog.Height = Math.Min(2600, look.Dialog.Height + look.Dialog.Settings.View.ScrollableHeight);
                if (double.TryParse(Environment.GetEnvironmentVariable("KILLERSHELL_UI_APPSIZE"), NumberStyles.None, CultureInfo.InvariantCulture, out double size)) look.Dialog.FitAppSize(size / 100);   // in percent
                look.Settle(150);
                if (double.TryParse(Environment.GetEnvironmentVariable("KILLERSHELL_UI_SCROLL"), NumberStyles.None, CultureInfo.InvariantCulture, out double down))
                {
                    look.Dialog.Settings.View.ScrollToVerticalOffset(down);
                    look.Settle(150);
                }
                Views.Save((FrameworkElement)look.Dialog.Content, $"{entry.Parts[0]}{(other ? "-other" : "")}-{string.Join("-", wanted.Take(3))}".ToLowerInvariant(), scale);
                look.Close();
            }
        }
        finally { app.Shutdown(); }
    }
}
