using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Threading;
using KillerFamily.Layout;
using KillerShell.Services;

namespace KillerShell.Shell
{
    // ============================================================
    // Tool search in the title bar. The search button, Ctrl+K or Alt+K opens a box that grows out
    // of the button and takes its place; typing lists matching tools and commands in a list under
    // the box, with their shortcuts, and Enter or a click runs one. It is KillerPDF's tool search.
    // The file search panel (SearchPanel.cs) has no button of its own, so its row is always listed.
    //
    // What is listed and how it ranks is ToolSearchCatalog (Services). Each row runs the same
    // handler its rail button or menu row runs.
    // ============================================================
    public partial class MainWindow
    {
        private const double ToolSearchBoxWidth = 320, ToolSearchNarrowest = 150;

        private readonly List<(Border Row, Border Grain, TextBlock Name, TextBlock Keys, ToolSearchEntry Entry)> _toolSearchRows = [];
        private List<ToolSearchEntry> _toolSearchEntries = [];
        private int _toolSearchSelected = -1;
        private bool _toolSearchOpen, _toolSearchHidTag;
        private IInputElement? _toolSearchReturn;   // what had the keyboard before the box opened

        private static ResourceDictionary? _englishStrings;

        private void InitToolSearch()
        {
            Deactivated += (_, _) => CloseToolSearch(restoreFocus: false);
            LocationChanged += (_, _) => CloseToolSearch(restoreFocus: false);
            SizeChanged += (_, _) => CloseToolSearch(restoreFocus: false);
            PreviewMouseDown += (_, e) =>
            {
                var source = e.OriginalSource as DependencyObject;
                if (_toolSearchOpen && !IsPressInside(source, ToolSearchHost) && !IsPressInside(source, ToolSearchCard))
                    CloseToolSearch(restoreFocus: false);
            };
            // A shortcut that moves the keyboard elsewhere, such as Ctrl+L, puts the box away.
            ToolSearchInput.LostKeyboardFocus += (_, _) => Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (_toolSearchOpen && !ToolSearchInput.IsKeyboardFocusWithin) CloseToolSearch(restoreFocus: false);
            }));
        }

        private void ToolSearchInput_TextChanged(object sender, TextChangedEventArgs e)
        {
            ToolSearchHint.Visibility = ToolSearchInput.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
            RefreshToolSearchResults();
        }

        // The list hangs straight off the box: the corners where they meet go square while it is open.
        private double ToolSearchRoom => Math.Max(80, (ActualHeight - 80) / Math.Max(0.5, _appScale));

        private void ToolSearchPopup_Opened(object sender, EventArgs e)
        {
            FlyoutOpened();   // SearchPanel.cs
            // WPF reuses the popup's last size when the window changed width and reading direction
            // while the list was closed, which cut the list's edge off. Measure the whole popup afresh.
            for (DependencyObject? part = ToolSearchCard; part != null; part = VisualTreeHelper.GetParent(part))
                (part as UIElement)?.InvalidateMeasure();
            ToolSearchBox.CornerRadius = SquareCorners(ComboDrop.SquareBottom, ToolSearchBox.CornerRadius);
            ToolSearchBox.SetResourceReference(EffectProperty, "ComboPopupShadow");
            ToolSearchCard.CornerRadius = SquareCorners(ComboDrop.SquareTop, ToolSearchCard.CornerRadius);
        }

        private void ToolSearchPopup_Closed(object sender, EventArgs e)
        {
            ToolSearchBox.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            ToolSearchBox.ClearValue(EffectProperty);
            ToolSearchCard.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
        }

        private static CornerRadius SquareCorners(IValueConverter square, CornerRadius radius) =>
            (CornerRadius)square.Convert(radius, typeof(CornerRadius), null!, CultureInfo.InvariantCulture);

        /// <summary>
        /// Ctrl+K opens the box everywhere but in a shell, where it clears to the end of the line.
        /// Alt+K opens it from a shell too.
        /// </summary>
        internal static bool IsToolSearchChord(Key key, bool ctrl, bool shift, bool alt, bool shellHasFocus)
            => key == Key.K && !shift && (alt ? !ctrl : ctrl && !shellHasFocus);

        internal void ToggleToolSearch()
        {
            if (_toolSearchOpen) CloseToolSearch(restoreFocus: true);
            else OpenToolSearch();
        }

        private void OpenToolSearch()
        {
            if (_searchOpen) TitleSearchPopup.IsOpen = false;   // TitleSearch.cs: one title bar flyout at a time
            _toolSearchOpen = true;
            ShowTitleBarForSearch();   // CompactMode.cs
            _toolSearchReturn = Keyboard.FocusedElement;
            _toolSearchEntries = BuildToolSearchEntries();
            // The bar's own units, which grow with the app size (KillerUI TitleBarSize). The list below takes them over.
            double scale = Math.Max(0.5, _appScale);
            double caption = ToolSearchBox.TryFindResource("CaptionButtonHeight") is double height ? height : 32;
            ToolSearchBox.Height = Math.Min(24, caption);
            ToolSearchInput.Text = "";
            RefreshToolSearchResults();

            // The box takes the search button's place and leaves the wordmark alone in a narrow window.
            double buttonWidth = SearchPanelBtn.ActualWidth + SearchPanelBtn.Margin.Left + SearchPanelBtn.Margin.Right;
            double others = ((FrameworkElement)ToolSearchHost.Parent).ActualWidth - ToolSearchHost.ActualWidth - buttonWidth;
            double logo = LogoBar.IsVisible ? LogoBar.ActualWidth : PlainTitle.ActualWidth;
            double room = ActualWidth / scale - others - logo - 56;
            // In a narrow administrator window the tag steps aside, so the Close button stays in view
            // and the list under the box stays inside the window.
            if (room < ToolSearchBoxWidth && ElevatedTag.IsVisible)
            {
                room += ElevatedTag.ActualWidth + ElevatedTag.Margin.Left + ElevatedTag.Margin.Right;
                ElevatedTag.Visibility = Visibility.Collapsed;
                _toolSearchHidTag = true;
            }
            double width = Math.Max(ToolSearchNarrowest, Math.Min(ToolSearchBoxWidth, room));
            SearchPanelBtn.Visibility = Visibility.Collapsed;
            ToolSearchBox.Visibility = Visibility.Visible;

            ToolSearchCard.MinWidth = width;
            // Every row shows when the window is tall enough; a shorter one scrolls the list.
            ToolSearchScroll.MaxHeight = ToolSearchRoom;

            // The box grows out of the button, then the list drops from it.
            if (Services.Motion.Slides)
            {
                var grow = new DoubleAnimation(buttonWidth, width, Controls.Anim.Length(Controls.Anim.GrowMs))
                {
                    EasingFunction = Controls.Anim.SlideEase,
                };
                grow.Completed += (_, _) =>
                {
                    if (!_toolSearchOpen) return;
                    ToolSearchBox.BeginAnimation(WidthProperty, null);
                    ToolSearchBox.Width = width;
                    ToolSearchPopup.IsOpen = true;
                };
                ToolSearchBox.BeginAnimation(WidthProperty, grow);
            }
            else
            {
                ToolSearchBox.Width = width;
                ToolSearchPopup.IsOpen = true;
            }
            ToolSearchBox.UpdateLayout();
            Keyboard.Focus(ToolSearchInput);
        }

        private void CloseToolSearch(bool restoreFocus)
        {
            if (!_toolSearchOpen) return;
            _toolSearchOpen = false;
            bool hadFocus = ToolSearchInput.IsKeyboardFocusWithin;
            ToolSearchPopup.IsOpen = false;
            ToolSearchBox.BeginAnimation(WidthProperty, null);
            ToolSearchBox.Width = 0;
            ToolSearchBox.Visibility = Visibility.Collapsed;
            SearchPanelBtn.Visibility = Visibility.Visible;
            if (_toolSearchHidTag) ElevatedTag.Visibility = Visibility.Visible;
            _toolSearchHidTag = false;
            if (restoreFocus && hadFocus)
            {
                // Back to where the hand was, so Esc leaves a shell or a document as it found it.
                if (_toolSearchReturn is not UIElement { IsVisible: true } target || !ReferenceEquals(Keyboard.Focus(target), target))
                    Keyboard.Focus(this);
            }
            _toolSearchReturn = null;
            SyncCompactBars(animate: true);   // CompactMode.cs
        }

        // The key that opens the box, and the keys typed into it. Arrows move through the list, Enter
        // runs the highlighted row and Esc and Tab close the box. True means the window is done with
        // the key: the box keeps its typing keys, and lets through the chords a shell lets through.
        private bool HandleToolSearchKey(KeyEventArgs e)
        {
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0, shift = (mods & ModifierKeys.Shift) != 0, alt = (mods & ModifierKeys.Alt) != 0;
            if (IsToolSearchChord(e.Key == Key.System ? e.SystemKey : e.Key, ctrl, shift, alt, TerminalHasFocus))
            {
                ToggleToolSearch();
                e.Handled = true;
                return true;
            }
            if (!_toolSearchOpen || !ToolSearchInput.IsKeyboardFocusWithin) return false;
            if (e.Key == Key.E && ctrl && !shift && !alt) return false;   // over to the file search, whose button the box covers
            if (ctrl || alt) return !IsWindowChord(e, ctrl, shift, alt);   // TerminalTabs.cs
            switch (e.Key)
            {
                case Key.Escape:
                case Key.Tab:
                    CloseToolSearch(restoreFocus: true);
                    break;
                case Key.Down:
                    SelectToolSearchRow(_toolSearchSelected + 1, announce: true);
                    break;
                case Key.Up:
                    SelectToolSearchRow(_toolSearchSelected - 1, announce: true);
                    break;
                case Key.PageDown:
                    SelectToolSearchRow(_toolSearchSelected + 5, announce: true);
                    break;
                case Key.PageUp:
                    SelectToolSearchRow(_toolSearchSelected - 5, announce: true);
                    break;
                case Key.Enter:
                    if (_toolSearchSelected >= 0) RunToolSearchEntry(_toolSearchRows[_toolSearchSelected].Entry);
                    break;
                default:
                    return !IsWindowChord(e, ctrl, shift, alt);
            }
            e.Handled = true;
            return true;
        }

        private void RunToolSearchEntry(ToolSearchEntry entry)
        {
            CloseToolSearch(restoreFocus: true);
            // After the box has closed and the keyboard is back where it was.
            if (entry.Run != null) Dispatcher.BeginInvoke(DispatcherPriority.Input, entry.Run);
        }

        // ── What the box finds ──────────────────────────────────────────────────────────────────

        /// <summary>Every row for the current language, tab and installed shells.</summary>
        internal List<ToolSearchEntry> BuildToolSearchEntries()
        {
            var none = new RoutedEventArgs();
            var run = new Dictionary<string, Action>
            {
                ["processes"] = () => RailProcessesOpen_Click(this, none),
                ["processesadmin"] = () => RailProcessesAdmin_Click(this, none),
                ["performance"] = () => PerformanceRail_Click(this, none),
                ["storage"] = () => RailStorageOpen_Click(this, none),
                ["connections"] = OpenConnections,
                ["pcsettings"] = () => OpenPcSettings(),
                ["storageadmin"] = () => RailStorageAdmin_Click(this, none),
                ["registry"] = () => RegistryEditorRail_Click(this, none),
                ["eventviewer"] = () => EventViewerRail_Click(this, none),
                ["psadmin"] = () => RailShellPsAdmin_Click(this, none),
                ["cmdadmin"] = () => RailShellCmdAdmin_Click(this, none),
                ["psprofile"] = EditPreferredProfile,
                ["profiles"] = () => ManageTerminalProfiles_Click(this, none),
                ["newdoc"] = NewDocument,
                ["newdocadmin"] = NewDocumentAdmin,
                ["newtab"] = () => NewTab_Click(this, none),
                ["reopentab"] = ReopenClosedTab,
                ["newwindow"] = OpenNewWindow,
                ["splitpane"] = SplitPane,
                ["sidebyside"] = () => SetPaneOrientation(true),
                ["stacked"] = () => SetPaneOrientation(false),
                ["filesearch"] = ToggleSearchPanel,
                ["bookmarks"] = () => BookmarksBtn_Click(this, none),
                ["sidebar"] = ToggleTreePanel,
                ["menubar"] = ToggleMenuBar,
                ["compact"] = ToggleCompactMode,
                ["theme"] = () => ThemeButton_Click(this, none),
                ["language"] = () => LangButton_Click(this, none),
                ["settings"] = ShowAppSettings,
                ["shortcuts"] = () => Shortcuts_Click(this, none),
                ["about"] = ShowAboutOverlay,
            };
            // These need a folder: a new file goes into it, and the rest act on its listing.
            if (TargetFolder() != null) run["newfile"] = NewFileHere;
            if (!DemoMode) run["network"] = () => GoToFolder(NetworkPlace);
            if (CanMapDrives) run["mapdrive"] = () => MapDrive();   // NetworkView.cs
            if (_active != null && CanShowListing(_active))
            {
                run["hidden"] = () => ShowHidden_Click(this, none);
                run["exporthtml"] = () => Export_Click(this, none);
                run["exportcsv"] = () => ExportCsv_Click(this, none);
                run["invert"] = InvertSelection;   // ResultsView.cs
            }

            var entries = ToolSearchCatalog.Items.Where(item => run.ContainsKey(item.Id))
                .Select(item => new ToolSearchEntry(item.Id, item.Group, Sentence(Loc(item.LabelKey)),
                    EnglishText(item.LabelKey), item.Keywords, ShortcutKeysFor(item.ShortcutLabel), run[item.Id]))
                .ToList();

            // Named for what it would undo, so it can't be taken for the text editor's Undo.
            if (Undoable.Next is { } last)
                entries.Add(new ToolSearchEntry("undo", "File", Loc(UndoLabelKey(last)), EnglishText(UndoLabelKey(last)),
                    "undo revert take back restore copy move rename new folder delete", ShortcutKeysFor("Str_Ks_UndoFiles"), () => _ = UndoFiles()));
            if (Undoable.NextRedo is { } undone)
                entries.Add(new ToolSearchEntry("redo", "File", Loc(UndoLabelKey(undone, redo: true)), EnglishText(UndoLabelKey(undone, redo: true)),
                    "redo again repeat copy move rename new folder delete", ShortcutKeysFor("Str_Ks_RedoFiles"), () => _ = UndoFiles(redo: true)));

            // The shells this computer has, as the rail's terminal card lists them, ahead of the
            // fixed terminal rows. The default one answers to plain "terminal".
            string? folder = _active?.LaunchProfile?.BrowsePath(_active.CurrentFolder) ?? _active?.CurrentFolder;
            string defaultId = ThemeManager.GetSetting("DefaultTerminalProfile") ?? "pwsh";
            string terminal = Loc("Str_Ks_ScopeTerminal");
            entries.InsertRange(entries.FindIndex(entry => entry.Group == ToolSearchCatalog.Terminal),
                Terminal.TerminalProfileStore.Load().Where(profile => !profile.Hidden)
                    .OrderByDescending(profile => profile.Id == defaultId)
                    .Select(profile => new ToolSearchEntry("shell:" + profile.Id, ToolSearchCatalog.Terminal, profile.Name,
                        profile.Id == defaultId ? "Terminal" : "Terminal " + profile.Name,
                        terminal + " console shell prompt " + (profile.Id == "cmd" ? "cmd" : profile.Id == "pwsh" ? "ps pwsh" : "linux bash wsl"),
                        profile.Id == defaultId ? "F8" : profile.Id == "cmd" ? "Shift+F8" : "",
                        () => OpenShell(profile.Resolve(), profile.StartFolder.Length > 0 ? null : folder))));
            return entries;
        }

        // The keys a row shows come from the shortcut table, so the two cannot disagree. An action
        // with two ways in shows the first, as its tile does.
        private static string ShortcutKeysFor(string label)
        {
            if (label.Length == 0) return "";
            string keys = KsAll.Where(row => row.Label == label && row.Keys.Length > 0).Select(row => row.Keys).FirstOrDefault() ?? "";
            int second = keys.IndexOf(" / ", StringComparison.Ordinal);
            return second > 0 ? keys.Substring(0, second) : keys;
        }

        // The shortcut card writes its rows in lower case; here they sit beside tool names.
        private static string Sentence(string text)
            => text.Length == 0 ? text : char.ToUpper(text[0], CultureInfo.CurrentUICulture) + text.Substring(1);

        // English names are searched in every language, so "event viewer" finds Ereignisanzeige.
        internal static string EnglishText(string labelKey)
        {
            _englishStrings ??= new ResourceDictionary
                { Source = new Uri("pack://application:,,,/KillerShell;component/Strings/en-US.xaml") };
            return _englishStrings[labelKey] as string ?? "";
        }

        // ── The list ────────────────────────────────────────────────────────────────────────────

        private void RefreshToolSearchResults()
        {
            var shown = ToolSearchCatalog.Find(ToolSearchInput.Text, _toolSearchEntries);
            ToolSearchList.Children.Clear();
            _toolSearchRows.Clear();
            _toolSearchSelected = -1;
            if (shown.Count == 0)
            {
                var none = ToolSearchText(Loc("Str_ToolSearch_None"), 12, "MutedTextBrush");
                none.Margin = new Thickness(8, 6, 8, 6);
                ToolSearchList.Children.Add(none);
            }
            shown = ToolSearchCatalog.WithFileSearch(ToolSearchInput.Text, shown, _toolSearchEntries);
            string? group = null;
            foreach (var entry in shown)
            {
                if (entry.Group != group)
                {
                    ToolSearchList.Children.Add(ToolSearchHeader(entry.Group, first: group == null));
                    group = entry.Group;
                }
                ToolSearchList.Children.Add(ToolSearchRow(entry, _toolSearchRows.Count));
            }
            SelectToolSearchRow(0, announce: ToolSearchInput.Text.Length > 0);
        }

        private static TextBlock ToolSearchText(string text, double size, string brush)
        {
            var block = new TextBlock { Text = text, FontSize = size, VerticalAlignment = VerticalAlignment.Center };
            block.SetResourceReference(TextBlock.FontFamilyProperty, "UiFont");
            block.SetResourceReference(TextBlock.ForegroundProperty, brush);
            return block;
        }

        private static TextBlock ToolSearchHeader(string group, bool first)
        {
            (string label, string brush) = group switch
            {
                ToolSearchCatalog.Tools => ("Str_TT_SystemTools", "KsCatSearch"),
                ToolSearchCatalog.Terminal => ("Str_Ks_ScopeTerminal", "KsCatTabs"),
                ToolSearchCatalog.Editor => ("Str_Ks_ScopeEditor", "KsCatEdit"),
                _ => (KsCatLabelKey(group), "KsCat" + group),   // ShortcutsOverlay.cs
            };
            var header = ToolSearchText(Loc(label).ToUpper(CultureInfo.CurrentUICulture), 10, brush);
            header.FontWeight = FontWeights.Bold;
            header.Margin = new Thickness(8, first ? 4 : 8, 8, 2);
            return header;
        }

        private Border ToolSearchRow(ToolSearchEntry entry, int index)
        {
            var name = ToolSearchText(entry.Name, 12, "TextBrush");
            var keys = ToolSearchText(entry.Keys, 11, "MutedTextBrush");
            // Key names read left to right in every language; only their place in the row mirrors.
            keys.FlowDirection = FlowDirection.LeftToRight;
            name.Margin = new Thickness(0, 0, 24, 0);
            var line = new DockPanel { LastChildFill = true };
            DockPanel.SetDock(keys, Dock.Right);
            line.Children.Add(keys);
            line.Children.Add(name);
            line.Margin = new Thickness(8, 5, 8, 5);
            // The card's grain lies under the rows, so a highlighted row's solid fill carries its own.
            var grain = new Border { IsHitTestVisible = false, Visibility = Visibility.Collapsed };
            grain.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            grain.SetResourceReference(Border.BackgroundProperty, "GrainTileBrush");
            grain.SetResourceReference(OpacityProperty, "GrainOpacity");
            var row = new Border
            {
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = new Grid { Children = { grain, line } },
                Tag = entry.Id,
            };
            row.SetResourceReference(Border.CornerRadiusProperty, "SmallCornerRadius");
            row.MouseEnter += (_, _) => SelectToolSearchRow(index, announce: false);
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                RunToolSearchEntry(entry);
            };
            _toolSearchRows.Add((row, grain, name, keys, entry));
            return row;
        }

        // Highlights one row the way a menu highlights its item, keeps it in view, and reads it out
        // when the keyboard chose it: the keyboard itself never leaves the box.
        private void SelectToolSearchRow(int index, bool announce)
        {
            if (_toolSearchRows.Count == 0) return;
            index = Math.Max(0, Math.Min(index, _toolSearchRows.Count - 1));
            if (_toolSearchSelected >= 0)
            {
                var (oldRow, oldGrain, oldName, oldKeys, _) = _toolSearchRows[_toolSearchSelected];
                oldRow.Background = Brushes.Transparent;
                oldGrain.Visibility = Visibility.Collapsed;
                oldName.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
                oldKeys.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            }
            _toolSearchSelected = index;
            var (row, grain, name, keys, entry) = _toolSearchRows[index];
            row.SetResourceReference(Border.BackgroundProperty, "MenuHoverBrush");
            grain.Visibility = Visibility.Visible;
            name.SetResourceReference(TextBlock.ForegroundProperty, "MenuHoverTextBrush");
            keys.SetResourceReference(TextBlock.ForegroundProperty, "MenuHoverTextBrush");
            row.BringIntoView();
            if (!announce) return;
            AutomationProperties.SetName(ToolSearchAnnouncer, entry.Keys.Length > 0 ? entry.Name + ", " + entry.Keys : entry.Name);
            (UIElementAutomationPeer.FromElement(ToolSearchAnnouncer) ?? UIElementAutomationPeer.CreatePeerForElement(ToolSearchAnnouncer))
                ?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
        }
    }
}
