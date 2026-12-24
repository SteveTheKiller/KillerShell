using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace KillerShell.Shell
{
    // ═══════════════════════════════════════════════════════════
    //  FOLDER TREE  -  the left sidebar, rooted at This PC
    // ═══════════════════════════════════════════════════════════
    // One node per folder, children loaded only when a node is actually expanded. A tree that
    // eagerly walked the disk would hang on the first drive with a deep tree on it, and users
    // point this at network shares.
    //
    // The lazy load is the standard placeholder trick: every node that might have children gets
    // a single dummy child so WPF draws an expander arrow, and the real children replace it on
    // first expand. "Might have children" is deliberately optimistic - proving a folder is empty
    // costs an enumeration, which is exactly the work being deferred, so an occasional arrow
    // that opens onto nothing is the right trade.
    public sealed class FolderNode : INotifyPropertyChanged
    {
        private static readonly FolderNode Placeholder = new("", "", false);

        public string Path { get; }
        public string Name { get; private set; }
        internal void RefreshGroupName(string name)
        {
            if (!IsGroup || Name == name) return;
            Name = name;
            Raise(nameof(Name));
            Raise(nameof(NameLabel));
        }

        /// <summary>The row's label: "Nickname (name)" when the folder has a nickname
        /// (Services/Nicknames.cs). Group headers are not folders and never have one.</summary>
        public string NameLabel => IsGroup ? Name : Services.Nicknames.Label(Path, Name);

        internal void NotifyNickname() => Raise(nameof(NameLabel));

        // Drives get their own treatment: they are always expandable, they never disappear
        // mid-session, and their label is "Local Disk (C:)" rather than a bare folder name.
        public bool IsDrive { get; }
        public bool IsGroup { get; }

        public ObservableCollection<FolderNode> Children { get; } = [];

        public FolderNode(string path, string name, bool mayHaveChildren, bool isDrive = false, bool isGroup = false)
        {
            Path = path;
            Name = name;
            IsDrive = isDrive;
            IsGroup = isGroup;
            IsLoaded = isGroup;
            if (mayHaveChildren) Children.Add(Placeholder);
        }

        public FolderNode(DriveInfo d)
        {
            // DriveInfo.RootDirectory can touch an unavailable volume. Name is already the
            // normalized root ("D:\\") and stays readable for sleeping disks and mapped drives.
            Path    = d.Name;
            IsDrive = true;
            Name    = DriveLabel(d);
            Children.Add(Placeholder);
        }

        /// <summary>
        /// "Local Disk (C:)" style label, or the bare letter when the volume cannot be read.
        /// Internal because the This PC listing (Browse.cs) shows the same drives and must
        /// name them the same way the tree does.
        /// </summary>
        internal static string DriveLabel(DriveInfo d)
        {
            string letter = d.Name.TrimEnd('\\');
            try
            {
                // VolumeLabel throws on a drive that is not ready (empty optical, disconnected
                // share), which is exactly when we still want to show the letter.
                if (d.IsReady && !string.IsNullOrWhiteSpace(d.VolumeLabel))
                    return d.VolumeLabel + " (" + letter + ")";
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
            catch (System.Security.SecurityException) { }
            return letter;
        }

        public bool IsLoaded { get; private set; }

        public ImageSource? Icon => IsExpanded && Children.Count > 0 ? Services.IconCache.ForOpenFolder(Path, 16) : Services.IconCache.For(Path, 16, isDirectory: true);

        private bool _isExpanded;
        public bool IsExpanded
        {
            get => _isExpanded;
            set { if (_isExpanded != value) { _isExpanded = value; Raise(); Raise(nameof(Icon)); } }
        }

        private bool _isSelected;
        public bool IsSelected
        {
            get => _isSelected;
            set { if (_isSelected != value) { _isSelected = value; Raise(); } }
        }

        /// <summary>
        /// Replaces the placeholder with the real subfolders. Enumeration happens off the UI
        /// thread - a slow or disconnected network drive would otherwise freeze the window for
        /// as long as the SMB timeout takes. A second caller waits for the same load, or it would look
        /// for a subfolder among children that are not there yet.
        /// </summary>
        public Task LoadChildrenAsync() => _loading ??= IsLoaded ? Task.CompletedTask : LoadAsync();

        private Task? _loading;

        private async Task LoadAsync()
        {
            IsLoaded = true;

            string path = Path;
            List<FolderNode> kids = await Task.Run(() => EnumerateChildren(path)).ConfigureAwait(true);

            Children.Clear();
            foreach (var k in kids) Children.Add(k);
            if (IsExpanded) Raise(nameof(Icon));   // with nothing in it the folder isn't open after all
        }

        /// <summary>
        /// Re-enumerates this node's children in place, keeping whatever the user had open.
        /// </summary>
        /// <remarks>
        /// Used when the show-hidden filter changes, which invalidates every cached listing.
        /// Rebuilding the tree from its drive roots was the obvious way to do that and the wrong
        /// one: it threw away expansion state, so the whole sidebar visibly collapsed and
        /// reflowed on a toggle that has nothing to do with what is open.
        ///
        /// Nodes that were never opened are skipped - there is nothing cached to correct, and
        /// touching them would enumerate the disk for no reason.
        /// </remarks>
        internal async Task RefreshAsync(bool deep = true)
        {
            if (!IsLoaded) return;
            if (IsGroup)
            {
                foreach (var child in Children.ToArray()) await child.RefreshAsync(deep);
                return;
            }

            string path = Path;
            var fresh = await Task.Run(() => EnumerateChildren(path)).ConfigureAwait(true);
            await ReconcileChildrenAsync(fresh, deep);
        }

        internal async Task ReconcileChildrenAsync(IReadOnlyList<FolderNode> fresh, bool deep)
        {
            // Reconciled IN PLACE rather than cleared and refilled. Clear() removes the container
            // holding the tree's selection, and WPF answers a lost selection by selecting the
            // PARENT node - so any file op that refreshed the tree raised SelectedItemChanged for
            // the folder above and navigated the pane up one. Deleting a file in Documents landed
            // you in your home folder. Removing only what actually left the disk keeps the
            // selected node and its container exactly where they were.
            var comparer = Services.WslDistributions.TryParsePath(Path, out _, out _) ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase;
            var byName = new Dictionary<string, FolderNode>(comparer);
            foreach (var n in fresh) byName[n.Name] = n;

            bool had = Children.Count > 0;
            for (int i = Children.Count - 1; i >= 0; i--)
                if (!byName.ContainsKey(Children[i].Name)) Children.RemoveAt(i);

            var have = new Dictionary<string, FolderNode>(comparer);
            foreach (var c in Children) have[c.Name] = c;

            for (int i = 0; i < fresh.Count; i++)
            {
                if (have.TryGetValue(fresh[i].Name, out var existing))
                {
                    // Anything the user has opened stays the SAME node object, so its own subtree
                    // and IsExpanded survive; only genuinely new entries get fresh nodes.
                    // Sorted survivors normally already occupy their destination. Searching
                    // the entire collection for each one freezes large unchanged folders.
                    if (!ReferenceEquals(Children[i], existing))
                    {
                        int at = Children.IndexOf(existing);
                        Children.Move(at, i);
                    }
                    // Its children are stale for the same reason. A shallow refresh (the tree
                    // watcher's, TreeWatcher.cs) stops here: every open branch has its own watch.
                    if (deep) await existing.RefreshAsync();
                }
                else Children.Insert(i, fresh[i]);
            }
            if (IsExpanded && had != Children.Count > 0) Raise(nameof(Icon));
        }

        private static List<FolderNode> EnumerateChildren(string path)
        {
            var list = new List<FolderNode>();

            // Demo mode reads the fabricated machine instead of the disk (DemoFileSystem.cs).
            // This is the ONLY place children are produced, for every node at every depth, so
            // one branch here is the whole tree - and it is where the hidden-folder toggle is
            // already reached out of, so reaching MainWindow again is nothing new. Folders only,
            // the same as the real branch below: the tree has never shown files. The sort is
            // repeated rather than shared so the disk path underneath is left exactly as it was.
            if (MainWindow.DemoMode)
            {
                foreach (var e in Services.DemoFs.Children(path))
                    if (e.IsDir)
                        list.Add(new FolderNode(System.IO.Path.Combine(path, e.Name), e.Name,
                                                mayHaveChildren: true));

                list.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
                return list;
            }

            try
            {
                foreach (var d in new DirectoryInfo(path).EnumerateDirectories())
                {
                    // The TREE has its own switch (Ctrl+Shift+H), not the listing's Ctrl+H: a
                    // clean tree over a listing that shows everything is the combination that is
                    // actually wanted, and the two lists answer different questions. System is
                    // grouped with hidden rather than given a third switch - Explorer's separate
                    // "protected operating system files" option guards a handful of roots nobody
                    // browses to on purpose.
                    //
                    // DOTFOLDERS are hidden by the SAME switch and are a genuinely separate test:
                    // .git, .vscode and .cache carry no Hidden attribute on Windows, so the
                    // attribute check alone never touched them, and they are exactly the noise
                    // this is for.
                    // MainWindow-qualified: this runs inside FolderNode, which is its own class
                    // rather than a MainWindow partial, so the switch is not in scope unqualified
                    // - the same way the ShowHidden test it replaced was written.
                    if (!MainWindow.TreeShowHidden)
                    {
                        var a = d.Attributes;
                        if ((a & FileAttributes.Hidden) != 0 || (a & FileAttributes.System) != 0) continue;
                        if (d.Name.StartsWith(".", StringComparison.Ordinal)) continue;
                    }

                    list.Add(new FolderNode(d.FullName, d.Name, mayHaveChildren: true));
                }
            }
            catch (UnauthorizedAccessException) { /* show what we can see */ }
            catch (IOException) { }

            list.Sort((x, y) => string.Compare(x.Name, y.Name, StringComparison.CurrentCultureIgnoreCase));
            return list;
        }

        public event PropertyChangedEventHandler? PropertyChanged;
        private void Raise([CallerMemberName] string? p = null)
            => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(p));
    }

    public partial class MainWindow
    {
        private readonly ObservableCollection<FolderNode> _treeRoots = [];

        // Guards the two-way sync between tree and results pane. Selecting a node navigates, and
        // navigating selects a node; without this they ping-pong.
        private readonly TreeSyncGate _treeSync = new();
        private bool _treeSyncing => _treeSync.IsActive;

        /// <summary>
        /// Whether the TREE shows hidden, system and dot-prefixed folders. Its own switch
        /// (Ctrl+Shift+H), separate from the listing's Ctrl+H - see the filter in
        /// LoadChildrenAsync for why the two are deliberately independent. Static because
        /// FolderNode does the filtering and is not a window member.
        /// </summary>
        internal static bool TreeShowHidden { get; private set; }

        private void InitFolderTree()
        {
            TreeShowHidden = Services.ThemeManager.GetSetting("TreeShowHidden") == "1";
            FolderTree.ItemsSource = _treeRoots;
            LoadDriveRoots();
        }

        /// <summary>
        /// The tree's own context-menu row. No keyboard chord: Ctrl+Shift+H, the obvious pick,
        /// is Copy SHA-256, and nothing else has been claimed for this yet - the comment here
        /// used to name Ctrl+Shift+H as though it were bound, which it never was.
        /// Children are filtered as they are LOADED, so every already-expanded node has to be
        /// re-read - a repaint would not change what is in them.
        /// </summary>
        internal async void ToggleTreeHidden()
        {
            TreeShowHidden = !TreeShowHidden;
            Services.ThemeManager.SetSetting("TreeShowHidden", TreeShowHidden ? "1" : "0");

            SetTabStatusKey(_active, TreeShowHidden ? "Str_Status_TreeHiddenOn" : "Str_Status_TreeHiddenOff");

            // RefreshAsync on each root walks what is expanded and reloads it, which is exactly
            // the set of nodes whose contents the filter change affects. Whatever was selected
            // is re-revealed afterward so the tree does not lose your place.
            //
            // GUARDED, all of it. Reloading a node REBUILDS its Children collection, and if the
            // selected node is not in the new one - which is precisely what happens when you
            // switch hidden/dotfolders OFF while standing in .git or a hidden folder - the
            // TreeView drops its selection. That raises SelectedItemChanged, which calls
            // GoToFolder and NAVIGATES THE LISTING. So a tree-only toggle moved the content
            // pane, which is exactly the "it hides in the folder view too" symptom: the listing
            // was not filtered, it was navigated somewhere else.
            // _treeSyncing is the existing guard for "the tree is being driven, do not echo it
            // back into the listing" - RevealInTree already uses it for its own selection.
            using (_treeSync.Enter())
            {
                foreach (var r in _treeRoots.ToList()) await r.RefreshAsync();
                if (_active?.IsBrowsing == true && !string.IsNullOrEmpty(_active.CurrentFolder))
                    await RevealInTree(_active.CurrentFolder!);
            }
        }

        private void TreeHidden_Click(object sender, RoutedEventArgs e) => ToggleTreeHidden();

        // C: first, then every other Windows volume, then mapped/network roots. The collection is
        // reconciled in place so reopening the sidebar can discover a newly attached drive
        // without collapsing every branch the user already had open.
        private void LoadDriveRoots()
        {
            // Demo mode roots the tree at the fabricated machine (DemoFileSystem.cs) so a capture
            // never shows the real volumes, and so the tree, the browse listings and the search
            // results all describe one place. Branched HERE rather than refilled after the fact:
            // RefreshTreeAsync and RevealInTree both walk this same collection, and a second
            // filling would leave them working from whichever version won.
            if (DemoMode)
            {
                _treeRoots.Clear();
                foreach (var root in Services.DemoFs.Drives)
                    _treeRoots.Add(new FolderNode(root, Services.DemoFs.DriveLabel(root),
                                                  mayHaveChildren: true, isDrive: true));
                return;
            }

            var wanted = new List<FolderNode>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            try
            {
                // Do not gate this on IsReady. Windows already decided these are logical drives;
                // probing the volume here is what made secondary and network roots disappear.
                foreach (var d in DriveInfo.GetDrives())
                {
                    try
                    {
                        var node = new FolderNode(d);
                        if (seen.Add(node.Path)) wanted.Add(node);
                    }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }

            // Elevated Windows processes can lose the ordinary user's mapped drive letters
            // because the two tokens have separate device maps. Explorer records persistent
            // mappings under HKCU\Network, so fall back to their UNC target when a letter did
            // not appear above. This keeps a connected share reachable instead of merely naming
            // a drive letter that does not exist in this token.
            try
            {
                using var network = Registry.CurrentUser.OpenSubKey("Network");
                foreach (string letter in network?.GetSubKeyNames() ?? [])
                {
                    using var mapping = network!.OpenSubKey(letter);
                    string remote = mapping?.GetValue("RemotePath") as string ?? string.Empty;
                    if (string.IsNullOrWhiteSpace(remote)) continue;

                    string local = letter.TrimEnd(':') + @":\";
                    if (seen.Contains(local)) continue;

                    string path = Directory.Exists(local) ? local : remote.TrimEnd('\\');
                    if (!seen.Add(path)) continue;

                    string share = path.TrimEnd('\\');
                    int slash = share.LastIndexOf('\\');
                    if (slash >= 0 && slash + 1 < share.Length) share = share[(slash + 1)..];
                    if (share.Length == 0) share = remote;

                    wanted.Add(new FolderNode(path, $"{share} ({letter.TrimEnd(':')}:)",
                                              mayHaveChildren: true, isDrive: true));
                }
            }
            catch (UnauthorizedAccessException) { }
            catch (IOException) { }
            catch (System.Security.SecurityException) { }

            string systemRoot = Path.GetPathRoot(Environment.SystemDirectory) ?? @"C:\";
            wanted = [.. wanted
                .OrderBy(n => string.Equals(n.Path, systemRoot, StringComparison.OrdinalIgnoreCase) ? 0
                            : n.Path.StartsWith(@"\\", StringComparison.Ordinal) ? 2 : 1)
                .ThenBy(n => n.Path, StringComparer.OrdinalIgnoreCase), .. DeviceNodes()];   // DeviceView.cs

            // Over a remote desktop, the drives of the PC it comes from, in a group named for that PC.
            var hostDrives = Services.RemoteHostDrives.Read(Loc("Str_Tree_HostDrive"));
            if (hostDrives.Count > 0)
            {
                string hostLabel = string.Format(Loc("Str_Tree_HostPc"), Services.RemoteHostDrives.HostName());
                var host = _treeRoots.FirstOrDefault(n => n.IsGroup && n.Path == Services.RemoteHostDrives.Root)
                           ?? new FolderNode(Services.RemoteHostDrives.Root, hostLabel, false, isGroup: true);
                host.RefreshGroupName(hostLabel);
                foreach (var old in host.Children.ToArray())
                    if (!hostDrives.Any(d => string.Equals(d.Path, old.Path, StringComparison.OrdinalIgnoreCase))) host.Children.Remove(old);
                foreach (var (path, name) in hostDrives)
                    if (!host.Children.Any(n => string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase)))
                        host.Children.Add(new FolderNode(path, name, mayHaveChildren: true, isDrive: true));
                wanted.Add(host);
            }

            var distros = Services.WslDistributions.Installed();
            if (distros.Count > 0)
            {
                const string linuxRoot = @"\\wsl.localhost\";
                var linux = _treeRoots.FirstOrDefault(n => n.IsGroup && n.Path == linuxRoot) ?? new FolderNode(linuxRoot, Loc("Str_Term_Linux"), false, isGroup: true);
                linux.RefreshGroupName(Loc("Str_Term_Linux"));
                foreach (var old in linux.Children.ToArray())
                    if (!distros.Any(d => Services.WslDistributions.Root(d) == old.Path)) linux.Children.Remove(old);
                foreach (string distro in distros)
                    if (!linux.Children.Any(n => n.Path == Services.WslDistributions.Root(distro)))
                        linux.Children.Add(new FolderNode(Services.WslDistributions.Root(distro), distro, true));
                wanted.Add(linux);
            }

            // Network, last, with Explorer's "Network locations" (Services/NetworkPlaces.cs) inside it. Those are
            // read from their local shortcut files only, so a share that is down costs nothing until opened.
            {
                var places = Services.NetworkPlaces.Read();
                string label = Loc("Str_Perf_Network");
                var network = _treeRoots.FirstOrDefault(n => n.IsGroup && n.Path == Services.NetworkPlaces.GroupPath)
                              ?? new FolderNode(Services.NetworkPlaces.GroupPath, label, false, isGroup: true);
                network.RefreshGroupName(label);
                foreach (var old in network.Children.ToArray())
                    if (!places.Any(p => p.Name == old.Name && string.Equals(p.Path, old.Path, StringComparison.OrdinalIgnoreCase)))
                        network.Children.Remove(old);
                for (int i = 0; i < places.Count; i++)
                {
                    var (name, path) = places[i];
                    var existing = network.Children.FirstOrDefault(
                        n => n.Name == name && string.Equals(n.Path, path, StringComparison.OrdinalIgnoreCase));
                    if (existing == null) network.Children.Insert(i, new FolderNode(path, name, mayHaveChildren: true));
                    else if (network.Children.IndexOf(existing) != i) network.Children.Move(network.Children.IndexOf(existing), i);
                }
                wanted.Add(network);
            }

            var wantedPaths = new HashSet<string>(wanted.Select(n => n.Path),
                                                  StringComparer.OrdinalIgnoreCase);
            for (int i = _treeRoots.Count - 1; i >= 0; i--)
                if (!wantedPaths.Contains(_treeRoots[i].Path)) _treeRoots.RemoveAt(i);

            for (int i = 0; i < wanted.Count; i++)
            {
                var existing = _treeRoots.FirstOrDefault(
                    n => string.Equals(n.Path, wanted[i].Path, StringComparison.OrdinalIgnoreCase));
                if (existing == null) _treeRoots.Insert(i, wanted[i]);
                else
                {
                    int at = _treeRoots.IndexOf(existing);
                    if (at != i) _treeRoots.Move(at, i);
                }
            }
        }

        /// <summary>Re-enumerates every already-loaded node, keeping expansion state.</summary>
        internal async Task RefreshTreeAsync()
        {
            LoadDriveRoots();
            foreach (var r in _treeRoots.ToList()) await r.RefreshAsync();
            SyncTreeWatchers();
        }

        // ── Context menu ─────────────────────────────────────────
        // Hung off the TreeView itself rather than the item template, for the same reason the
        // results menu is: one ContextMenu instance assigned to every realized container has a
        // single owner, and virtualization unparents it. The node is resolved from what is under
        // the pointer as the menu opens.
        private FolderNode? _treeMenuNode;

        private void FolderTree_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            _treeMenuNode = e.CursorLeft < 0 && e.CursorTop < 0
                ? NodeUnder(Keyboard.FocusedElement as DependencyObject) ?? FolderTree.SelectedItem as FolderNode
                : NodeUnder(Mouse.DirectlyOver as DependencyObject) ?? NodeUnder(e.OriginalSource as DependencyObject);

            // Right-clicking a node selects it first, so the menu and the tree agree about what
            // is being acted on. Guarded, or this would navigate on every right-click.
            if (_treeMenuNode != null && !_treeMenuNode.IsSelected)
            {
                using (_treeSync.Enter()) _treeMenuNode.IsSelected = true;
            }

            if (_treeMenuNode == null || _treeMenuNode.IsGroup) { e.Handled = true; return; }

            if (FolderTree.ContextMenu is not { } card) return;
            string path = _treeMenuNode.Path;
            Controls.CardMenus.Prepare(card);

            // The card names the folder it acts on, so a right-click two rows off the one you
            // meant shows up before anything runs. The tree draws its icons at 16; the header
            // asks the cache for a real 32 rather than stretching that one.
            var icon = new Controls.PixelImage { Source = Services.IconCache.For(path, 32, isDirectory: true), Width = 32, Height = 32 };
            bool device = Services.DevicePath.Is(path);
            var header = Controls.CardMenus.Header(icon.Source == null ? null : icon, _treeMenuNode.NameLabel, device ? string.Empty : path);
            if (CardFavoriteStar(path) is { } star) Controls.CardMenus.AddTrailing(header, star);
            card.Items.Add(Controls.CardMenus.HeaderSlot(card, header));
            if (device) FillDeviceTreeCard(card, path);   // DeviceView.cs
            else card.Items.Add(TreeCardTiles(card, path));
        }

        // The tile grid is kept and reused while what it shows is the same: the commands read the
        // folder the card opened on when they run, so only the header is new on each opening.
        private (string Signature, MenuItem Slot)? _treeTiles;

        private MenuItem TreeCardTiles(ContextMenu card, string path)
        {
            bool favorite = IsBookmarked(path);
            bool nicknamed = Services.Nicknames.Get(path).Length > 0;
            bool ejectable = EjectableDrive(path) != null;   // Drives.cs
            bool mapped = MappedDrive(path) != null, mappable = MappableShare(path) != null;   // NetworkView.cs
            string signature = string.Join("|", ejectable, mapped, mappable, favorite, nicknamed, TreeShowHidden, Services.LocaleManager.Current,
                Services.ThemeManager.GetSetting("Card.Tree.Hidden"));
            if (_treeTiles is { } kept && kept.Signature == signature) return kept.Slot;

            // Every command runs once the card has closed: Search here puts the caret in the search
            // box, and a closing menu hands focus back to the tree.
            KillerFamily.Controls.CardTile Tile(string id, int glyph, string captionKey, string? shownKey, string? keys,
                Action<object, RoutedEventArgs> handler, bool enabled = true, bool? on = null)
                => Controls.CardMenus.Tile(id, glyph, captionKey, shownKey, keys,
                    () => AfterMenuCloses(() => handler(this, new RoutedEventArgs())), enabled, on);   // ResultsMenu.cs

            // Customizable: New tab and Explorer always show, and the admin terminal, Analyze storage and the
            // two nickname tiles start in the Hidden drawer, as on the file card, so the default card is three
            // full rows.
            var slot = Controls.CardMenus.EditableTiles(card, "Tree",
                locked: ["eject", "disconnect", "map", "newtab", "explorer"],
                spares: ["terminaladmin", "analyze", "nick", "nickdel"],
            ejectable ? [Tile("eject", 0xF847, "Str_Menu_Eject", null, null, (_, _) => { if (EjectableDrive(TreeMenuPath()) is { } drive) _ = EjectDrive(drive); })]
                : mapped ? [Tile("disconnect", 0xE8CD, "Str_Menu_Disconnect", null, null, (_, _) => { if (MappedDrive(TreeMenuPath()) is { } drive) _ = DisconnectDrive(drive); })]
                : mappable ? [Tile("map", 0xE8CE, "Str_Menu_MapDrive", null, null, (_, _) => { if (MappableShare(TreeMenuPath()) is { } share) MapDrive(share); })]
                : [],
            [
                // "Open in new tab", not Str_Tab_New ("new search"): this opens the node in a NEW TAB.
                Tile("newtab", 0xE710, "Str_Menu_OpenInNewTab", "Str_Card_OpenFolder", "Ctrl+Enter", TreeOpenNewTab_Click),
                Tile("explorer", 0xE838, "Str_Menu_ShowExplorer", "Str_Storage_RevealExplorer", "Ctrl+F6", TreeShowInExplorer_Click),
                Tile("search", 0xE721, "Str_Menu_SearchHere", "Str_Card_Search", "F3", TreeSearchHere_Click),
                Tile("terminal", 0xE756, "Str_Menu_OpenTerminal", "Str_Card_Terminal", "F8", TreeTerminal_Click),
                Tile("terminaladmin", 0xE7EF, "Str_Menu_OpenTerminalAdmin", null, "Ctrl+F8", TreeTerminalAdmin_Click),
                Tile("analyze", 0xEDA2, "Str_Menu_AnalyzeStorage", null, "Shift+F4", TreeAnalyze_Click),
                // E8C8 (Copy, two documents), not E71B (Link, a chain).
                Tile("copypath", 0xE8C8, "Str_Menu_CopyPath", "Str_Storage_CopyPath", "Ctrl+Shift+C", TreeCopyPath_Click),
                Tile("fav", favorite ? 0xE735 : 0xE734, favorite ? "Str_Menu_RemoveFavorite" : "Str_Menu_AddFavorite", null, "Ctrl+D", TreeFavorite_Click),
                // The tree's OWN hidden switch, not the listing's Ctrl+H (KeyCommands.cs Alt+H).
                Tile("hidden", 0xE7B3, "Str_Menu_TreeShowHidden", null, "Alt+H", TreeHidden_Click, on: TreeShowHidden),
                Tile("nick", 0xE8EC, nicknamed ? "Str_Menu_ChangeNickname" : "Str_Menu_AddNickname", null, "Alt+N", TreeNickname_Click),
                Tile("nickdel", 0xE738, "Str_Menu_RemoveNickname", null, "Alt+Shift+N", TreeNicknameRemove_Click, nicknamed),
                Tile("properties", 0xE946, "Str_Menu_Properties", null, "Alt+Enter", TreeProperties_Click),
                Tile("shellmenu", 0xE712, "Str_Menu_ShellMenu", null, "Shift+F10", TreeShellMenu_Click),
            ]);
            _treeTiles = (signature, slot);
            return slot;
        }

        private static FolderNode? NodeUnder(DependencyObject? d)
        {
            while (d != null)
            {
                if (d is TreeViewItem tvi) return tvi.DataContext as FolderNode;
                d = d is System.Windows.Media.Visual or System.Windows.Media.Media3D.Visual3D
                    ? System.Windows.Media.VisualTreeHelper.GetParent(d)
                    : System.Windows.LogicalTreeHelper.GetParent(d);
            }
            return null;
        }

        private string? TreeMenuPath() => _treeMenuNode?.Path;

        private void TreeOpenNewTab_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p) OpenFolderInNewTab(p);
        }

        private void TreeShowInExplorer_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p) ShowFolderInExplorer(p);
        }

        // The folder verbs the tree card and the saved place card share. A folder is a folder
        // wherever it is listed, so both cards run the same code on the path they opened on.
        private void OpenFolderInNewTab(string path)
        {
            CaptureTab(_active);              // Tabs.cs - always a NEW tab, that is what was asked
            ActivateTab(CreateTab());
            _ = NavigateTo(path);
        }

        private static void ShowFolderInExplorer(string path)
        {
            if (Directory.Exists(path))
                System.Diagnostics.Process.Start(KillerShell.Services.SystemTools.Explorer, $"/select,\"{path.TrimEnd('\\')}\"");
        }

        private void SearchInFolder(string path)
        {
            _titleSearchScope = 0;
            if (!CanShowListing(_active))
            {
                CaptureTab(_active);
                CreateSearchFromTab(_active, path);
            }
            _active.PipeFiles = null;
            _active.PipeLabel = string.Empty;
            _active.PipeArgs = null;
            Pane.RootPathBox.Text    = path;
            Pane.ScopePathLabel.Text = path;
            _active.RootPath    = path;
            if (!_searchOpen) ToggleSearchPanel();   // SearchPanel.cs - nothing to type into otherwise
            else ApplySearchPanel(false);
        }

        private void TreeTerminal_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p)
                OpenShell(Terminal.TerminalProfileStore.ForFolder(p), p);
        }

        private void TreeTerminalAdmin_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p)
                OpenShell(Terminal.TerminalProfile.PowerShell(elevated: true), p);    // TerminalTabs.cs
        }

        private void TreeAnalyze_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p) AnalyzeFolder(p);   // StorageTabs.cs
        }

        private void TreeSearchHere_Click(object sender, RoutedEventArgs e)
        {
            if (TreeMenuPath() is { } p) SearchInFolder(p);
        }

        private void TreeFavorite_Click(object sender, RoutedEventArgs e)
        {
            string? p = TreeMenuPath();
            if (p == null) return;
            if (IsBookmarked(p)) RemoveBookmark(p); else AddBookmark(p);   // Bookmarks.cs
        }

        private void TreeCopyPath_Click(object sender, RoutedEventArgs e)
        {
            string? p = TreeMenuPath();
            if (p != null) PutOnClipboard(Services.DevicePath.Is(p) ? Services.DevicePath.Shown(p) : p, "Str_Status_Copied", "1");   // ResultsMenu.cs
        }

        private void TreeProperties_Click(object sender, RoutedEventArgs e)
        {
            string? p = TreeMenuPath();
            if (p == null || !Directory.Exists(p)) return;
            AfterMenuCloses(() =>                                   // ResultsMenu.cs
            {
                if (!Services.ShellContextMenu.ShowProperties(p))
                    SetTabStatusKey(_active, "Str_Status_ShellFailed");
            });
        }

        private void TreeShellMenu_Click(object sender, RoutedEventArgs e)
        {
            string? p = TreeMenuPath();
            if (p == null || !Directory.Exists(p)) return;
            AfterMenuCloses(() =>
            {
                PutSearchAway();   // SearchPanel.cs
                if (!Services.ShellContextMenu.Show(this, [p]))
                    SetTabStatusKey(_active, "Str_Status_ShellFailed");
            });
        }

        private readonly ConditionalWeakTable<FolderNode, FolderTreeExpansionState> _treeExpansions = new();

        private sealed class FolderTreeExpansionState
        {
            internal bool IsExpanded;
            internal bool RefreshOnExpand;

            internal FolderTreeExpansionState(FolderNode node)
            {
                node.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName != nameof(FolderNode.IsExpanded) || node.IsExpanded) return;
                    IsExpanded = false;
                    RefreshOnExpand = true;
                };
            }
        }

        // TreeViewItem.Expanded is attached at the TreeView, so this fires for every node at any
        // depth - which is the point: one handler drives the whole lazy load.
        private async void FolderTree_Expanded(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not TreeViewItem tvi) return;
            if (tvi.DataContext is not FolderNode node) return;
            var state = _treeExpansions.GetValue(node, n => new FolderTreeExpansionState(n));
            if (state.IsExpanded) return;
            state.IsExpanded = true;
            // A collapsed branch is not watched (TreeWatcher.cs), so the children it cached can
            // be out of date by the time it is opened again. Recycling an already-open branch
            // also raises Expanded, but must not start another disk enumeration.
            bool reopened = state.RefreshOnExpand && node.IsLoaded && !node.IsGroup;
            state.RefreshOnExpand = false;
            await node.LoadChildrenAsync();
            if (reopened && !_treeRestoring) await node.RefreshAsync(deep: false);
            SaveTreeExpansion();
            SyncTreeWatchers();
        }

        // Only here to record the change. Nothing is unloaded on collapse: the children stay
        // cached so reopening the same branch is instant, which is also why RefreshAsync has
        // something to re-enumerate.
        private void FolderTree_Collapsed(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource is not TreeViewItem tvi || tvi.DataContext is not FolderNode node) return;
            // Wait for the two-way binding. A recycled container can collapse while the
            // model remains expanded; that does not change saved expansion or watchers.
            Dispatcher.BeginInvoke(new Action(() =>
            {
                if (node.IsExpanded) return;
                SaveTreeExpansion();
                SyncTreeWatchers();
            }), System.Windows.Threading.DispatcherPriority.DataBind);
        }

        // ── Expansion memory ─────────────────────────────────────
        // Which branches were open, so the tree comes back the way it was left instead of as a
        // row of bare drive letters. The alternative - reopening only the active tab's folder -
        // was rejected because the tree is not a breadcrumb: the branches you keep open are the
        // three or four places you actually work, and most of them are not where you are now.

        private const string TreeExpandedKey = "TreeExpanded";

        // A ceiling rather than a real limit. Nobody keeps two hundred branches open on purpose,
        // but a registry value has to stay a registry value.
        private const int TreeExpandedMax = 200;

        // Set while the saved branches are being reopened. Each of those reopens raises Expanded,
        // and saving from inside the restore would write the half-finished list back out.
        private bool _treeRestoring;

        /// <summary>Record the open branches, deepest-visible-first order preserved.</summary>
        /// <remarks>
        /// Recursion stops at a closed node. A child of a collapsed parent can still carry
        /// IsExpanded - WPF keeps the flag so reopening the parent shows the branch as it was -
        /// but it is not open on screen, and restoring it would mean force-opening the parent
        /// the user deliberately shut.
        /// </remarks>
        private void SaveTreeExpansion()
        {
            if (_treeRestoring || DemoMode) return;

            var open = new List<string>();

            void Walk(FolderNode n)
            {
                if (!n.IsExpanded || open.Count >= TreeExpandedMax) return;
                if (!string.IsNullOrEmpty(n.Path)) open.Add(n.Path);
                foreach (var c in n.Children) Walk(c);
            }

            foreach (var r in _treeRoots) Walk(r);

            Services.ThemeManager.SetSetting(TreeExpandedKey, string.Join("|", open));
        }

        /// <summary>Reopen the branches that were open when the window last closed.</summary>
        /// <remarks>
        /// Shortest path first, so a parent is loaded before the child that has to be matched
        /// against its listing. Anything that has since been renamed, deleted, unmounted or
        /// hidden simply stops that one chain - a stale entry is not an error, and the rest of
        /// the tree still comes back.
        /// </remarks>
        internal async Task RestoreTreeExpansionAsync()
        {
            if (DemoMode) return;

            string saved = Services.ThemeManager.GetSetting(TreeExpandedKey) ?? string.Empty;
            if (saved.Length == 0) return;

            _treeRestoring = true;
            try
            {
                foreach (string p in saved.Split('|')
                                          .Where(s => s.Length > 0)
                                          .OrderBy(s => s.Length))
                    await ExpandTreePath(p);
            }
            finally { _treeRestoring = false; }
            SyncTreeWatchers();
        }

        /// <summary>
        /// Expand the chain down to <paramref name="folder"/> INCLUDING the folder itself.
        /// </summary>
        /// <remarks>
        /// The one difference from RevealInTree, which deliberately leaves the destination's own
        /// expander alone because the user is navigating INTO it. Here the destination is a
        /// branch that was open, so it has to end up open.
        /// </remarks>
        private async Task ExpandTreePath(string folder)
        {
            string full;
            if (Services.WslDistributions.TryParsePath(folder, out string distro, out string linuxPath)) folder = Services.WslDistributions.ToWindowsPath(distro, linuxPath);
            try { full = System.IO.Path.GetFullPath(folder); }
            catch { return; }

            var (group, root) = TreeRootFor(full);
            if (root == null) return;   // drive gone since last run
            if (group != null) group.IsExpanded = true;

            var current = root;
            await current.LoadChildrenAsync();
            current.IsExpanded = true;

            foreach (string seg in RelativeSegments(root.Path, full))
            {
                var next = current.Children.FirstOrDefault(
                    c => string.Equals(c.Name, seg, current.IsGroup || !Services.WslDistributions.TryParsePath(current.Path, out _, out _) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                if (next == null) return;   // renamed, deleted, or hidden by the current filter

                current = next;
                await current.LoadChildrenAsync();
                current.IsExpanded = true;
            }
        }

        private void FolderTree_SelectedItemChanged(object sender, RoutedPropertyChangedEventArgs<object> e)
        {
            // The previous row may already have been recycled, so its two-way binding can no
            // longer clear the model's selection when WPF selects another container.
            if (e.OldValue is FolderNode previous && !ReferenceEquals(previous, e.NewValue))
                previous.IsSelected = false;
            if (_treeSyncing) return;
            if (e.NewValue is not FolderNode node) return;
            if (node.IsGroup)
            {
                node.IsExpanded = true;
                if (IsNetwork(node.Path)) GoToFolder(node.Path);   // NetworkView.cs
                return;
            }
            if (string.IsNullOrEmpty(node.Path)) return;   // the placeholder, mid-load

            // GoToFolder, not NavigateTo: with a tool tab open there is no listing to navigate
            // and clicking a node did nothing at all. It opens a tab when the current one
            // cannot show a folder (Bookmarks.cs).
            GoToFolder(node.Path);
        }

        /// <summary>
        /// Points the tree at a folder that was reached from somewhere else - a double-click, the
        /// history buttons, the location box. Expands the chain down to it and selects it.
        /// </summary>
        /// <remarks>
        /// Only ever expands. Collapsing anything the user opened on their way somewhere else
        /// would make the tree feel like it was fighting them.
        /// </remarks>
        internal async Task RevealInTree(string folder)
        {
            if (!_treeOpen || string.IsNullOrEmpty(folder)) return;

            string full;
            if (Services.WslDistributions.TryParsePath(folder, out string distro, out string linuxPath)) folder = Services.WslDistributions.ToWindowsPath(distro, linuxPath);
            try { full = System.IO.Path.GetFullPath(folder); }
            catch { return; }

            // Root first, then each ancestor in turn. Every step has to await its own load or
            // the next segment has nothing to match against.
            var (group, root) = TreeRootFor(full);
            if (root == null) return;

            var segments = RelativeSegments(root.Path, full).ToList();

            var current = root;
            var chain = new List<FolderNode> { root };
            if (group != null)
            {
                // A network place sits one level down, inside the Network group.
                group.IsExpanded = true;
                chain.Insert(0, group);
            }
            if (segments.Count > 0)
            {
                await current.LoadChildrenAsync();
                current.IsExpanded = true;
            }

            for (int i = 0; i < segments.Count; i++)
            {
                var next = current.Children.FirstOrDefault(
                    c => string.Equals(c.Name, segments[i], current.IsGroup || !Services.WslDistributions.TryParsePath(current.Path, out _, out _) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                if (next == null) return;   // hidden, or gone since the listing

                current = next;

                // The DESTINATION's own expander is left exactly as the user had it. Only the
                // ancestors are opened, and only because the chain has to be walked to reach it.
                //
                // This used to expand every node including the leaf and then force the leaf shut
                // again. Going UP made that visibly wrong: the folder you are moving INTO is the
                // one already expanded showing where you came from, so slamming it closed
                // collapsed the branch under the cursor and the whole tree jumped. Dual pane only
                // made it obvious - it did the same thing with one pane.
                chain.Add(current);
                if (i == segments.Count - 1) break;

                await current.LoadChildrenAsync();   // needed to match the NEXT segment
                current.IsExpanded = true;
            }

            // A nested hold, never a flag set to false: ToggleTreeHidden calls in here from
            // inside its own hold, and releasing early would reopen that guard under it - the
            // same class of bug as the tree toggle navigating the pane (TreeSyncGate.cs).
            using (_treeSync.Enter())
            {
                var item = RealizeFolderTreePath(chain);
                current.IsSelected = true;
                // An expanded item's full bounds include its descendants. Reveal the header
                // so a large subtree cannot push the selected row out of the viewport.
                if (item?.Template.FindName("PART_Header", item) is FrameworkElement header)
                    header.BringIntoView();
                else item?.BringIntoView();
            }
        }

        private TreeViewItem? RealizeFolderTreePath(IReadOnlyList<FolderNode> chain)
        {
            ItemsControl parent = FolderTree;
            TreeViewItem? item = null;
            foreach (var node in chain)
            {
                parent.ApplyTemplate();
                parent.UpdateLayout();
                item = parent.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;
                if (item == null)
                {
                    var presenter = parent is TreeViewItem parentItem
                        ? parentItem.Template.FindName("ItemsHost", parentItem) as ItemsPresenter
                        : FindDescendant<ItemsPresenter>(parent);
                    presenter?.ApplyTemplate();
                    var panel = presenter == null ? null : FindDescendant<Controls.FolderTreeItemsPanel>(presenter);
                    int index = parent.Items.IndexOf(node);
                    if (panel == null || index < 0) return null;
                    panel.Reveal(index);
                    parent.UpdateLayout();
                    item = parent.ItemContainerGenerator.ContainerFromItem(node) as TreeViewItem;
                }
                if (item == null) return null;
                parent = item;
            }
            return item;
        }

        /// <summary>
        /// Re-reads ONE already-expanded branch. Safe to call for any folder at any time: it does
        /// nothing when the tree is closed, and nothing when that branch was never expanded.
        /// </summary>
        /// <remarks>
        /// This is what the browse watcher calls. A branch loads its children exactly once
        /// (LoadChildrenAsync returns early when IsLoaded), so without something re-reading it the
        /// tree keeps whatever was on disk the first time it was opened - a folder created by the
        /// terminal, by another application, or by an installer never appears. That also breaks
        /// navigation rather than just the display: RevealInTree matches segments against these
        /// same cached children, so walking into a folder the tree has not heard of makes it give
        /// up silently and the tree does not move at all.
        /// </remarks>
        internal async Task RefreshTreeBranch(string folder)
        {
            if (!_treeOpen || string.IsNullOrEmpty(folder)) return;
            var node = FindLoadedNode(folder);
            if (node != null) await node.RefreshAsync();
        }

        /// <summary>
        /// The tree's node for a path, WITHOUT loading or expanding anything on the way.
        /// </summary>
        /// <remarks>
        /// Returns null the moment a step has not been loaded. That is the point: a branch nobody
        /// has opened holds nothing stale to correct, and loading it here would expand the tree
        /// behind the user's back every time a file changed on disk.
        /// </remarks>
        private FolderNode? FindLoadedNode(string folder)
        {
            string full;
            if (Services.WslDistributions.TryParsePath(folder, out string distro, out string linuxPath)) folder = Services.WslDistributions.ToWindowsPath(distro, linuxPath);
            try { full = System.IO.Path.GetFullPath(folder); }
            catch { return null; }

            var (_, current) = TreeRootFor(full);
            if (current == null) return null;

            foreach (string seg in RelativeSegments(current.Path, full))
            {
                if (!current.IsLoaded) return null;
                var next = current.Children.FirstOrDefault(
                    c => string.Equals(c.Name, seg, current.IsGroup || !Services.WslDistributions.TryParsePath(current.Path, out _, out _) ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal));
                if (next == null) return null;
                current = next;
            }
            return current;
        }

        /// <summary>
        /// The tree node a path falls under at the top: a root whose path starts it, or else a
        /// network place inside the Network group, returned with that group. The group's own path
        /// is not a real one, so a folder inside a place is matched at a folder boundary instead.
        /// </summary>
        private (FolderNode? group, FolderNode? root) TreeRootFor(string full)
        {
            var root = _treeRoots.FirstOrDefault(
                r => full.StartsWith(r.Path, StringComparison.OrdinalIgnoreCase));
            if (root != null) return (null, root);
            var network = _treeRoots.FirstOrDefault(r => r.IsGroup && r.Path == Services.NetworkPlaces.GroupPath);
            var place = network?.Children
                .Where(c => Services.NetworkPlaces.Contains(c.Path, full.TrimEnd('\\')))
                .OrderByDescending(c => c.Path.Length)
                .FirstOrDefault();
            return place == null ? (null, null) : (network, place);
        }

        private static string[] RelativeSegments(string rootPath, string fullPath)
        {
            string rest = fullPath[rootPath.Length..];
            return rest.Split([ System.IO.Path.DirectorySeparatorChar,
                                      System.IO.Path.AltDirectorySeparatorChar ],
                              StringSplitOptions.RemoveEmptyEntries);
        }
    }
}
