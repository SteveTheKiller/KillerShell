using KillerShell.Controls;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KillerShell.Editing;
using KillerShell.Models;

// The document bar: the strip across the top of an editor tab, and the gear behind it.
// Partial of MainWindow.
//
// It REPLACES the folder location row rather than sitting under it. Back, forward, up, the
// address box, the sort menu and the view toggles are all about a listing; over an open file
// they are chrome you have to read past to reach the two things you wanted (PaneBars.cs makes
// the swap).
//
// The split is verbs on the bar, preferences behind the gear. Save, undo, redo, find, go to line
// and wrap are things you DO to the document and belong under the pointer; line numbers, indent
// and font size are things you decide once and then stop thinking about, and a bar wide enough
// to hold both is a bar that starts shedding buttons on a split window.
//
// Every setting behind the gear is app-wide and applies to every open document at once
// (Editing/EditorOptions.cs) - they describe how the user reads code, not what one file is.
//
// One bar per PANE rather than per tab, like the location row it stands in for: the bar belongs
// to the pane and shows whatever document that pane is currently displaying.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        // ═══════════════════════════════════════════════════════════
        //  PAINT
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Repaint the bar for <paramref name="t"/>, in whichever pane is showing it.
        /// </summary>
        /// <remarks>
        /// The pane is looked up from the CONTROL rather than assumed to be the focused one: the
        /// dirty flag flips on a keystroke, and with two panes open the pane being typed in is
        /// not always the pane that has focus by the time the event lands.
        /// </remarks>
        private void SyncEditorBar(SearchTab t)
        {
            if (t.Editor == null) return;

            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorSlot.Content, t.Editor));
            if (pane == null) return;

            var editor = t.Editor;
            // An untitled document has no path to show yet, and an empty strip where the path
            // goes reads as a bug. It fills in for real the moment the first save picks a name.
            pane.EditorPathText.Text     = editor.IsUntitled ? Loc("Str_Ed_Untitled") : editor.FilePath;

            // Click-to-edit works for an UNTITLED document too now - typing a path is the
            // save-as (EdPath_Click) - so the cursor and tooltip invite the click either way.
            bool demoDocument = DemoMode && Services.DemoTextStore.Contains(editor.FilePath);
            pane.EditorPathText.Cursor  = demoDocument ? Cursors.Arrow : Cursors.IBeam;
            pane.EditorPathText.ToolTip = demoDocument ? editor.FilePath : Loc("Str_TT_EdPath");

            pane.EditorEncodingBtn.Content = editor.EncodingLabel;
            pane.EditorEolText.Text        = editor.NewLineLabel;
            pane.EditorEolText.Visibility  = editor.NewLineLabel.Length == 0 ? Visibility.Collapsed : Visibility.Visible;

            // Tag="on" is what SurfaceButton's trigger reads to light a button in the accent -
            // the same signal the tab title's dot carries, so the two never disagree.
            pane.EditorSaveBtn.Tag = editor.Dirty ? "on" : null;
            pane.EditorWrapBtn.Tag = EditorOptions.WordWrap ? "on" : null;

            // Dim rather than hidden: a grayed Undo says "nothing to undo yet", where a button
            // that comes and goes makes the two beside it move under the pointer.
            pane.EditorUndoBtn.IsEnabled = editor.CanUndo;
            pane.EditorRedoBtn.IsEnabled = editor.CanRedo;
        }

        /// <summary>
        /// Push the settings onto every open document and repaint both panes' bars.
        /// </summary>
        /// <remarks>
        /// Applied to the tabs that are already open rather than only to the next one, the same
        /// way the font slots behave (Fonts.cs). A preference that only takes effect in a tab you
        /// have not opened yet reads as broken.
        /// </remarks>
        private void ApplyEditorOptions()
        {
            EditorOptions.Save();

            foreach (var p in AllPanes)
                foreach (var tab in p.Tabs)
                    if (tab.Editor != null) EditorOptions.Apply(tab.Editor);

            foreach (var p in LivePanes())
                if (p.Active?.Editor != null) SyncEditorBar(p.Active);
        }

        // ═══════════════════════════════════════════════════════════
        //  THE VERBS
        // ═══════════════════════════════════════════════════════════
        /// <summary>The document the bar is acting on, or null on any other kind of tab.</summary>
        private Editing.EditorControl? BarEditor => _active.Editor;

        internal void EditorSave_Click(object sender, RoutedEventArgs e) => SaveActiveEditor();

        internal void EditorUndo_Click(object sender, RoutedEventArgs e)
        {
            var ed = BarEditor;
            if (ed == null || !ed.CanUndo) return;
            ed.Undo();
            ed.TextArea.Focus();          // the caret belongs back in the text, not on the button
            SyncEditorBar(_active);
        }

        internal void EditorRedo_Click(object sender, RoutedEventArgs e)
        {
            var ed = BarEditor;
            if (ed == null || !ed.CanRedo) return;
            ed.Redo();
            ed.TextArea.Focus();
            SyncEditorBar(_active);
        }

        /// <summary>Open AvalonEdit's own find bar - the same one Ctrl+F opens in the document.</summary>
        internal void EditorFind_Click(object sender, RoutedEventArgs e)
        {
            var ed = BarEditor;
            if (ed == null) return;
            ed.TextArea.Focus();
            ed.Find.Open();
        }

        /// <summary>Go to line: a popup with one box, opened from the bar or from Ctrl+G.</summary>
        internal void EditorGoto_Click(object sender, RoutedEventArgs e)
        {
            var ed = BarEditor;
            if (ed == null) return;

            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorSlot.Content, ed));
            if (pane == null) return;
            PutSearchAway();   // SearchPanel.cs

            // Seeded with the line the caret is already on and selected, so the common case is
            // type-a-number-and-Enter with nothing to clear first.
            pane.EditorGotoBox.Text = ed.TextArea.Caret.Line.ToString(CultureInfo.InvariantCulture);
            pane.EditorGotoPopup.IsOpen = true;
            if (pane.EditorGotoPopup.Child is UIElement gotoChild) Anim.FadeIn(gotoChild);
            pane.EditorGotoBox.SelectAll();
            pane.EditorGotoBox.Focus();
        }

        internal void EditorGotoBox_KeyDown(object sender, System.Windows.Input.KeyEventArgs e)
        {
            if (sender is not TextBox box) return;

            if (e.Key == System.Windows.Input.Key.Escape)
            {
                ClosePopupOf(box);
                BarEditor?.TextArea.Focus();
                e.Handled = true;
                return;
            }
            if (e.Key != System.Windows.Input.Key.Enter) return;

            e.Handled = true;
            var ed = BarEditor;
            if (ed == null) return;

            if (int.TryParse(box.Text.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int line))
            {
                // Clamped rather than refused. "999999" means the end of the file, which is what
                // the person typing it wanted, and an error message for it would be pedantry.
                line = Math.Max(1, Math.Min(ed.Document.LineCount, line));
                ed.ScrollToLine(line);
                ed.TextArea.Caret.Line   = line;
                ed.TextArea.Caret.Column = 1;
            }

            ClosePopupOf(box);
            ed.TextArea.Focus();
        }

        // The box lives inside the popup, so the popup is its ancestor rather than a field this
        // method could name - and there is one per pane.
        private static void ClosePopupOf(DependencyObject child)
        {
            var d = child;
            while (d != null)
            {
                if (d is System.Windows.Controls.Primitives.Popup p) { p.IsOpen = false; return; }
                d = System.Windows.Media.VisualTreeHelper.GetParent(d) ?? LogicalTreeHelper.GetParent(d);
            }
        }

        /// <summary>Word wrap. Persisted and pushed onto every open document.</summary>
        internal void EditorWrap_Click(object sender, RoutedEventArgs e)
        {
            if (BarEditor == null) return;

            EditorOptions.WordWrap = !EditorOptions.WordWrap;
            ApplyEditorOptions();
            SetTabStatusKey(_active, EditorOptions.WordWrap ? "Str_Ed_WrapOn" : "Str_Ed_WrapOff");
        }

        // ═══════════════════════════════════════════════════════════
        //  PATH: click to rename/move (mirrors TerminalBar.cs TermCwd_Click)
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Click the document's path to edit it in place - type a path and press Enter to rename
        /// and/or move the file on disk, or name another file that exists to open it. Only wired up once there IS a real file: an untitled
        /// document has never been saved, so there is nothing yet to rename (SyncEditorBar gates
        /// the cursor/tooltip on the same check, this is the belt-and-braces guard against a
        /// stray click landing between the two).
        /// </summary>
        internal void EdPath_Click(object sender, MouseButtonEventArgs e)
        {
            var t = _active;
            if (t.Editor == null) return;
            if (DemoMode && Services.DemoTextStore.Contains(t.Editor.FilePath)) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorSlot.Content, t.Editor));
            if (pane == null) return;

            // An UNTITLED document is editable here too now (2026-08-09): typing a path IS the
            // save-as, so the box prefills with the tab's folder and a placeholder name to
            // overtype instead of refusing the click.
            pane.EditorPathBox.Text = t.Editor.IsUntitled
                ? Path.Combine(string.IsNullOrEmpty(t.CurrentFolder) ? HomeFolder : t.CurrentFolder, "untitled.txt")
                : t.Editor.FilePath;
            pane.EditorPathText.Visibility = Visibility.Collapsed;
            pane.EditorPathBox.Visibility = Visibility.Visible;
            pane.EditorPathBox.Focus();
            pane.EditorPathBox.SelectAll();
        }

        private static void EndEditEdPath(FilePane pane)
        {
            pane.EditorPathBox.Visibility = Visibility.Collapsed;
            pane.EditorPathText.Visibility = Visibility.Visible;
        }

        /// <summary>Enter commits (renames/moves the file), Escape cancels back to the readout.</summary>
        internal void EditorPathBox_KeyDown(object sender, KeyEventArgs e)
        {
            if (sender is not TextBox box) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorPathBox, box));
            if (pane == null) return;

            if (e.Key == Key.Escape)
            {
                EndEditEdPath(pane);
                e.Handled = true;
                return;
            }
            if (e.Key != Key.Enter) return;
            e.Handled = true;

            var t = pane.Active;
            if (t == null) { EndEditEdPath(pane); return; }
            var editor = t.Editor;
            if (editor == null) { EndEditEdPath(pane); return; }
            if (DemoMode && Services.DemoTextStore.Contains(editor.FilePath))
            { EndEditEdPath(pane); return; }

            // EditorPathEntry decides what the typed path means: another file that exists opens,
            // a bare name resolves beside the document, and a name nothing has yet renames it.
            string folder = editor.IsUntitled
                ? (string.IsNullOrEmpty(t.CurrentFolder) ? HomeFolder : t.CurrentFolder)
                : Path.GetDirectoryName(editor.FilePath) ?? string.Empty;
            var entry = Services.EditorPathEntry.Resolve(box.Text, editor.FilePath, folder,
                                                         File.Exists, Directory.Exists);
            string newPath = entry.Path;
            switch (entry.Action)
            {
                case Services.EditorPathAction.Unchanged:
                    EndEditEdPath(pane);
                    return;
                case Services.EditorPathAction.Open:
                    EndEditEdPath(pane);
                    OpenInPlaceOf(pane, t, newPath);
                    return;
                case Services.EditorPathAction.NotFound:
                    // Stays in edit mode rather than reverting - same convention as the shell's cwd
                    // box (TerminalBar.cs): a typo is worth the chance to fix, not a round trip back
                    // through click-to-edit.
                    SetTabStatusKey(t, "Str_Status_EdPathNotFound", newPath);
                    return;
                case Services.EditorPathAction.Exists:
                    SetTabStatusKey(t, "Str_Status_RenameFailed", LocReason("already exists"));
                    return;
            }

            if (editor.IsUntitled)
            {
                // Committing a path on an UNTITLED document IS the save-as: adopt the name,
                // then write the buffer there. On a failed write it stays in edit mode with the
                // path already adopted, so a re-Enter simply retries.
                editor.AdoptPath(newPath, editor.CurrentEncoding);
                if (!editor.SaveFile(out string saveError, out _))
                {
                    SetTabStatusKey(t, "Str_Status_RenameFailed", saveError);
                    return;
                }
            }
            else
            {
                try { File.Move(editor.FilePath, newPath); }
                catch (Exception ex)
                {
                    // File.Move throws before touching the source when the destination side of
                    // the move fails, so the original is untouched here and the tab is still
                    // correctly pointing at it - nothing below this runs.
                    SetTabStatusKey(t, "Str_Status_RenameFailed", ex.Message);
                    return;
                }

                // Same encoding, kept - a rename is not a re-save, so AdoptPath's re-highlight
                // from the (possibly new) extension is the only thing that should change here.
                editor.AdoptPath(newPath, editor.CurrentEncoding);
            }

            // Same follow-up SaveActiveEditor makes after a first Save As: the folder backing
            // this tab has moved, so the address row and nav buttons have to move with it.
            t.CurrentFolder = Path.GetDirectoryName(newPath) ?? string.Empty;
            t.RootPath       = t.CurrentFolder;

            SetEditorTitle(t);     // EditorTabs.cs - the tab's file name follows the new path
            SyncEditorBar(t);      // the bar's own readout follows too
            EndEditEdPath(pane);
        }

        /// <summary>
        /// Open a file named in the path box. A blank untitled tab (EditorPathEntry.ReusesTab)
        /// hands its place in the strip to the file and closes, so the file reads as opening in
        /// that tab; any other document keeps its tab and the file opens in a new one. A file
        /// already open somewhere is switched to, and the blank tab is left alone then.
        /// </summary>
        private void OpenInPlaceOf(FilePane pane, SearchTab t, string path)
        {
            var editor = t.Editor!;
            bool reuse = Services.EditorPathEntry.ReusesTab(editor.IsUntitled, editor.Dirty, editor.Document.TextLength);
            var before = new System.Collections.Generic.HashSet<SearchTab>(pane.Tabs);

            OpenForEditing(path);        // EditorTabs.cs - goes to the copy already open

            var opened = _active;
            if (!reuse || opened == null || opened.Editor == null || before.Contains(opened)
                || !pane.Tabs.Contains(opened) || !pane.Tabs.Contains(t))
                return;

            // A Ctrl+F7 tab's elevated save belongs to the tab, and the file now lives in it.
            opened.Editor.ElevatedSaveOnFail |= editor.ElevatedSaveOnFail;
            pane.Tabs.Move(pane.Tabs.IndexOf(opened), pane.Tabs.IndexOf(t));
            CloseTab(t);                 // Tabs.cs - blank, so nothing asks first
        }

        /// <summary>Clicking away without pressing Enter cancels rather than commits.</summary>
        internal void EditorPathBox_LostFocus(object sender, RoutedEventArgs e)
        {
            if (sender is not TextBox box) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorPathBox, box));
            if (pane != null) EndEditEdPath(pane);
        }

        // ═══════════════════════════════════════════════════════════
        //  THE GEAR
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// The gear's tile card, under the gear button (also opened from the document's own right-click
        /// card, so it always anchors to the bar's button rather than the sender). Built fresh on each
        /// opening, so every tile shows the current settings.
        /// </summary>
        /// <remarks>
        /// The four options are on/off tiles that flip in place and keep the card open, so several can
        /// be set in one visit. Indent is a flyout tile whose rows check the current width. Fonts hands
        /// off to the Fonts dialog, which owns every font slot (Fonts.cs), so it closes the card.
        /// </remarks>
        internal void EditorGear_Click(object sender, RoutedEventArgs e)
        {
            if (BarEditor == null) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorSlot.Content, BarEditor));
            if (pane == null) return;

            OpenUnder(EditorGearCard(), pane.EditorGearBtn);   // Export.cs
        }

        internal ContextMenu EditorGearCard()
        {
            var card = Controls.CardMenus.TileCard();
            card.Tag = "editorgear";
            Controls.CardMenus.WatchKeyboardStart(card);

            KillerFamily.Controls.CardTile Toggle(string id, int glyph, string captionKey, bool on, Action flip)
                => Controls.CardMenus.Tile(id, glyph, captionKey, null, null, () => { flip(); ApplyEditorOptions(); }, on: on)
                   with { KeepsOpen = true };

            // The header word is set in capitals for the old menu's section label; a tile caption reads in
            // sentence case, so it is lowered in the app language's own casing rules.
            var culture = Services.LocaleManager.CultureFor(Services.LocaleManager.Current);
            string indentWord = Loc("Str_Ed_OptIndent");
            if (indentWord == indentWord.ToUpper(culture))
                indentWord = culture.TextInfo.ToTitleCase(indentWord.ToLower(culture));

            var widths = new System.Collections.Generic.List<object>();
            foreach (int size in new[] { 2, 4, 8 })
            {
                int width = size;
                var row = Controls.CardMenus.FlyoutRow(indentWord + " " + width.ToString(culture), null, null, (_, _) =>
                {
                    card.IsOpen = false;
                    EditorOptions.IndentSize = EditorOptions.ClampIndent(width);
                    ApplyEditorOptions();
                }, "indent" + width);
                row.IsChecked = EditorOptions.IndentSize == width;
                widths.Add(row);
            }

            card.Items.Add(Controls.CardMenus.Tiles(card, new[]
            {
                Toggle("linenumbers", 0xE8FD, "Str_Ed_OptLineNumbers", EditorOptions.LineNumbers,
                    () => EditorOptions.LineNumbers = !EditorOptions.LineNumbers) with { Drawing = KillerFamily.Controls.IconDrawing.LineNumbers },
                Toggle("currentline", 0xE7E6, "Str_Ed_OptCurrentLine", EditorOptions.CurrentLine,
                    () => EditorOptions.CurrentLine = !EditorOptions.CurrentLine),
                Toggle("whitespace", 0xE890, "Str_Ed_OptWhitespace", EditorOptions.Whitespace,
                    () => EditorOptions.Whitespace = !EditorOptions.Whitespace) with { Icon = "paragraph-mark" },
                Toggle("spaces", 0xE765, "Str_Ed_OptSpaces", EditorOptions.SpacesForTabs,
                    () => EditorOptions.SpacesForTabs = !EditorOptions.SpacesForTabs) with { Icon = "indent" },
                Controls.CardMenus.Flyout("indent", ((char)0xE8E4).ToString(), indentWord,
                    indentWord + " " + EditorOptions.IndentSize.ToString(culture), widths) with { Icon = "indent" },
                Controls.CardMenus.Tile("fonts", 0xE8D2, "Str_Ed_OptFonts", null, null,
                    () => FontsRow_Click(this, new RoutedEventArgs())),     // Fonts.cs
            }));
            return card;
        }

        // ═══════════════════════════════════════════════════════════
        //  THE ENCODING PICKER
        // ═══════════════════════════════════════════════════════════
        // The five choices: the tile id, the EncodingLabel it reads as (also the short text under the glyph),
        // the full name for the tooltip, and the glyph. ANSI is the locale's code page, so it gets the globe.
        private static readonly (string Key, string Label, string Header, int Glyph)[] EncodingChoices =
        {
            ("utf8",    "UTF-8",     "Str_Ed_EncUtf8",    0xE8C1),
            ("utf8bom", "UTF-8 BOM", "Str_Ed_EncUtf8Bom", 0xE8C1),
            ("utf16le", "UTF-16 LE", "Str_Ed_EncUtf16Le", 0xE8C1),
            ("utf16be", "UTF-16 BE", "Str_Ed_EncUtf16Be", 0xE8C1),
            ("ansi",    "ANSI",      "Str_Ed_EncAnsi",    0xE909),
        };

        /// <summary>
        /// Opens the encoding readout's tile card under the button: one tile per encoding, the document's own
        /// filled. Picking one sets it and closes the card.
        /// </summary>
        internal void EditorEncoding_Click(object sender, RoutedEventArgs e)
        {
            var ed = BarEditor;
            if (ed == null) return;
            var pane = LivePanes().FirstOrDefault(p => ReferenceEquals(p.EditorSlot.Content, ed));
            if (pane == null) return;

            var card = Controls.CardMenus.TileCard();
            card.Tag = "editorencoding";
            Controls.CardMenus.WatchKeyboardStart(card);
            card.Items.Add(Controls.CardMenus.Tiles(card, EncodingChoices.Select(choice =>
            {
                string key = choice.Key;
                return new KillerFamily.Controls.CardTile(((char)choice.Glyph).ToString(), Loc(choice.Header), null,
                    () => SetEditorEncoding(key))
                { Id = key, Shown = choice.Label, Checked = ed.EncodingLabel == choice.Label };
            }).ToArray()));
            OpenUnder(card, pane.EditorEncodingBtn);   // Export.cs
        }

        /// <summary>
        /// An encoding was picked. Changes what the NEXT save writes
        /// (EditorControl.SetEncoding) - a single "change encoding" action rather than VS Code's
        /// separate reopen/save-with-encoding pair, which is more subsystem than a first pass
        /// needs. The five keys mirror the standard set VS Code itself defaults to.
        /// </summary>
        private void SetEditorEncoding(string key)
        {
            var ed = BarEditor;
            if (ed == null) return;

            Encoding? encoding = key switch
            {
                "utf8"     => new UTF8Encoding(false),
                "utf8bom"  => new UTF8Encoding(true),
                "utf16le"  => new UnicodeEncoding(false, true),
                "utf16be"  => new UnicodeEncoding(true, true),
                "ansi"     => Editing.EditorControl.Ansi,   // the locale's page, even with UTF-8 as the system's
                _          => null,
            };
            if (encoding == null) return;

            ed.SetEncoding(encoding);
            SyncEditorBar(_active);
        }
    }
}
