using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using KillerShell.Controls;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Tools;

// Session concerns: the portable Install flow, the smart-Esc quit prompt, and tab
// persistence to the registry. Partial of MainWindow.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        /// <summary>One filter row as the session blob stores it: six fields joined by '~'.</summary>
        public static string EncodeSessionFilter(SearchFilter f) =>
            $"{f.FieldIndex}~{f.ConditionIndex}~{EscapeRowText(f.Text)}~{(f.Date.HasValue ? f.Date.Value.Ticks.ToString() : "")}~{EscapeRowText(SearchFilter.SizeTextToStored(f.SizeText))}~{f.UnitIndex}";

        // EscapeDataString leaves ~ alone (it is unreserved), but ~ is the field separator here.
        private static string EscapeRowText(string text) => Uri.EscapeDataString(text).Replace("~", "%7E");

        /// <summary>Reads one filter row back; null when it has fewer than six fields.</summary>
        public static SearchFilter? DecodeSessionFilter(string row)
        {
            var fp = row.Split('~');
            if (fp.Length < 6) return null;
            var f = new SearchFilter
            {
                FieldIndex     = int.TryParse(fp[0], out int fi) ? fi : 0,
                ConditionIndex = int.TryParse(fp[1], out int ci) ? ci : 0,
                Text           = Uri.UnescapeDataString(fp[2]),
                SizeText       = SearchFilter.SizeTextFromStored(Uri.UnescapeDataString(fp[4])),
                UnitIndex      = int.TryParse(fp[5], out int ui) ? ui : 0,
            };
            if (long.TryParse(fp[3], out long ticks)) f.Date = new DateTime(ticks);
            return f;
        }

        // ═══════════════════════════════════════════════════════════
        //  PORTABLE INSTALL (ported from KillerScan)
        // ═══════════════════════════════════════════════════════════
        private void Install_Click(object sender, RoutedEventArgs e)
        {
            // Already installed machine-wide (by an admin, winget, choco or an RMM)? Then the
            // all-users box is pre-ticked and locked: installing per-user alongside it would
            // leave two copies and two uninstall entries.
            bool machineWide = App.MachineInstallExists();
            bool userInstall = App.UserInstallExists();
            string messageKey = machineWide ? "Str_Dlg_UpdateMachineMsg"
                : userInstall ? "Str_Dlg_UpdateUserMsg" : "Str_Dlg_InstallMsg";
            string detailKey = machineWide ? "Str_Dlg_UpdateMachineBullets"
                : userInstall ? "Str_Dlg_UpdateUserBullets" : "Str_Dlg_InstallBullets";
            string actionKey = (machineWide || userInstall) ? "Str_Btn_DoUpdate" : "Str_Btn_DoInstall";

            var dlg = new ConfirmDialog(
                Loc(messageKey), Loc(detailKey), Loc(actionKey),
                check1Label: Loc("Str_Chk_Desktop"), check1Initial: true,
                check2Label: Loc("Str_Chk_AllUsers"), check2Initial: machineWide) { Owner = this };
            if (machineWide) dlg.LockCheck2(Loc("Str_Dlg_AlreadyAllUsers"));
            dlg.ShowDialog();
            if (!dlg.Confirmed) return;
            if (!ConfirmShutdown()) return;

            PortableBadge.Visibility = Visibility.Collapsed;
            // Only the main window's tabs are the remembered session (SaveTabsOnExit checks).
            SaveTabsOnExit();

            // An all-users install needs UAC. If that is declined the app carries on running as
            // it was, so put the badge back rather than leaving the UI mid-install.
            bool installed = false;
            try
            {
                installed = App.InstallAndRelaunch(wantDesktop: dlg.Check1Checked, allUsers: dlg.Check2Checked);
            }
            finally
            {
                if (!installed)
                {
                    CancelShutdown();
                    PortableBadge.Visibility = Visibility.Visible;
                    SetStatus(Loc("Str_St_InstallCanceled"));
                }
            }
        }

        // ═══════════════════════════════════════════════════════════
        //  SMART QUIT (Esc key AND the window close button)
        // ═══════════════════════════════════════════════════════════
        private bool _closeConfirmed;
        private readonly DiscardApproval<SearchTab> _discards = new();
        private bool _confirmingEditorClose;

        private bool ConfirmShutdown()
        {
            if (!ConfirmEditorClose()) return false;
            _closeConfirmed = true;
            return true;
        }

        private void CancelShutdown()
        {
            _discards.Forget();
            _closeConfirmed = false;
            _exitingFromIcon = false;
        }

        /// <summary>Closes the app for an update that waits for it. False when it stays open: the user kept a document that
        /// changed since they agreed to the update, or answered too late.</summary>
        private bool ExitForUpdate()
        {
            if (!ConfirmShutdown()) return false;
            // That question can stay on screen longer than the new version waits. Closing now would close for nothing.
            if (Services.SelfUpdate.Pending is { StillWaiting: false }) return false;
            Application.Current.Shutdown();   // the window saves its tabs as it closes
            return true;
        }

        /// <summary>Closes the KillerShell taskbar. Replaced by tests.</summary>
        internal static Action CloseTaskbar = Desktop.TaskbarSwitch.CloseUntilNextStart;

        private bool _exitingFromIcon;

        /// <summary>The tray icon asks this before it exits, and so does a Windows session that is ending.</summary>
        private bool ConfirmTrayExit() => _exitingFromIcon = ConfirmShutdown();

        /// <summary>Exit on the tray icon closes all of KillerShell, its taskbar too. Closing or quitting a window
        /// doesn't, because the taskbar is what opens the next one.</summary>
        private void TakeTaskbarAlongOnExit()
        {
            var app = Application.Current;
            app.SessionEnding += (_, _) => _exitingFromIcon = false;   // the taskbar hears about that itself
            app.Exit += (_, _) => { if (_exitingFromIcon) CloseTaskbar(); };
        }

        private bool ConfirmEditorClose()
        {
            // A modal discard dialog pumps the dispatcher. Another exit must wait for it.
            if (_confirmingEditorClose) return false;
            _confirmingEditorClose = true;
            try
            {
                if (_discards.Confirm(AllPanes.SelectMany(pane => pane.Tabs).ToArray(), tab => tab.Editor?.UnsavedState, ConfirmDiscard)) return true;
                _closeConfirmed = false;
                return false;
            }
            finally { _confirmingEditorClose = false; }
        }

        /// <summary>The user has answered Quit.</summary>
        private void ConfirmedClose()
        {
            _closeConfirmed = true;
            Close();
        }

        /// <summary>
        /// Windows asked to end the session, the user confirmed discarding their documents, and
        /// then the sign-out or shutdown was called off (another app blocked it and the user
        /// chose Cancel). WM_ENDSESSION with wParam FALSE says so. The confirmations from that
        /// prompt must not outlive it: left latched, a later close of the window skipped both
        /// the quit prompt and the unsaved-document check, and edits made since were lost.
        /// </summary>
        internal void SessionEndCancelled() => CancelShutdown();

        public enum EscAction { Stay, Close, Prompt }

        // Esc path: a remembered "stay" swallows the key, a remembered "quit" closes.
        private void RequestQuit()
        {
            string remembered = Services.ThemeManager.GetSetting("EscQuit") ?? string.Empty;
            switch (DecideEsc(IsElevated || IsTaskWindow, KeepsNoSessionHere, remembered))
            {
                case EscAction.Stay: return;
                case EscAction.Close: ConfirmedClose(); return;   // still checks unsaved documents
                default: if (ShowQuitDialog()) ConfirmedClose(); return;
            }
        }

        /// <summary>
        /// What Esc does. Admin and task windows close, as they always have. Everywhere else a
        /// remembered choice holds, including in a Ctrl+N or torn-out window; such a window keeps no
        /// session, so with nothing remembered it closes instead of asking about keeping tabs.
        /// </summary>
        internal static EscAction DecideEsc(bool elevatedOrTask, bool keepsNoSession, string remembered)
        {
            if (elevatedOrTask) return EscAction.Close;
            if (remembered == "stay") return EscAction.Stay;
            if (remembered == "quit" || keepsNoSession) return EscAction.Close;
            return EscAction.Prompt;
        }

        // X button / Alt+F4 / caption-menu Close land here without RequestQuit, so the
        // quit prompt (close tabs? remember?) runs for them too. A remembered choice
        // skips the dialog - and note "stay" only suppresses the ESC path; the close
        // button is already an explicit quit, so it always closes. The final close
        // fades the window out first (at the time everything fades, Anim.cs).
        private bool _fadeOutBegun;

        protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
        {
            // Close to system tray: hide before the quit prompt, the tab save or the fade.
            if (_tray.HideInstead(e)) { _exitingFromIcon = false; return; }

            // Stage 1: the quit prompt (unless confirmed, remembered, demo, or ELEVATED).
            //
            // Elevated windows skip this session prompt because they do not persist tabs.
            // They still ask about unsaved documents below.
            if (!_closeConfirmed && !DemoMode && !KeepsNoSessionHere &&
                string.IsNullOrEmpty(Services.ThemeManager.GetSetting("EscQuit")))
            {
                e.Cancel = true;
                Dispatcher.BeginInvoke((Action)(() =>
                {
                    if (ShowQuitDialog()) ConfirmedClose();
                }));
                base.OnClosing(e);
                return;
            }

            if (!ConfirmEditorClose())
            {
                e.Cancel = true;
                base.OnClosing(e);
                return;
            }

            // Stage 2: fade the window out once, then really close.
            if (!_fadeOutBegun)
            {
                // The next window opens here (WindowBounds.cs). Not from an admin window or a
                // handed-off program's, which may be widened or maximized for that one job.
                if (!IsElevated && !IsConsoleWindow) SaveWindowBounds();
                _closeConfirmed = true;   // never re-prompt after the fade starts
                if (!Application.Current.Windows.OfType<MainWindow>().Any(window => window != this)) SessionOwner.Mine.Leave();
                IsEnabled = false;       // no edits after discard approval while the fade runs

                // Give any open Processes tab's background owner-lookup thread, and any open
                // Event Viewer tab's background log read, a chance to stop cleanly before the
                // window (and the process behind it) goes away - see the remark on
                // ProcessListControl.Shutdown() for the crash this prevents.
                ShutdownAllProcessLists();       // ProcessTabs.cs
                ShutdownAllEventViewers();       // EventViewerTabs.cs
                ShutdownAllPerformanceMonitors();// PerformanceTabs.cs
                ShutdownAllRegistryEditors();    // RegistryEditorTabs.cs
                ShutdownAllStorageAnalyzers();   // StorageTabs.cs
                foreach (var pane in LivePanes()) { pane.Sizing?.Stop(); DropSelectedFolder(pane); }   // FolderSizing.cs
            }

            // This close is held while the kit's fade runs, which then closes the window itself. With animations off it goes ahead.
            if (Anim.FadeOutAndClose(this, ref _fadeOutBegun)) e.Cancel = true;
            base.OnClosing(e);
        }

        /// <summary>Shows the quit dialog, persists both checkboxes, returns confirmed.
        /// The tabs checkbox is OPT-OUT: unchecked (default) keeps/remembers open tabs;
        /// ticking "Close my open tabs" is what forgets them.</summary>
        private bool ShowQuitDialog()
        {
            var dlg = QuitQuestion(RunningHere(), Services.ThemeManager.GetSetting("RememberTabs") == "0");
            dlg.Owner = this;
            dlg.ShowDialog();

            Services.ThemeManager.SetSetting("RememberTabs", dlg.Check1Checked ? "0" : "1");
            if (dlg.Check2Checked)
                Services.ThemeManager.SetSetting("EscQuit", dlg.Confirmed ? "quit" : "stay");
            return dlg.Confirmed;
        }

        /// <param name="running">What runs in the terminals (RunningHere in TabTearOut.cs).</param>
        internal static ConfirmDialog QuitQuestion(string? running, bool closeTabs)
        {
            var question = new ConfirmDialog(LocStatic("Str_Dlg_QuitMsg"), "", LocStatic("Str_Btn_Quit"),
                check1Label: LocStatic("Str_Chk_CloseTabs"), check1Initial: closeTabs, check2Label: LocStatic("Str_Chk_RememberChoice"));
            NameRunning(question, running);
            return question;
        }

        // ═══════════════════════════════════════════════════════════
        //  TAB SESSION PERSISTENCE
        //  Each pane persists as a registry string: one line per tab, fields | separated,
        //  free-text fields URI-escaped so user patterns can't break the format.
        // ═══════════════════════════════════════════════════════════
        private void SaveTabsOnExit()
        {
            // Only the main window writes the session: never demo mode, an administrator window,
            // a task window or a Ctrl+N or torn-out window (StartupPaths.cs KeepsNoSession). Held
            // here rather than at each caller, so closing and Install/Update agree. An install that Windows
            // refused lets this window go on, so it asks for the tabs again (Services/SessionOwner.cs).
            if (DemoMode || KeepsNoSessionHere || !SessionOwner.Mine.Take(0)) return;
            try { SaveTabs(); }
            finally { SessionOwner.Mine.Release(); }   // the next window may have them now
        }

        private void SaveTabs()
        {
            // Opt-out model: tabs are remembered UNLESS the user ticked "Close my
            // open tabs" (RememberTabs == "0"). Unset means remember.
            if (Services.ThemeManager.GetSetting("RememberTabs") == "0")
            {
                ForgetSession();
                return;
            }
            // Only the focused tab owns the window-wide search fields. Each pane keeps its
            // own root box.
            CaptureTab(_active);
            foreach (var pane in LivePanes())
                if (pane.Active != null) pane.Active.RootPath = pane.RootPathBox.Text;
            ForgetSession();
            foreach (var pane in LivePanes())
                Services.ThemeManager.SetSetting(TabsKey(pane.Slot), SerializeTabs(pane.Tabs));
            Services.ThemeManager.SetSetting(LayoutKey, PaneHost.Tree.Serialize(pane => pane.Slot));
        }

        // How the window was divided (PaneTree.cs Serialize), by slot number. The first two slots keep the keys their
        // tabs had when there were only two panes.
        private const string LayoutKey = "PaneLayout";

        private static string TabsKey(int slot) => slot switch { 0 => "Tabs", 1 => "TabsRight", _ => "TabsPane" + (slot + 1) };

        private static void ForgetSession()
        {
            Services.ThemeManager.SetSetting(LayoutKey, string.Empty);
            for (int slot = 0; slot < PaneTree<FilePane>.MaxSlots; slot++)
                if (slot < 2 || !string.IsNullOrEmpty(Services.ThemeManager.GetSetting(TabsKey(slot))))
                    Services.ThemeManager.SetSetting(TabsKey(slot), string.Empty);
        }

        private string SerializeTabs(IEnumerable<SearchTab> tabs)
        {
            var lines = new List<string>();
            foreach (var t in tabs)
            {
                // A shell, a document, a Processes tab, an Event Viewer tab and a Performance tab
                // all have LIVE state - a pty, an open buffer, a refresh timer, a loaded log, a
                // window of sparkline history - that a Title/RootPath/pattern blob cannot carry,
                // so saving one the same way a browse/search tab is saved below produced a
                // placeholder that LOOKED like the real thing on restore but was not: no control,
                // no glyph, IsProcessList/IsTerminal/IsEditor/IsEventViewer/IsPerformanceMonitor
                // all false. For Processes specifically that is what caused two "Processes" tabs
                // to exist at once (2026-08-02) - OpenTaskManager's singleton check scans
                // for IsProcessList == true, so it walked straight past the broken restored one
                // and opened a second, real one right next to it. A Performance tab's live
                // counters and hardware inventory have no meaningful "restore" state either way -
                // there is nothing to resurrect, only something to reopen fresh - so it follows
                // the same rule from the start rather than needing a follow-up fix.
                //
                // What DOES restore these five well is the same idea TabTearOut.cs already uses
                // for moving a tab to a brand new window: reopen it fresh rather than try to
                // resurrect its exact state. BuildRelaunchArgs is that same builder (a shell tab
                // comes back as a fresh shell in the same folder, a document as the same file
                // reopened, Processes as a fresh Processes tab, Event Viewer as a fresh Event
                // Viewer tab, Performance as a fresh Performance tab), marked with a leading \x01
                // so TryRestoreTabs can tell it apart from the classic 11-field shape below without
                // the two ever colliding - Uri.EscapeDataString never emits a raw \x01 byte, so no
                // real Title can produce one by accident.
                if (t.IsTerminal || t.IsEditor || t.IsProcessList || t.IsEventViewer || t.IsPerformanceMonitor
                    || t.IsRegistryEditor || t.IsStorageAnalyzer || t.IsConnections)
                {
                    string? flags = BuildRelaunchArgs(t, out _);   // TabTearOut.cs
                    if (flags != null) lines.Add("\x01" + flags);
                    // An untitled or unsaved document has nothing safe to reopen - BuildRelaunchArgs
                    // returns null for exactly that case, so it is simply dropped, same as a tear-out
                    // of the same tab would refuse rather than lose the edit.
                    continue;
                }

                string terms = string.Join(";", t.Groups.SelectMany(g => g.Terms)
                    .Where(x => !string.IsNullOrWhiteSpace(x.Pattern))
                    .Select(x => $"{(x.Mode == SearchTerm.SearchMode.Content ? 1 : 0)}~{Uri.EscapeDataString(x.Pattern)}"));
                string groupedTerms = string.Join("/", t.Groups.Select(g =>
                    (g.Mode == TermGroup.GroupMode.And ? "1:" : "0:") +
                    string.Join(";", g.Terms.Select(x =>
                        $"{(x.Mode == SearchTerm.SearchMode.Content ? 1 : 0)}~{Uri.EscapeDataString(x.Pattern)}"))));
                string filters = string.Join(";", t.Filters.Select(EncodeSessionFilter));
                // The browse fields are APPENDED, never inserted: the nine original fields keep
                // their indices, so a blob written by an older build still parses. They are what
                // makes a folder tab come back as a folder tab - CaptureTab stores a browsed
                // folder in RootPath as well, but a tab restored from that alone is a search
                // scoped at the folder, which is how a restored tab came back empty.
                lines.Add(string.Join("|",
                    Uri.EscapeDataString(t.Title), Uri.EscapeDataString(t.RootPath),
                    Uri.EscapeDataString(t.IncludePatterns), Uri.EscapeDataString(t.ExcludePatterns),
                    t.CaseSensitive ? "1" : "0", t.SortIndex.ToString(), t.SortAsc ? "1" : "0",
                    terms, filters,
                    Uri.EscapeDataString(t.CurrentFolder), t.IsBrowsing ? "1" : "0", groupedTerms));
            }
            return string.Join("\n", lines);
        }

        private bool TryRestoreTabs()
        {
            if (Services.ThemeManager.GetSetting("RememberTabs") == "0") return false;

            // One-time flush, 2026-08-02. A build from before SaveTabsOnExit stopped writing
            // shell/document/Processes tabs out at all (see the remark there) can leave a row
            // behind that LOOKS restorable field-by-field - a shell tab has set a real,
            // non-empty RootPath since earlier the same day (TerminalTabs.cs, "the tab title is
            // where the shell is"), so the first fix here - drop any row with no folder, no
            // browse flag and no search terms - did not catch it, and the row kept coming back
            // as a control-less, blank-paned tab titled whatever the shell happened to be
            // running. There is no field in the old format that reliably tells a genuine row
            // from a broken one, so guessing harder is not the fix: flush the whole blob exactly
            // once per install and start clean. SessionSchema marks that this has already
            // happened, so it never repeats and never touches tabs saved AFTER this shipped.
            if (Services.ThemeManager.GetSetting("SessionSchema") != "2")
            {
                ForgetSession();
                Services.ThemeManager.SetSetting("SessionSchema", "2");
                return false;
            }

            // A session from before the layout was saved has at most a second pane's tabs, and those panes stood
            // side by side.
            string second = Services.ThemeManager.GetSetting(TabsKey(1)) ?? string.Empty;
            PaneHost.Show(PaneTree<FilePane>.TryParse(Services.ThemeManager.GetSetting(LayoutKey), PaneInSlot)
                ?? PaneTree<FilePane>.TryParse(second.Length > 0 ? "c(0.5:0,0.5:1)" : "0", PaneInSlot)!);

            // The first pane last, so startup finishes on it.
            foreach (var pane in LivePanes().Reverse())
                RestoreTabsInPane(pane, Services.ThemeManager.GetSetting(TabsKey(pane.Slot)));

            // A pane whose tabs could not come back (a document that is gone, a damaged row) gives up its place.
            foreach (var pane in LivePanes().Where(pane => pane.Tabs.Count == 0))
                if (Tiled) PaneHost.Change(tree => tree.Remove(pane), animate: false);
            var first = PaneHost.Tree.Panes[0];
            FocusPaneQuiet(first);
            if (first.Tabs.Count == 0) return false;

            TilesChanged();   // Tiling.cs
            return true;
        }

        /// <summary>
        /// Lists the folders in the restored panes beside the focused one, once the window is up. The focused
        /// pane's own comes with the rest of startup.
        /// </summary>
        private void ListRestoredPanes()
        {
            foreach (var pane in LivePanes())
                if (!ReferenceEquals(pane, Pane) && pane.Active is { IsBrowsing: true, CurrentFolder.Length: > 0 } tab)
                    _ = ListInPane(pane, tab.CurrentFolder);   // Browse.cs
        }

        private void RestoreTabsInPane(FilePane pane, string? raw)
        {
            if (string.IsNullOrEmpty(raw)) return;
            FocusPaneQuiet(pane);
            pane.TabStrip.ItemsSource = pane.Tabs;

            // Each LINE gets its own try/catch (2026-08-03 - a corrupted session restored as an
            // empty folder rather than the previously open tabs). This used to be one catch
            // around the whole loop: one malformed line (a truncated %-escape from a corrupted
            // settings value, say) aborted every tab after it, AND worse, left the line's own
            // half-built SearchTab sitting in _tabs - CreateTab() had already added it before the
            // throw, so a tab with a real Title/RootPath/glyph but everything past the throw
            // still at its constructor default (not browsing, no editor, no terminal - "nothing")
            // could end up as _tabs[0]. ApplyEditorView/ApplyTerminalView/etc. only ever ACT when
            // their own type matches and no-op otherwise, on the assumption exactly one type is
            // ever true - so activating a tab with every type flag false left whatever the
            // PREVIOUS tab's EditorHost/TerminalSlot/ResultsList visibility happened to be
            // (nothing resets it for a type nothing recognizes), while ApplyPaneBars, seeing no
            // type flag set, correctly showed LocationRow - the exact "location row above a
            // blank pane, No item selected" shape that got reported.
            foreach (var line in raw!.Split('\n'))
            {
                FocusPaneQuiet(pane);
                SearchTab? t = null;
                try
                {
                    // A shell, document or Processes tab, saved as BuildRelaunchArgs flags
                    // rather than the classic 11-field shape below (see the remark on
                    // SaveTabsOnExit). ApplyHandoff (TabHandoff.cs) is the exact same "reopen
                    // fresh" parser a cross-window drag-merge uses on the receiving end - a
                    // restore is just a merge into the window that is about to be itself.
                    if (line.Length > 0 && line[0] == '\x01')
                    {
                        ApplyHandoff(line[1..], restoringSession: true);   // TabHandoff.cs
                        continue;
                    }

                    var p = line.Split('|');
                    if (p.Length < 9) continue;

                    t = CreateTab();
                    t.Title           = Uri.UnescapeDataString(p[0]);
                    t.RootPath        = Uri.UnescapeDataString(p[1]);
                    t.IncludePatterns = Uri.UnescapeDataString(p[2]);
                    t.ExcludePatterns = Uri.UnescapeDataString(p[3]);
                    t.CaseSensitive   = p[4] == "1";
                    t.SortIndex       = int.TryParse(p[5], out int si) ? si : 0;
                    t.SortAsc         = p[6] == "1";
                    RestoreWindowSort(t, pane);

                    // Browse state, appended after the nine original fields. A blob from a build
                    // that predates it is nine fields long and simply restores as a search tab,
                    // which is what it was.
                    if (p.Length >= 11)
                    {
                        t.CurrentFolder = Uri.UnescapeDataString(p[9]);
                        t.IsBrowsing    = p[10] == "1";
                    }

                    // The appended field preserves groups. Older rows retain their original
                    // single ANY group, and older readers can still read the flat term field.
                    t.Groups.Clear();
                    foreach (string groupText in p.Length >= 12 ? p[11].Split('/') : new[] { "0:" + p[7] })
                    {
                        if (groupText.Length < 2 || groupText[1] != ':'
                            || (groupText[0] != '0' && groupText[0] != '1'))
                            throw new FormatException("Invalid saved search group.");
                        var group = new TermGroup
                        {
                            Mode = groupText[0] == '1' ? TermGroup.GroupMode.And : TermGroup.GroupMode.Or
                        };
                        foreach (string termText in groupText.Substring(2).Split(';'))
                        {
                            int separator = termText.IndexOf('~');
                            if (separator < 0) continue;
                            group.Terms.Add(new SearchTerm
                            {
                                Mode = termText.Substring(0, separator) == "1" ? SearchTerm.SearchMode.Content : SearchTerm.SearchMode.FileName,
                                Pattern = Uri.UnescapeDataString(termText.Substring(separator + 1)),
                            });
                        }
                        if (group.Terms.Count == 0) group.Terms.Add(new SearchTerm());
                        t.Groups.Add(group);
                    }

                    foreach (var fs in p[8].Split(';'))
                    {
                        var f = DecodeSessionFilter(fs);
                        if (f != null) t.Filters.Add(f);
                    }

                    // Set once the terms and filters are back, so the tab strip redraws a restored
                    // search with its search icon. TabFolderIconConverter reruns on HasSearch; it
                    // never sees the terms change.
                    t.HasSearch = !t.IsBrowsing
                        && (t.Groups.Any(group => group.Terms.Any(x => !string.IsNullOrWhiteSpace(x.Pattern))) || t.Filters.Count > 0);
                }
                catch
                {
                    // This one line is corrupt - drop it, and drop the half-built tab it may
                    // already have registered, rather than lose every tab after it (or worse,
                    // leave a "nothing" tab behind for ActivateTab to land on).
                    if (t != null) pane.Tabs.Remove(t);
                }
            }

            FocusPaneQuiet(pane);
            if (pane.Tabs.Count > 0) ActivateTab(pane.Tabs[0]);
        }
    }
}
