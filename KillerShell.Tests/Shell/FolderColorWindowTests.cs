using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Media;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using Microsoft.Win32;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class FolderColorWindowTests
{
    [Fact]
    public Task APickedColorReachesEveryFolderOnScreen()
        => RuntimeComponentProcess.Run(nameof(FolderColorScenario));
}

/// <summary>Picks folder colors in App Settings. With KILLERSHELL_UI_EVIDENCE set, the window is saved in each one.</summary>
public static class FolderColorScenario
{
    public static void Run()
    {
        string? before = App.GetSetting(FolderColors.Setting);
        try
        {
            Forget();
            using var fixture = new ShellWindowFixture(new Dictionary<string, string>
                { ["TreePanelOpen"] = "1", ["TreePanelWidth"] = "260", ["BookmarksOpen"] = "1" });
            var window = fixture.Window;
            // A short window, so the tree has something to scroll on any screen.
            window.WindowState = WindowState.Normal;
            window.Width = 1000;
            window.Height = 420;
            foreach (string name in new[] { "Invoices", "Photos", "Work" }) Directory.CreateDirectory(Path.Combine(fixture.Root, name));
            var pane = (FilePane)window.FindName("LeftPane");
            var tree = (ItemsControl)window.FindName("FolderTree");
            var bookmarks = (ItemsControl)window.FindName("BookmarksList");
            window.NewTab_Click(window, new RoutedEventArgs());
            ShellWindowFixture.PumpUntil(() => pane.Tabs.Count == 2 && Drawn(pane.ResultsList).Count(IsFolder) >= 3);
            pane.ResultsList.SelectedIndex = 1;

            // Every folder-shaped picture in the window is the color's own, and there are some in each place.
            void Shows(string color)
            {
                string At() => $"list {Text(pane.ResultsList)}; tabs {Text(pane.TabStrip)}; tree {Text(tree)}; bookmarks {Text(bookmarks)}; recents {Name(((Image)pane.RecentsBtn.Content).Source)}";
                ShellWindowFixture.PumpUntil(() =>
                    Drawn(pane.ResultsList).Count(IsFolder) >= 3 && new DependencyObject[] { pane.TabStrip, tree, bookmarks }.All(part => Drawn(part).Any(IsFolder))
                    && Drawn(window).Where(IsFolder).All(name => name == FolderColors.FileOf(Plain(name), color))
                    && Name(((Image)pane.RecentsBtn.Content).Source) == FolderColors.FileOf("recents_icon", color), diagnostic: At);
                Assert.Equal(1, pane.ResultsList.SelectedIndex);
                TaskbarSettingsScenario.Save(window, "folders-" + color.ToLowerInvariant());
            }
            Shows("Black");
            var scroller = Scroller(tree)!;
            scroller.ScrollToHorizontalOffset(0);
            scroller.ScrollToVerticalOffset(3);
            window.UpdateLayout();
            var at = (scroller.HorizontalOffset, scroller.VerticalOffset);
            Assert.True(at.VerticalOffset > 0, "The tree has nothing to scroll.");

            TaskbarSettingsScenario.Open(window, dialog =>
            {
                var dots = dialog.FolderColorDots.Children.OfType<Button>().ToArray();
                Assert.Equal((9, "Black"), (dots.Length, AutomationProperties.GetName(dots.Single(TaskbarSettingsScenario.IsOn))));
                Assert.Null(App.GetSetting(FolderColors.Setting));   // opening it chooses nothing
                void Samples(string color) => Assert.Equal(
                    new[] { "folder_icon", "documents_folder_icon", "pictures_folder_icon", "music_folder_icon", "downloads_folder_icon" }.Select(icon => color == "Black" ? icon : color.ToLowerInvariant() + "_" + icon),
                    dialog.FolderColorSamples.Children.OfType<Image>().Select(sample => Name(sample.Source)));
                Samples("Black");
                foreach (string color in new[] { "Blue", "Yellow", "Red" })
                {
                    dots.Single(dot => AutomationProperties.GetName(dot) == color).RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
                    Assert.Equal((color, color), (App.GetSetting(FolderColors.Setting), AutomationProperties.GetName(dots.Single(TaskbarSettingsScenario.IsOn))));
                    Samples(color);
                    Shows(color);
                    Assert.Equal((color, at), (color, (scroller.HorizontalOffset, scroller.VerticalOffset)));   // the tree stays where it was
                }
                TaskbarSettingsScenario.Save(dialog, "folders-settings");
            });

            // 98SE keeps its own folders, and the color is back when it goes.
            ThemeManager.Apply(Theme.SE98);
            ShellWindowFixture.PumpUntil(() => Drawn(pane.ResultsList).Any(name => name.Contains("98/")));
            Assert.DoesNotContain(Drawn(window), name => name.StartsWith("red_", StringComparison.Ordinal));
            TaskbarSettingsScenario.Open(window, dialog => Assert.Equal(Visibility.Collapsed, dialog.FolderColorRows.Visibility));
            ThemeManager.Apply(Theme.Light);
            Shows("Red");

            // Another window saved a color and says so.
            App.SetSetting(FolderColors.Setting, "Green");
            SendMessage(new WindowInteropHelper(window).Handle, RegisterWindowMessage("KillerShell_FolderColorChanged"), IntPtr.Zero, IntPtr.Zero);
            Shows("Green");

            // Clear all Data deletes the setting and fills the window again, as opening it does.
            Forget();
            TaskbarSettingsScenario.Open(window, dialog => Assert.Equal("Black",
                AutomationProperties.GetName(dialog.FolderColorDots.Children.OfType<Button>().Single(TaskbarSettingsScenario.IsOn))));
            Shows("Black");
        }
        finally
        {
            if (before != null) App.SetSetting(FolderColors.Setting, before); else Forget();
        }
    }

