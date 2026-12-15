using System.Linq;
using System.Windows;
using System.Windows.Controls;
using KillerShell.Terminal;

namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private void BuildTerminalProfiles(MenuItem parent, string? folder)
        {
            parent.Items.Clear();
            string defaultId = Services.ThemeManager.GetSetting("DefaultTerminalProfile") ?? "pwsh";
            foreach (var entry in TerminalProfileStore.Load())
            {
                if (entry.Hidden) continue;
                var row = new MenuItem { Header = entry.Name, IsCheckable = true, IsChecked = entry.Id == defaultId,
                    InputGestureText = entry.Id == defaultId ? "F8" : entry.Id == "cmd" ? "Shift+F8" : string.Empty };
                row.Click += (_, _) => OpenShell(entry.Resolve(), entry.StartFolder.Length > 0 ? null : folder);
                parent.Items.Add(row);
            }
            parent.Items.Add(new Separator());
            var manage = new MenuItem();
            manage.SetResourceReference(HeaderedItemsControl.HeaderProperty, "Str_Term_ManageProfiles");
            manage.Click += (_, _) => Dispatcher.BeginInvoke(new System.Action(() => ManageTerminalProfiles_Click(this, new RoutedEventArgs())));
            parent.Items.Add(manage);
        }

        /// <summary>
        /// The rail terminal button's right-click card, a tile card like the app's others (Steve, 2026-11-28): a tile
        /// per shown profile, the two elevated shells, the PowerShell profile list and the profile manager.
        /// </summary>
        internal void FillTerminalRailCard(ContextMenu menu)
        {
            string? folder = _active.LaunchProfile?.BrowsePath(_active.CurrentFolder) ?? _active.CurrentFolder;
            string defaultId = Services.ThemeManager.GetSetting("DefaultTerminalProfile") ?? "pwsh";
            var card = Controls.CardMenus.Prepare(menu);
            card.Tag = "terminalrail";
            Controls.CardMenus.WatchKeyboardStart(card);
            var shells = TerminalProfileStore.Load().Where(entry => !entry.Hidden).Select(entry =>
                new KillerFamily.Controls.CardTile("", entry.Name,
                    entry.Id == defaultId ? "F8" : entry.Id == "cmd" ? "Shift+F8" : null,
                    () => OpenShell(entry.Resolve(), entry.StartFolder.Length > 0 ? null : folder)) { Id = entry.Id }).ToList();
            var admin = new[]
            {
                Controls.CardMenus.Tile("psadmin", 0xE7EF, "Str_Term_PowerShellAdmin", null, "Ctrl+F8", () => RailShellPsAdmin_Click(this, new RoutedEventArgs())),
                Controls.CardMenus.Tile("cmdadmin", 0xE7EF, "Str_Term_CmdAdmin", null, "Ctrl+Shift+F8", () => RailShellCmdAdmin_Click(this, new RoutedEventArgs())),
            };
            // The two profile tiles share a row of their own.
            var profiles = new[]
            {
                Controls.CardMenus.LiveFlyout(card, "profile", "", Loc("Str_Prof_Edit"), "Ctrl+Alt+,", BuildProfileMenu),
                Controls.CardMenus.Tile("manage", 0xE713, "Str_Term_ManageProfiles", "Str_Term_Profiles", null,
                    () => Dispatcher.BeginInvoke(new System.Action(() => ManageTerminalProfiles_Click(this, new RoutedEventArgs())))),
            };
            card.Items.Add(Controls.CardMenus.TileRows(card, shells, admin, profiles));
        }

        private void TerminalRail_Opening(object sender, System.Windows.Controls.ContextMenuEventArgs e)
        {
            FillTerminalRailCard(TerminalRailBtn.ContextMenu);
            RailMenu_Opening(TerminalRailBtn, e);
        }

        private void ManageTerminalProfiles_Click(object sender, RoutedEventArgs e)
        {
            var dialog = new TerminalProfilesDialog { Owner = this };
            dialog.ShowDialog();
        }

        /// <summary>
        /// The terminal strip's profile card: a tile per shown profile with its shortcut (F8 opens the default,
        /// Shift+F8 Command Prompt), and a last tile that opens the profile manager.
        /// </summary>
        internal ContextMenu TerminalProfilesCard()
        {
            string? folder = _active.LaunchProfile?.BrowsePath(_active.CurrentFolder) ?? _active.CurrentFolder;
            string defaultId = Services.ThemeManager.GetSetting("DefaultTerminalProfile") ?? "pwsh";
            var card = Controls.CardMenus.TileCard();
            card.Tag = "terminalprofiles";
            Controls.CardMenus.WatchKeyboardStart(card);
            var tiles = TerminalProfileStore.Load().Where(entry => !entry.Hidden).Select(entry =>
                new KillerFamily.Controls.CardTile("", entry.Name,
                    entry.Id == defaultId ? "F8" : entry.Id == "cmd" ? "Shift+F8" : null,
                    () => OpenShell(entry.Resolve(), entry.StartFolder.Length > 0 ? null : folder)) { Id = entry.Id }).ToList();
            tiles.Add(new KillerFamily.Controls.CardTile("", Loc("Str_Term_ManageProfiles"), null,
                () => Dispatcher.BeginInvoke(new System.Action(() => ManageTerminalProfiles_Click(this, new RoutedEventArgs()))))
                { Id = "manage", Shown = Loc("Str_Term_Profiles") });
            card.Items.Add(Controls.CardMenus.Tiles(card, tiles));
            return card;
        }

        internal void TermProfiles_Click(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement button) OpenUnder(TerminalProfilesCard(), button);
        }
    }
}
