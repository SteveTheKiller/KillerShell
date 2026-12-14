using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Trait("Category", "Window")]
public sealed class FileDialogWindowTests
{
    [Fact]
    public Task TheFileDialogKeepsItsPathLeftToRightAndNamesItsControlsInEveryLanguage()
        => RuntimeComponentProcess.Run(nameof(FileDialogWindowScenario), 120000);
}

/// <summary>
/// The file dialog opened over the shell in English and in Arabic, on the default theme and on 98SE.
/// In a right-to-left window its path box and chevron still read left to right, and the path box, the
/// sort button and the file list carry their own screen reader names in the current language. With
/// KILLERSHELL_UI_EVIDENCE set, each dialog is saved as a picture.
/// </summary>
public static class FileDialogWindowScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture();
        var window = fixture.Window;
        LayoutDirection.Install();
        foreach (string file in new[] { "notes.txt", "report.pdf", "photo.png" })
            File.WriteAllText(Path.Combine(fixture.Root, file), "x");
        Directory.CreateDirectory(Path.Combine(fixture.Root, "Projects (old)"));

        foreach (var (locale, direction) in new[] { (Locale.EnUS, FlowDirection.LeftToRight), (Locale.Ar, FlowDirection.RightToLeft) })
        {
            LocaleManager.Apply(locale);
            ShellWindowFixture.PumpUntil(() => window.FlowDirection == direction);
            foreach (Theme theme in new[] { Theme.Dark, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                Open(window, fixture.Root, direction, LocaleManager.LanguageTag + "-filedialog-" + theme);
            }
            ThemeManager.Apply(Theme.Dark);
            OpenFolderPicker(window, fixture.Root, LocaleManager.LanguageTag + "-folderpicker");
        }
        ThemeManager.Apply(Theme.Dark);
        LocaleManager.Apply(Locale.EnUS);
        ShellWindowFixture.PumpUntil(() => window.FlowDirection == FlowDirection.LeftToRight);
    }

    private static void Open(Window owner, string folder, FlowDirection direction, string name)
    {
        var dialog = new FileDialog(FileDialogMode.Save)
        {
            Title = Text(owner, "Str_Ed_SaveAs"),
            InitialDirectory = folder,
            FileName = "export.txt",
            Filter = Text(owner, "Str_Pc_TextFiles") + "|*.txt|" + Text(owner, "Str_Ed_AllFiles") + "|*.*",
            ShowInTaskbar = false,
        };
        Exception? failure = null;
        // ShowDialog runs its own loop, so the checks run inside it and close the dialog when done.
        owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                var fade = (FrameworkElement)dialog.FindName("RootFade");
                var list = (ListBox)dialog.FindName("FileList");
                // The Projects folder and notes.txt, the one file the *.txt filter lets through.
                ShellWindowFixture.PumpUntil(() => dialog.IsLoaded && fade.Opacity >= 1 && list.Items.Count == 2,
                    diagnostic: () => $"opacity {fade.Opacity}, rows {list.Items.Count}");
                Assert.Equal(direction, dialog.FlowDirection);

                var path = (FrameworkElement)dialog.FindName("PathBox");
                var chevron = (FrameworkElement)dialog.FindName("RecentsBtn");
                Assert.Equal(FlowDirection.LeftToRight, path.FlowDirection);
                Assert.Equal(FlowDirection.LeftToRight, chevron.FlowDirection);

                Assert.Equal(Text(dialog, "Str_FD_Location"), AutomationProperties.GetName(path));
                Assert.Equal(Text(dialog, "Str_FD_Sort"), AutomationProperties.GetName((DependencyObject)dialog.FindName("SortButton")));
                Assert.Equal(Text(dialog, "Str_FD_Files"), AutomationProperties.GetName(list));
                Assert.Equal(Text(dialog, "Str_TT_RecentLocations"), AutomationProperties.GetName(chevron));

                // Names, sizes and dates carry the invisible marks that keep them in order in a right-to-left window:
                // "Projects (old)" drew as "(Projects (old", "1 B" as "B 1", and the date and time changed places.
                ((Button)dialog.FindName("ViewDetailsBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                list.SelectedIndex = 1;
                ShellWindowFixture.PumpUntil(() => Texts(list).Contains("‎1 B‎"), diagnostic: () => string.Join(", ", Texts(list)));
                string written = File.GetLastWriteTime(Path.Combine(folder, "notes.txt")).ToString("yyyy-MM-dd HH:mm", System.Globalization.CultureInfo.InvariantCulture);
                Assert.Contains("‎Projects (old)‎", Texts(list));
                Assert.Contains("‎" + written + "‎", Texts(list));
                Assert.Equal("‎1 B  |  " + written + "‎", ((TextBlock)dialog.FindName("SelMeta")).Text);
                Assert.Equal("‎notes.txt‎", ((TextBlock)dialog.FindName("SelName")).Text);

                // Quick Access gives Music and Videos their Windows names; the list shows them in the app's language.
                var places = (ListBox)dialog.FindName("PlacesList");
                ShellWindowFixture.PumpUntil(() => places.Items.Count > 0);
                foreach (var (special, key) in new[] { (Environment.SpecialFolder.MyMusic, "Str_QA_Music"), (Environment.SpecialFolder.MyVideos, "Str_QA_Videos") })
                    foreach (var place in places.Items.Cast<KillerShell.Controls.PickerPlace>().Where(p => p.Path == Environment.GetFolderPath(special)))
                        Assert.Equal(Text(dialog, key), place.Label);
                Assert.DoesNotContain(places.Items.Cast<KillerShell.Controls.PickerPlace>(), place => place.Label.EndsWith("Fixed"));

                RightToLeftWindowScenario.AssertTheScreensLeftEdgeSizesLeft(dialog);
                RightToLeftWindowScenario.Capture(dialog, name);
            }
            catch (Exception error) { failure = error; }
            finally { dialog.Close(); }
        }));
        dialog.ShowDialog(owner);
        if (failure != null) throw failure;
    }

    private static void OpenFolderPicker(Window owner, string folder, string name)
    {
        var dialog = new FolderPickerDialog(folder) { Owner = owner, ShowInTaskbar = false };
        Exception? failure = null;
        owner.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
        {
            try
            {
                var list = (ListBox)dialog.FindName("FolderList");
                ShellWindowFixture.PumpUntil(() => dialog.IsLoaded && list.Items.Count == 4, diagnostic: () => $"rows {list.Items.Count}");
                ((Button)dialog.FindName("ViewDetailsBtn")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                list.SelectedIndex = 1;
                ShellWindowFixture.PumpUntil(() => Texts(list).Contains("‎1 B‎"), diagnostic: () => string.Join(", ", Texts(list)));
                Assert.Contains("‎Projects (old)‎", Texts(list));
                Assert.StartsWith("‎1 B  |  2", ((TextBlock)dialog.FindName("SelMeta")).Text);
                Views.Pump(400);
                RightToLeftWindowScenario.Capture(dialog, name);
            }
            catch (Exception error) { failure = error; }
            finally { dialog.Close(); }
        }));
        dialog.ShowDialog();
        if (failure != null) throw failure;
    }

    private static string[] Texts(DependencyObject parent)
        => RightToLeftWindowScenario.Descendants<TextBlock>(parent).Select(text => text.Text).ToArray();

    private static string Text(FrameworkElement scope, string key)
    {
        var text = scope.TryFindResource(key) as string;
        Assert.False(string.IsNullOrEmpty(text), key + " is missing");
        return text!;
    }
}