    private static void Forget()
    {
        using var key = Registry.CurrentUser.OpenSubKey(App.RegKey, writable: true);
        key?.DeleteValue(FolderColors.Setting, throwOnMissingValue: false);
    }

    private static string Plain(string file)
        => FolderColors.Icons.Contains(file) ? file : file.Substring(file.IndexOf('_') + 1);

    private static bool IsFolder(string file) => FolderColors.Icons.Contains(Plain(file));

    private static string Text(DependencyObject? part) => part == null ? "none" : string.Join(",", Drawn(part).Distinct());

    /// <summary>The file an icon came from, below Resources/icons, or nothing for a picture from elsewhere.</summary>
    private static string Name(ImageSource? source)
    {
        string uri = (source as System.Windows.Media.Imaging.BitmapImage)?.UriSource?.ToString() ?? "";
        int at = uri.IndexOf("Resources/icons/", StringComparison.OrdinalIgnoreCase);
        return at < 0 ? "" : Path.ChangeExtension(uri.Substring(at + "Resources/icons/".Length), null);
    }

    private static ScrollViewer? Scroller(DependencyObject at)
        => at as ScrollViewer ?? Enumerable.Range(0, VisualTreeHelper.GetChildrenCount(at)).Select(i => Scroller(VisualTreeHelper.GetChild(at, i))).FirstOrDefault(found => found != null);

    private static List<string> Drawn(DependencyObject part)
    {
        var found = new List<string>();
        void Walk(DependencyObject at)
        {
            if (at is Image { IsVisible: true } image && Name(image.Source) is { Length: > 0 } name) found.Add(name);
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(at); i++) Walk(VisualTreeHelper.GetChild(at, i));
        }
        Walk(part);
        return found;
    }

    [System.Runtime.InteropServices.DllImport("user32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string name);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern IntPtr SendMessage(IntPtr window, uint message, IntPtr wParam, IntPtr lParam);
}
