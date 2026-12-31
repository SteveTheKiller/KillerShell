using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>The Animations setting covers the main window: nothing slides at Fades only, and at Off nothing fades either.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class MotionSettingWindowTests
{
    [Fact]
    public Task TheMainWindowFollowsTheAnimationsSetting()
        => RuntimeComponentProcess.Run(nameof(MotionSettingScenario), timeoutMilliseconds: 90000);
}

public static class MotionSettingScenario
{
    private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        window.Width = 1300;
        window.Height = 760;
        window.UpdateLayout();
        foreach (string name in new[] { "Music", "Photos", "Projects", "Scripts" })
        {
            string folder = Path.Combine(fixture.Root, name);
            Directory.CreateDirectory(folder);
            File.WriteAllText(Path.Combine(folder, name + ".txt"), name);
            window.OpenFolderTabLeft(folder);
            ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Title == name && window.Pane.Active.Results.Count == 1);
        }

        var failures = new List<string>();
        foreach (string level in new[] { Motion.Subtle, Motion.Off })
        {
            App.SetSetting(Motion.LevelSetting, level);
            Motion.Apply();
            try
            {
                var bookmarks = (FrameworkElement)window.FindName("BookmarksPanel");
                for (int press = 0; press < 2; press++)
                {
                    ShellWindowFixture.Click(window, "BookmarksBtn");
                    if (bookmarks.HasAnimatedProperties) failures.Add(level + ": the bookmarks panel slides");
                    Rest(window);
                }

                Call(window, "ShowResultFilterBar");
                var bar = window.Pane.ResultFilterBar;
                if (bar.RenderTransform is TranslateTransform { HasAnimatedProperties: true }) failures.Add(level + ": the filter bar slides");
                Rest(window);
                bar.Visibility = Visibility.Collapsed;

                var advanced = (FrameworkElement)window.FindName("AdvancedPanel");
                for (int press = 0; press < 2; press++)
                {
                    bool opens = advanced.Visibility != Visibility.Visible;
                    Call(window, "AdvancedToggle_Click", window, null);
                    Rest(window, 40);
                    if (opens && !double.IsPositiveInfinity(advanced.MaxHeight)) failures.Add(level + ": the advanced section slides open");
                    if (!opens && level == Motion.Off && advanced.Visibility != Visibility.Collapsed) failures.Add(level + ": the advanced section takes time to close");
                    Rest(window);
                }

                var tab = window.Pane.Tabs.Last();
                var chip = (FrameworkElement)window.Pane.TabStrip.ItemContainerGenerator.ContainerFromItem(tab);
                chip.RenderTransform = new TranslateTransform(30, 0);
                Call(window, "SettleDraggedTab", tab);
                if (chip.RenderTransform is TranslateTransform { X: not 0 }) failures.Add(level + ": a dropped tab slides into its place");
                Rest(window);

                if (level == Motion.Off)
                {
                    var closing = window.Pane.Tabs.Last();
                    var going = (FrameworkElement)window.Pane.TabStrip.ItemContainerGenerator.ContainerFromItem(closing);
                    bool faded = false;
                    void Look(object? sender, EventArgs e) => faded |= going.Opacity is > 0 and < 1;
                    CompositionTarget.Rendering += Look;
                    window.CloseTab_Click(new Button { Tag = closing }, new RoutedEventArgs(Button.ClickEvent));
                    ShellWindowFixture.PumpUntil(() => !window.Pane.Tabs.Contains(closing));
                    CompositionTarget.Rendering -= Look;
                    if (faded) failures.Add(level + ": a closed tab fades");
                }
            }
            finally
            {
                App.SetSetting(Motion.LevelSetting, "");
                Motion.Apply();
            }
        }

        // The Performance page's graphs slide and its numbers count between samples only at Fades and slides,
        // and only on a PC with a graphics card.
        window.OpenPerformanceMonitor();
        ShellWindowFixture.PumpUntil(() => window.Pane.Active?.Perf != null);
        var perf = window.Pane.Active!.Perf!;
        var moving = (System.Windows.Threading.DispatcherTimer)perf.GetType().GetField("_motion", Inside)!.GetValue(perf)!;
        // They rest while nobody can see the window, and slide again once somebody can.
        foreach (var (level, card, seen) in new[] { (Motion.Full, true, true), (Motion.Subtle, true, true), (Motion.Off, true, true), (Motion.Full, false, true),
            (Motion.Full, true, false), (Motion.Full, true, true) })
        {
            KillerShell.Tools.PerformanceMonitorControl.GraphicsCard = card;
            KillerShell.Tools.PerformanceMonitorControl.CanBeSeen = _ => seen;
            App.SetSetting(Motion.LevelSetting, level);
            Motion.Apply();
            Rest(window, 1500);   // a sample already on its way finishes first
            // The page's first reading can take a while, so the case that slides comes first and gets longer.
            bool slides = level == Motion.Full && card && seen, moved = false;
            for (int look = 0; look < (slides ? 200 : 30) && !(slides && moved); look++)
            {
                Rest(window, 100);
                moved |= moving.IsEnabled;
            }
            if (moved != slides) failures.Add(level + (card ? "" : " without a graphics card") + (seen ? "" : " with nobody looking") + (moved ? ": the performance graphs slide" : ": the performance graphs stand still"));
        }
        App.SetSetting(Motion.LevelSetting, "");
        Motion.Apply();
        Assert.True(failures.Count == 0, string.Join(Environment.NewLine, failures.Distinct()));
    }

    private static void Rest(MainWindow window, int milliseconds = 300) => TrashPolkaTabSeamScenario.Settle(window, milliseconds);

    private static void Call(MainWindow window, string method, params object?[] with)
        => typeof(MainWindow).GetMethod(method, Inside)!.Invoke(window, with);
}
