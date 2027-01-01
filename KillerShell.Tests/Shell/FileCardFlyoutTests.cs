using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class FileCardFlyoutTests
{
    [Fact]
    public Task CopyAsAndArchiveOpenTilesThatNameTheFileInTheirTooltips() => RuntimeComponentProcess.Run(nameof(FileCardFlyoutScenario));
}

public static class FileCardFlyoutScenario
{
    public static void Run()
    {
        using var fixture = new ShellWindowFixture(new Dictionary<string, string>
        {
            ["Theme"] = Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark",
            ["Card.Results.Hidden"] = "v2:open|copy|copyas|archive/",   // the archive tile starts among the hidden ones
        });
        var opened = new List<ContextMenu>();
        EventManager.RegisterClassHandler(typeof(ContextMenu), ContextMenu.OpenedEvent, new RoutedEventHandler((sender, _) => opened.Add((ContextMenu)sender)));
        var pane = (FilePane)fixture.Window.FindName("LeftPane");
        var menu = pane.ResultsList.ContextMenu;
        MainWindow.DemoMode = true;
        try
        {
            const string parent = @"C:\Users\Demo\Documents";
            var folders = DemoFs.Children(parent).Where(item => item.IsDir).Take(2)
                .Select(item => new SearchResult { FilePath = parent + @"\" + item.Name, FileName = item.Name, Directory = parent, IsDirectory = true }).ToList();
            Assert.Equal(2, folders.Count);
            pane.Active.CurrentFolder = parent;
            pane.Active.Results.Clear();
            foreach (var folder in folders) pane.Active.Results.Add(folder);

            void OpenCard()
            {
                Views.OpenMenu(pane);
                menu.PlacementTarget = pane.ResultsList;
                for (int attempt = 0; attempt < 5 && !menu.IsOpen; attempt++)
                {
                    menu.IsOpen = true;
                    Views.Pump(300);   // without an active window it can shut itself right away
                }
                Assert.True(menu.IsOpen);
            }

            // Opens one of the card's tiles and reads the small card beside it: each caption with its tooltip.
            string[] Open(SearchResult row, string tile)
            {
                pane.ResultsList.SelectedItems.Clear();
                pane.ResultsList.SelectedItem = row;
                OpenCard();
                opened.Clear();
                Views.Click(CardMenus.TileButton(menu, tile)!);
                ShellWindowFixture.PumpUntil(() => opened.Count > 0);
                var flyout = Assert.Single(opened);
                Views.Pump(300);
                Assert.DoesNotContain(flyout.Items.OfType<MenuItem>(), item => item.Header is string);   // no list of words
                Views.Save(flyout, $"flyout-{tile}-{row.FileName}");
                string[] tiles = [.. CardMenus.Buttons(flyout).Select(button => button.Tag + ": " + button.ToolTip)];
                Assert.Equal(tiles.Length, CardMenus.Buttons(flyout).Select(AutomationProperties.GetName).Distinct().Count());
                menu.IsOpen = false;
                ShellWindowFixture.PumpUntil(() => !flyout.IsOpen && !menu.IsVisible);
                Views.Pump(500);   // a popup still closing would take the next card with it
                return tiles;
            }

            Assert.Equal(
                ["Path: Copy full path (Ctrl+Shift+C)", "Name: Copy file name (Ctrl+Shift+M)", "Folder: Copy folder path (Ctrl+Shift+D)"],
                Open(folders[0], "copyas"));
            // The card's tiles are kept from one opening to the next, and the names still follow the file.
            foreach (var folder in folders)
                Assert.Equal(
                    [$"ZIP: Add to {folder.FileName}.zip (Alt+Z)", $"TAR: Add to {folder.FileName}.tar", $"TAR.GZ: Add to {folder.FileName}.tar.gz"],
                    Open(folder, "archive"));

            // Each tile makes its own kind, and an archive can be unpacked as well.
            pane.ResultsList.SelectedItem = folders[0];
            OpenCard();
            CardMenus.FlyoutTiles(menu).Single(tile => tile.Id == "targz").Run!();
            menu.IsOpen = false;
            string made = folders[0].FileName + ".tar.gz";
            ShellWindowFixture.PumpUntil(() => pane.Active.Results.Any(row => row.FileName == made));
            Assert.Equal(
                ["Extract here: Extract here (Alt+X)", $"Extract to folder: Extract to \"{folders[0].FileName}\\\" (Alt+Shift+X)"],
                Open(pane.Active.Results.First(row => row.FileName == made), "archive").Reverse().Take(2).Reverse());
        }
        finally { MainWindow.DemoMode = false; }
    }
}
