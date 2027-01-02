using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>
/// The New menu and renaming several files at once, in a real window on real files. Undoing a new file uses the Recycle Bin, so it
/// refuses the development machine. With KILLERSHELL_UI_EVIDENCE set, the cards and dialogs are saved as pictures.
/// </summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class MakeAndRenameTests
{
    [Fact]
    public Task NewFilesAreMadeAndSeveralAreRenamedTogether()
        => RuntimeComponentProcess.Run(nameof(MakeAndRenameScenario), 120000);
}

public static class MakeAndRenameScenario
{
    public static void Run()
    {
        Safety.TestMachine.Require();
        // Windows itself adds no file type that the New menu offers, so without this the test needs a program that does.
        using var added = new AddedFileType();
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture(new Dictionary<string, string> { ["ResultsViewL"] = "2" });
        var window = fixture.Window;
        var pane = (FilePane)window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        window.Width = 1100;
        window.Height = 640;
        foreach (string name in new[] { "IMG_0412.jpg", "IMG_0413.jpg", "beach.png" }) File.WriteAllText(In(name), name);
        window.GoToFolder(fixture.Root);
        ShellWindowFixture.PumpUntil(() => string.Equals(pane.Active.CurrentFolder, fixture.Root, StringComparison.OrdinalIgnoreCase) && Listed("beach.png"));
        // Read in the background, once the window is at rest.
        ShellWindowFixture.PumpUntil(() => NewFiles.Registered.Any(type => type.Extension == added.Extension), limitMilliseconds: 30000);

        // The card, and what New offers on this PC.
        pane.ResultsList.SelectedItems.Clear();
        Views.OpenMenu(pane);
        Assert.Equal(["paste", "newfolder", "new"], Views.Commands(menu).Take(3));
        var rows = Rows();
        Assert.Equal([".txt", ".lnk", ".zip"], rows.Take(3).Select(row => (string)row.Tag));
        Assert.Contains(rows.Skip(3), row => (string)row.Tag == added.Extension);
        Assert.All(rows, row => Assert.NotNull(((Image)row.Icon).Source));
        Assert.Equal(rows.Count, rows.Select(row => row.Tag).Distinct().Count());
        ShowNew("new-menu");

        // A zip, which one undo takes away again.
        Answer("Photos.zip", "new-zip-name");
        Pick(".zip");
        ShellWindowFixture.PumpUntil(() => File.Exists(In("Photos.zip")) && Listed("Photos.zip"));
        using (var zip = ZipFile.OpenRead(In("Photos.zip"))) Assert.Empty(zip.Entries);
        Views.OpenMenu(pane);
        Assert.Equal("Undo new file", System.Windows.Automation.AutomationProperties.GetName(Views.Tile(menu, "undo")));
        Views.Click(Views.Tile(menu, "undo"));
        ShellWindowFixture.PumpUntil(() => !File.Exists(In("Photos.zip")));

        // A shortcut. A location with nothing there leaves the box open and says so.
        Answer(In("beach.png"), "new-shortcut", wrongFirst: In("nowhere.png"));
        Pick(".lnk");
        ShellWindowFixture.PumpUntil(() => File.Exists(In("beach.lnk")));
        Assert.Equal(In("beach.png"), ShortcutTarget.RawPath(In("beach.lnk")), ignoreCase: true);
        File.Delete(In("beach.lnk"));

        // Three files, picked from the bottom up, take their numbers from the top down.
        ShellWindowFixture.PumpUntil(() => !Listed("beach.lnk") && pane.Active.Results.Count == 3);
        string[] shown = [.. pane.ResultsList.Items.OfType<SearchResult>().Select(row => row.FileName)];
        pane.ResultsList.SelectedItems.Clear();
        foreach (var row in pane.ResultsList.Items.OfType<SearchResult>().Reverse().ToList()) pane.ResultsList.SelectedItems.Add(row);
        Answer("Trip", "rename-several");
        window.RenameSelection();
        ShellWindowFixture.PumpUntil(() => pane.Active.Results.Count == 3 && pane.Active.Results.All(row => row.FileName.StartsWith("Trip (")));
        for (int i = 0; i < 3; i++) Assert.Equal(shown[i], File.ReadAllText(In($"Trip ({i + 1}){Path.GetExtension(shown[i])}")));
        pane.ResultsList.SelectedItems.Clear();
        Views.OpenMenu(pane);
        Views.Click(Views.Tile(menu, "undo"));
        ShellWindowFixture.PumpUntil(() => shown.All(name => File.Exists(In(name)) && Listed(name)));

        foreach (var locale in new[] { Locale.De, Locale.Ar })
        {
            LocaleManager.Apply(locale);
            window.RelocalizeDynamicUi();
            Views.Pump(400);
            Views.OpenMenu(pane);
            ShowNew($"new-menu-{locale}".ToLowerInvariant());
        }
        LocaleManager.Apply(Locale.EnUS);
        window.RelocalizeDynamicUi();

        string In(string name) => Path.Combine(fixture.Root, name);
        bool Listed(string name) => pane.Active.Results.Any(row => row.FileName == name);
        List<MenuItem> Rows() => [.. CardMenus.Commands(menu).OfType<MenuItem>()];

        void Pick(string extension)
        {
            Views.OpenMenu(pane);
            Rows().Single(row => (string)row.Tag == extension).RaiseEvent(new RoutedEventArgs(MenuItem.ClickEvent));
        }

        void ShowNew(string picture)
        {
            menu.PlacementTarget = window;
            menu.IsOpen = true;
            Views.Pump(500);
            Views.Save(menu, picture + "-card");
            Views.Click(Views.Tile(menu, "new"));
            Views.Pump(500);
            var flyout = Assert.IsType<ContextMenu>(Rows()[0].Parent);
            Assert.True(flyout.IsOpen);
            Views.Save(flyout, picture);
            flyout.IsOpen = false;
            menu.IsOpen = false;
            Views.Pump(200);
        }
    }

