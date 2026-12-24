using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerShell.Services;

namespace KillerShell.Desktop
{
    /// <summary>
    /// The saved PCs and servers (Services/RemoteConnections.cs) in the KillerShell menu, listed and found like apps. Nothing here
    /// keeps or hands on more than an entry's number. The entry is read again and checked each time it opens.
    /// </summary>
    internal static class BarConnections
    {
        private const string Prefix = "connection:";

        internal static IReadOnlyList<InstalledApp> All(Func<string, string?> saved)
            => [.. new RemoteConnections(() => saved(RemoteConnections.Setting), _ => { }).Load().Select(entry => new InstalledApp(Prefix + entry.Id, entry.Title, "") { Connection = entry })];

        /// <summary>The ones used last, newest first, by the ids they have in the menu.</summary>
        internal static IEnumerable<string> Recent(Func<string, string?> saved) => LauncherList.Recent(saved(RemoteConnections.RecentSetting)).Select(number => Prefix + number);

        /// <summary>Connects to a saved entry: Remote Desktop from here, and SSH in a tab of a KillerShell window.</summary>
        /// <param name="window">Its screen is the one that a Remote Desktop in a window has to fit on.</param>
        /// <returns>The key of the text that says why it couldn't, or null.</returns>
        internal static string? Open(Func<string, string?> saved, Action<string, string> save, string number, IntPtr window)
        {
            var connections = new RemoteConnections(() => saved(RemoteConnections.Setting), _ => { });
            var entry = connections.Find(number);
            if (RemoteConnections.Trouble(entry) is { } trouble) return trouble;
            if (entry!.Kind == RemoteKind.Ssh)
            {
                OpenTab(entry.Id);   // which remembers it once it connects
                return null;
            }
            string? failed = Shell.MainWindow.StartDesktop(connections, entry.Id, window);
            if (failed == null) Shell.MainWindow.RememberConnection(entry.Id, saved, save);
            return failed;
        }

        /// <summary>Opens the tab of a saved server. The tests put a stand-in here.</summary>
        internal static Action<string> OpenTab { get; set; } = number => DeskCommands.OffTheBeat(() => OpenTabIn(number, FolderToTab.TryHandOverTab, BarMenu.Start));

        /// <summary>In the KillerShell window in front, or in a new one when none takes it.</summary>
        internal static void OpenTabIn(string number, Func<string, bool> handOver, Action<string> start)
        {
            string tab = "--connection " + number;
            if (!handOver(tab)) start("--new-window " + tab);
        }

        /// <summary>The card that says why a connection didn't open, with the way to the page where it can be changed.</summary>
        internal static ContextMenu Refused(string name, string why, Action openPage)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            card.Items.Add(CardBuilder.Header(name));
            var reason = new TextBlock { Text = Shell.MainWindow.LocStatic(why), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            reason.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            card.Items.Add(CardBuilder.Slot(reason, new Thickness(8, 4, 8, 8)));
            // One column of its own, or the card would be only as wide as one tile, which is too narrow to read in.
            card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Connection",
                [[new CardTile(char.ConvertFromUtf32(0xE8AF), Shell.MainWindow.LocStatic("Str_TabTitle_Connections"), null, openPage)]], columns: 1), new Thickness(0)));
            return card;
        }
    }
}
