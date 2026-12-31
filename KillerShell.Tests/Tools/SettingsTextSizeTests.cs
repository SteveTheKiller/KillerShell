using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Controls;
using KillerShell.Services;
using KillerShell.Tools;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Every page of Settings has the size of text the rest of the app has, and the wheel over the wordmark sizes the app.</summary>
public sealed class SettingsTextSizeTests
{
    [Fact]
    public Task SettingsAreAsLargeAsTheRestOfTheApp() => RuntimeComponentProcess.Run(nameof(SettingsTextSizeScenario), 240000);
}

public static class SettingsTextSizeScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict(Theme.Dark, Accent.Blue);
            using var pc = new PretendPc();
            var wrong = new List<string>();
            int seen = 0;
            foreach (string page in new[] { "general", "taskbar", "sound", "mouse", "notifications", "network" })
            {
                var look = new SettingsLook(page);
                PretendPc.FillOwn(look.Dialog);
                look.Dialog.Settings.Refresh();
                look.Settle(300);
                foreach (var check in look.Parts<CheckBox>().Where(check => check.IsVisible || check.ActualHeight > 0))
                {
                    seen++;
                    if (check.FontSize != 12) wrong.Add($"{page}: {check.Name} is {check.FontSize}");
                }
                foreach (var row in look.Parts<PcRow>().Where(row => row.ActualHeight > 0))
                {
                    seen++;
                    if (row.Title.FontSize != 12) wrong.Add($"{page}: {row.Title.Text} is {row.Title.FontSize}");
                }
                foreach (var heading in look.Parts<FoldHeading>().Where(heading => heading.Parent is not SideSection))   // those of the sidebar are larger
                    if (heading.Words.FontSize > 14) wrong.Add($"{page}: the heading {heading.Words.Text} is {heading.Words.FontSize}");
                look.Close();
            }
            Assert.True(seen > 25, "only " + seen + " settings were found");
            Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong.Distinct()));

            // The main window's wordmark takes the wheel for the app's size, and so does this one.
            var settings = new SettingsLook("general");
            var turned = new List<int>();
            settings.Dialog.SizeWheel = e => { turned.Add(e.Delta); e.Handled = true; };
            foreach (var over in new UIElement[] { settings.Dialog.TitleParts, settings.Dialog.SettingsCaption, settings.Dialog.TitleIcon })
                over.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = UIElement.MouseWheelEvent });
            Assert.Equal([120, 120, 120], turned);
            Assert.NotNull(settings.Dialog.TitleParts.Background);   // between the letters too
            settings.Close();
        }
        finally { app.Shutdown(); }
    }
}
