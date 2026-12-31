using KillerShell.Controls;
using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Models;   // SearchResult - the selected row the nickname keys act on

// Keyboard routes for commands that used to be mouse-only. Partial of MainWindow.
//
// Window_PreviewKeyDown calls HandleCommandKey after its applet handover guards, so a focused
// shell, document or tool tab still keeps every key that is not a window chord, and before its
// own chain, so a focused folder tree can claim the results menu's keys for its own selection.
//
// Every key here is also on the F1 card (KsAll, ShortcutsOverlay.cs), on the menu row that runs
// the same command (InputGestureText), and in the tooltip of the button that runs it.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // Ctrl+Shift +/- steps the app size by this much, the same step KillerNotes and
        // KillerScan use. The wheel over the wordmark keeps its finer AppScaleStep.
        private const double AppScaleKeyStep = 0.05;

        private bool _zeroKeyDown;

        /// <summary>Windows keeps Ctrl+Shift+0 for switching the input language and takes its key-down,
        /// so only the key-up arrives. The missing press is raised then, and goes where a press would.</summary>
        private void InitSizeResetKey()
        {
            AddHandler(Keyboard.PreviewKeyDownEvent, new KeyEventHandler((_, e) => _zeroKeyDown |= e.Key == Key.D0), handledEventsToo: true);
            AddHandler(Keyboard.PreviewKeyUpEvent, new KeyEventHandler((_, e) =>
            {
                if (e.Key != Key.D0) return;
                if (!_zeroKeyDown && Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift))
                    (e.OriginalSource as IInputElement ?? this).RaiseEvent(
                        new KeyEventArgs(e.KeyboardDevice, e.InputSource, e.Timestamp, Key.D0) { RoutedEvent = Keyboard.PreviewKeyDownEvent });
                _zeroKeyDown = false;
            }), handledEventsToo: true);
        }

        private static Services.PaneSide SideOf(Key arrow) => arrow switch
        {
            Key.Left => Services.PaneSide.Left,
            Key.Right => Services.PaneSide.Right,
            Key.Up => Services.PaneSide.Top,
            _ => Services.PaneSide.Bottom,
        };

        /// <summary>
        /// Runs the command bound to this key, if there is one. True when the key was used.
        /// </summary>
        private bool HandleCommandKey(KeyEventArgs e, bool ctrl, bool shift, bool alt)
        {
            // Alt chords and F10 arrive as Key.System with the real key in SystemKey.
            var key = e.Key == Key.System ? e.SystemKey : e.Key;

            if (!ctrl && !alt && key == Key.F6)
            {
                SwitchFocusedPane(shift ? -1 : 1);   // Panes.cs
                e.Handled = true;
                return true;
            }

            // AltGr (Ctrl+Alt with the right Alt key down) reaches here when its key gives no
            // character on the layout: Window_PreviewKeyDown returns it as text first only for a
            // key the layer fills (AltGrKey.cs), and the arrow keys are empty. So the
            // pane chords refuse the right Alt key on a layout that has an AltGr layer; a layout
            // with none, US included, keeps its right Ctrl+Alt chords.
            if (ctrl && alt && shift && key is Key.Left or Key.Right or Key.Up or Key.Down)
            {
                bool rightAltDown = Keyboard.IsKeyDown(Key.RightAlt);
                if (!CtrlAltChord.AllowsPaneChord(ctrl, alt, rightAltDown,
                        rightAltDown && LayoutKeyTextProbe.ForCurrentLayout().HasAltGr()))
                    return false;
                if (!e.IsRepeat && !OverlayUp) MoveTabToward(SideOf(key));   // Tiling.cs
                e.Handled = true;
                return true;
            }

            if (ctrl && alt && !shift)
            {
                bool rightAltDown = Keyboard.IsKeyDown(Key.RightAlt);
                if (!CtrlAltChord.AllowsPaneChord(ctrl, alt, rightAltDown,
                        rightAltDown && LayoutKeyTextProbe.ForCurrentLayout().HasAltGr()))
                    return false;
                if (key is Key.Left or Key.Right or Key.Up or Key.Down)
                {
                    if (!OverlayUp) GoToPane(SideOf(key));   // Tiling.cs
                    e.Handled = true;
                    return true;
                }
            }

            // Let the standard sort dropdown commit or cancel its own selection.
            if (Pane.SortChoice.IsDropDownOpen && key is Key.Enter or Key.Escape) return true;

            // The overflow is a Popup declared in the pane, so its keys tunnel through this
            // window handler first. Enter has to pick the focused row rather than run a search,
            // and Esc has to close the flyout rather than offer to quit.
            if (Pane.OverflowPopup.IsOpen)
            {
                if (key == Key.Escape)
                {
                    Pane.OverflowPopup.IsOpen = false;
                    e.Handled = true;
                    return true;
                }
                if (key == Key.Enter && Keyboard.FocusedElement is Button row)
                {
                    row.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent, row));
                    e.Handled = true;
                    return true;
                }
            }

            if (HandleTreeKey(key, ctrl, shift, alt)) { e.Handled = true; return true; }

            // ── Window ───────────────────────────────────────────
            if (ctrl && shift && !alt)
            {
                switch (key)
                {
                    // App size, the family chord (KillerPDF, KillerNotes, KillerScan). The wheel
                    // over the wordmark drives the same scale.
                    case Key.OemPlus: case Key.Add:
                        ApplyAppScale(_appScale + AppScaleKeyStep, persist: true);   // AppScale.cs
                        e.Handled = true; return true;
                    case Key.OemMinus: case Key.Subtract:
                        ApplyAppScale(_appScale - AppScaleKeyStep, persist: true);
                        e.Handled = true; return true;
                    case Key.D0: case Key.NumPad0:
                        ApplyAppScale(1.0, persist: true);
                        e.Handled = true; return true;
                }
            }

            if (RailSizes.HandleKey(e)) return true;   // Alt+Shift+Plus, Minus and 0

            // The keys every Killer app has: the theme menu, the language menu, the release notes and Exit.
            if (alt && shift && !ctrl && key is Key.K or Key.J)
            {
                e.Handled = true;
                if (e.IsRepeat || OverlayUp) return true;
                if (key == Key.K) ThemeButton_Click(this, new RoutedEventArgs());   // ThemeFlyout.cs
                else              LangButton_Click(this, new RoutedEventArgs());    // Language.cs
                return true;
            }
            if (shift && !ctrl && !alt && key == Key.F12)
            {
                e.Handled = true;
                if (!e.IsRepeat) _about.OpenReleaseNotes();
                return true;
            }
            // What Exit on the notification area icon does. A focused shell never gets here with it (TerminalTabs.cs).
            if (ctrl && !shift && !alt && key == Key.Q)
            {
                e.Handled = true;
                if (!e.IsRepeat) _tray.Exit();
                return true;
            }

            if (alt && !ctrl && !shift)
            {
                switch (key)
                {
                    // Alt+B shows or hides the side panels, beside Alt+M for the menubar: the
                    // window's chrome toggles are Alt letters (TreePanel.cs).
                    case Key.B:
                        ToggleTreePanel();
                        e.Handled = true; return true;
                    // F8 opens a terminal, and Alt puts it in a new pane.
                    case Key.F8:
                        if (!e.IsRepeat && !OverlayUp) SplitForShell();   // Tiling.cs
                        e.Handled = true; return true;
                    case Key.H:
                        ToggleTreeHidden();   // FolderTree.cs
                        e.Handled = true; return true;
                }
            }

            // Alt+Shift+Left / Right: which side the folder tree docks to (TreeDock.cs). The arrow
            // of the side it is already on opens or closes it instead.
            if (alt && shift && !ctrl && key is Key.Left or Key.Right)
            {
                if (!e.IsRepeat) TreeSideShortcut(key == Key.Right);
                e.Handled = true; return true;
            }

            // Alt+Shift+G, the family Film Grain chord.
            if (alt && shift && !ctrl && key == Key.G)
            {
                FilmGrainCheck.IsChecked = !Services.FilmGrain.Enabled;
                FilmGrainCheck_Click(this, new RoutedEventArgs()); // ThemeFlyout.cs
                e.Handled = true; return true;
            }

            // Alt+Z wraps the document while one is showing, and compresses the selection on a
            // file tab. The two can never both apply, so they share the key.
            if (alt && !ctrl && !shift && key == Key.Z && _active?.Editor != null)
            {
                EditorWrap_Click(this, new RoutedEventArgs());   // EditorBar.cs
                e.Handled = true;
                return true;
            }

            // ── File browser ─────────────────────────────────────
            // Only while the tab is showing a listing: these mean nothing on a shell, a document
            // or a tool tab, and those keep the key.
            if (_active == null || !CanShowListing(_active)) return false;   // Bookmarks.cs

            if (ctrl && shift && !alt)
            {
                switch (key)
                {
                    case Key.D1: SetResultsView(0); e.Handled = true; return true;   // ResultsView.cs
                    case Key.D2: SetResultsView(1); e.Handled = true; return true;
                    case Key.D3: SetResultsView(2); e.Handled = true; return true;
                    case Key.D4: Density_Click(this, new RoutedEventArgs()); e.Handled = true; return true;   // Density.cs
                }
            }

            // Ctrl+S saves the results as HTML, and with Shift as CSV. On a document it saves the document.
            if (ctrl && !alt && key == Key.S)
            {
                if (!e.IsRepeat)
                {
                    if (shift) ExportCsv_Click(this, new RoutedEventArgs());   // Export.cs
                    else       Export_Click(this, new RoutedEventArgs());
                }
                e.Handled = true;
                return true;
            }

            // Explorer's undo and redo, for copies, moves, renames, new items and deletions. Ctrl+Shift+Z is redo too.
            // A box being typed in keeps its own (Controls/RedoKey.cs).
            if (ctrl && !alt && (key == Key.Z || (key == Key.Y && !shift)) && e.OriginalSource is not System.Windows.Controls.Primitives.TextBoxBase)
            {
                if (!e.IsRepeat && !OverlayUp) _ = UndoFiles(redo: key == Key.Y || shift);   // UndoFiles.cs
                e.Handled = true;
                return true;
            }

            if (ctrl && !shift && !alt && e.OriginalSource is not TextBox)
            {
                // The Ctrl+wheel ladder: icon size, then the next view at either end.
                if (key is Key.OemPlus or Key.Add)      { StepResultsSize(+1); e.Handled = true; return true; }
                if (key is Key.OemMinus or Key.Subtract) { StepResultsSize(-1); e.Handled = true; return true; }
            }

            if (alt && !ctrl)
            {
                switch (key)
                {
                    case Key.O when !shift:
                        FoldersTop_Click(this, new RoutedEventArgs());   // ViewOptions.cs
                        e.Handled = true; return true;
                    case Key.S when !shift:
                        OpenSortMenuFromKeyboard();
                        e.Handled = true; return true;
                    case Key.S:
                        SortDir_Click(this, new RoutedEventArgs());   // Results.cs
                        e.Handled = true; return true;
                    case Key.R when !shift:
                        Recents_Click(Pane);   // Recents.cs
                        e.Handled = true; return true;
                    // The two search options. A shell keeps Alt+C and Alt+F for its command line.
                    case Key.C when !shift:
                        CaseSensitiveCheck.IsChecked = CaseSensitiveCheck.IsChecked != true;
                        e.Handled = true; return true;
                    case Key.F when !shift:
                        AddFilter_Click(this, new RoutedEventArgs());   // MainWindow.xaml.cs
                        e.Handled = true; return true;
                }
            }

            // The rest act on the selected rows, so they need the list to hold the keyboard.
            if (!ResultsListHasFocus()) return false;   // ResultsMenu.cs

            // Shift+F3 is Storage everywhere else, and Storage on the chosen folder here. With nothing to work on
            // it falls through to the window's own Shift+F3.
            if (shift && !ctrl && !alt && key == Key.F3)
            {
                _menuSeed = null;
                _menuBackground = false;
                if (MenuFolder() == null) return false;
                FromKeyboard(MenuAnalyze_Click);   // ResultsMenu.cs
                e.Handled = true;
                return true;
            }

            if (alt && !ctrl)
            {
                switch (key)
                {
                    case Key.N:
                        // The nickname rows act on the row the menu opened on, so the selection
                        // stands in for it here.
                        _menuSeed = Pane.ResultsList.SelectedItem as SearchResult;
                        if (_menuSeed == null) return false;
                        if (OnlyOnDevice()) { }   // DeviceView.cs
                        else if (shift) MenuNicknameRemove_Click(this, new RoutedEventArgs());   // NicknameCommands.cs
                        else       MenuNickname_Click(this, new RoutedEventArgs());
                        _menuSeed = null;
                        e.Handled = true; return true;
                    case Key.Z when !shift:
                        FromKeyboard(MenuCompress_Click);      // ArchiveEdit.cs
                        e.Handled = true; return true;
                    case Key.X:
                        FromKeyboard(shift ? MenuExtractTo_Click : MenuExtractHere_Click);
                        e.Handled = true; return true;
                }
            }

            return false;
        }

        /// <summary>
        /// The folder tree's menu verbs, on the selected node while the tree holds the keyboard.
        /// The keys are the ones the results menu uses for the same verbs, so a hand does not
        /// have to learn a second set for the tree.
        /// </summary>
        private bool HandleTreeKey(Key key, bool ctrl, bool shift, bool alt)
        {
            if (!FolderTree.IsKeyboardFocusWithin) return false;
            if (FolderTree.SelectedItem is not FolderNode node || node.IsGroup) return false;

            Action<object, RoutedEventArgs>? cmd = null;
            if (!ctrl && !shift && !alt)
            {
                if (key == Key.F3) cmd = TreeSearchHere_Click;
                else if (key == Key.F8) cmd = TreeTerminal_Click;
            }
            else if (ctrl && !shift && !alt)
            {
                if (key == Key.F6) cmd = TreeShowInExplorer_Click;
                else if (key == Key.F8) cmd = TreeTerminalAdmin_Click;
                else if (key == Key.D) cmd = TreeFavorite_Click;
                else if (key == Key.Enter) cmd = TreeOpenNewTab_Click;
            }
            else if (shift && !ctrl && !alt)
            {
                if (key == Key.F3) cmd = TreeAnalyze_Click;
                else if (key == Key.F10) cmd = TreeShellMenu_Click;
            }
            else if (ctrl && shift && !alt)
            {
                if (key == Key.C) cmd = TreeCopyPath_Click;
            }
            else if (alt && !ctrl)
            {
                if (key == Key.Enter && !shift) cmd = TreeProperties_Click;
                else if (key == Key.N) cmd = shift ? TreeNicknameRemove_Click : TreeNickname_Click;
            }

            if (cmd == null) return false;
            if (Services.DevicePath.Is(node.Path) && cmd.Method.Name is not (nameof(TreeOpenNewTab_Click) or nameof(TreeCopyPath_Click)))
            {
                SetTabStatusKey(_active, "Str_Device_CopyFirst");   // DeviceView.cs: nothing else has a folder to work on
                return true;
            }
            _treeMenuNode = node;   // FolderTree.cs - what the menu rows act on
            cmd(this, new RoutedEventArgs());
            return true;
        }

        /// <summary>
        /// Opens the standard sort dropdown, including when it is in the toolbar overflow.
        /// </summary>
        private void OpenSortMenuFromKeyboard()
        {
            PutSearchAway();   // SearchPanel.cs
            SyncSortMenu();
            var pane = Pane;
            if (pane.OverflowPanel.Children.Contains(pane.SortControlsHost))
            {
                pane.OverflowPopup.IsOpen = true;
                if (pane.OverflowPopup.Child is UIElement child) Anim.FadeIn(child);
            }
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.Input, (Action)(() =>
            {
                if (Pane != pane) return;
                pane.SortChoice.Focus();
                pane.SortChoice.IsDropDownOpen = true;
            }));
        }
    }
}
