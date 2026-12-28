using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;
using KillerShell.Services;
using Microsoft.Win32;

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

        /// <summary>The entry's number, when this is the id of a connection's pin.</summary>
        internal static string? NumberIn(string id) => id.StartsWith(Prefix, StringComparison.Ordinal) ? id.Substring(Prefix.Length) : null;

        /// <summary>What a pin stands for, or null when it isn't a connection's. One that was removed from the list stays with the
        /// name it was pinned under, so it can say so and be unpinned.</summary>
        internal static InstalledApp? OfPin(TaskApp pin, IReadOnlyList<InstalledApp> connections)
            => NumberIn(pin.Id) is not { } number ? null
                : connections.FirstOrDefault(app => app.Id == pin.Id)
                    ?? new InstalledApp(pin.Id, pin.Name, "") { Connection = new RemoteConnection { Id = number, Name = pin.Name, Kind = pin.Path == RemoteConnections.Program(RemoteKind.Ssh) ? RemoteKind.Ssh : RemoteKind.Desktop } };

        /// <summary>The pins as their connections are now, which may have another name since.</summary>
        internal static IReadOnlyList<TaskApp> Today(IReadOnlyList<TaskApp> pins, Func<string, string?> saved)
        {
            if (pins.All(pin => NumberIn(pin.Id) == null)) return pins;
            var connections = All(saved);
            return [.. pins.Select(pin => OfPin(pin, connections)?.InMenu ?? pin)];
        }

        /// <summary>Takes every connection off the menu and the taskbar, whose pins have their names.</summary>
        internal static void Forget(RegistryKey? settings)
        {
            foreach (string name in new[] { TaskPins.Setting, LauncherList.PinsSetting, TaskOrder.Setting })
            {
                if (settings?.GetValue(name) is not string saved) continue;
                string kept = Without(saved);
                if (kept != saved) settings.SetValue(name, kept);
            }
        }

        /// <summary>Saved pins, or their order, without the connections among them.</summary>
        internal static string Without(string saved)
            => string.Join("\n", saved.Split('\n').Where(line => !line.StartsWith(Prefix, StringComparison.Ordinal) && !line.StartsWith("app " + Prefix, StringComparison.Ordinal)));

        /// <summary>Connects to a saved entry: Remote Desktop from here, and SSH in a tab of a KillerShell window.</summary>
        /// <param name="window">Its screen is the one that a Remote Desktop in a window has to fit on.</param>
        /// <returns>The key of the text that says why it couldn't, or null.</returns>
        internal static string? Open(Func<string, string?> saved, Action<string, string> save, string number, IntPtr window)
        {
            var connections = new RemoteConnections(() => saved(RemoteConnections.Setting), _ => { }, madeUp: DemoBar.IsOn);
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

        /// <summary>The tile that leads to the page with the whole list.</summary>
        internal static CardTile Page(Action open) => new(char.ConvertFromUtf32(0xE8AF), Shell.MainWindow.LocStatic("Str_TabTitle_Connections"), null, open);

        internal static CardTile Unpin(string key, Action run) => new(char.ConvertFromUtf32(0xE77A), Shell.MainWindow.LocStatic(key), null, run);

        /// <summary>The card that says why a connection didn't open, with the way to the page where it can be changed.</summary>
        /// <param name="unpin">Takes a pin off, and is only there when its connection is gone for good.</param>
        internal static ContextMenu Refused(string name, string why, Action openPage, CardTile? unpin = null)
            => Because(name, why, unpin != null && why == "Str_Remote_Gone" ? [Page(openPage), unpin] : [Page(openPage)]);

        /// <summary>A card that says why something didn't open, with what can be done about it.</summary>
        internal static ContextMenu Because(string name, string why, CardTile[] tiles)
        {
            var card = CardBuilder.Menu(Controls.CardMenus.TileWidth);
            card.Items.Add(CardBuilder.Header(name));
            var reason = new TextBlock { Text = Shell.MainWindow.LocStatic(why), FontSize = 12, TextWrapping = TextWrapping.Wrap };
            reason.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            card.Items.Add(CardBuilder.Slot(reason, new Thickness(8, 4, 8, 8)));
            // As many columns as tiles, or the card would be only as wide as they are, which is too narrow to read in.
            if (tiles.Length > 0) card.Items.Add(CardBuilder.Slot(CardBuilder.TileGroups(card, "Connection", [tiles], columns: tiles.Length), new Thickness(0)));
            return card;
        }
    }
}