    /// <summary>A file type that a program could have added to the New menu, for this account alone. Its name is made up anew each
    /// time, so nothing that was there before is touched, and it is gone again whether the test passes or not.</summary>
    private sealed class AddedFileType : IDisposable
    {
        internal string Extension { get; } = ".ks" + Guid.NewGuid().ToString("N");

        internal AddedFileType()
        {
            Safety.TestMachine.Require();
            using var key = Microsoft.Win32.Registry.CurrentUser.CreateSubKey(@"Software\Classes\" + Extension + @"\ShellNew");
            key.SetValue("NullFile", "");
        }

        public void Dispose() => Microsoft.Win32.Registry.CurrentUser.DeleteSubKeyTree(@"Software\Classes\" + Extension, throwOnMissingSubKey: false);
    }

    /// <summary>Answers the next box that asks for a name or a location.</summary>
    private static void Answer(string text, string picture, string? wrongFirst = null)
    {
        var timer = new DispatcherTimer(DispatcherPriority.Background) { Interval = TimeSpan.FromMilliseconds(100) };
        timer.Tick += (_, _) =>
        {
            if (Application.Current.Windows.OfType<RenameDialog>().FirstOrDefault(each => each.IsLoaded) is not { } dialog) return;
            timer.Stop();
            Views.Pump(400);
            var box = (TextBox)dialog.FindName("NameBox");
            if (wrongFirst != null)
            {
                box.Text = wrongFirst;
                Views.Click((Button)dialog.FindName("OkButton"));
                Views.Pump(200);
                Assert.True(dialog.IsVisible);
                Assert.Equal(Visibility.Visible, ((TextBlock)dialog.FindName("PreviewText")).Visibility);
                Views.Save((FrameworkElement)dialog.Content, picture + "-nothing-there");
            }
            box.Text = text;
            Views.Pump(200);
            Views.Save((FrameworkElement)dialog.Content, picture);
            Views.Click((Button)dialog.FindName("OkButton"));
        };
        timer.Start();
    }
}
