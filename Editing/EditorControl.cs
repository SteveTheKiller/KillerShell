using System;
using System.IO;
using System.Text;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Highlighting;

// The control behind an editor tab: vendored AvalonEdit, dressed in the app theme.
//
// A subclass rather than a UserControl wrapping one. Everything this adds is about the FILE -
// which one, in what encoding, and whether it still matches disk - and none of it needs a
// visual layer of its own; a wrapper would only give focus and theming one more element to
// travel through.
//
// The encoding handling is the part worth reading twice. AvalonEdit's own Load/Save pair hands
// back Encoding.UTF8 for a file that has NO byte order mark, and that instance writes one - so
// a plain .txt or .bat would silently grow three bytes at the front the first time it was saved
// here. A BOM is a decision about somebody else's file: preserved when it is there, never added
// when it is not.
using KillerShell.Shell;

namespace KillerShell.Editing
{
    internal sealed partial class EditorControl : TextEditor
    {
        /// <summary>
        /// The file this tab is editing, or empty on a document that has never been saved.
        /// </summary>
        /// <remarks>
        /// Empty is the ONLY thing that makes a document untitled, and it settles on a real path
        /// the first time it is saved (MainWindow.PromptSaveAs). Every other way in - a result
        /// row, the profile, a command-line path - arrives with the path already known.
        /// </remarks>
        internal string FilePath { get; private set; }

        /// <summary>True on a blank document that has not been given a path yet.</summary>
        internal bool IsUntitled => FilePath.Length == 0;

        /// <summary>
        /// True only for a document opened via Ctrl+F7 (MainWindow.NewDocumentAdmin,
        /// EditorTabs.cs). When a save on THIS tab fails with access denied, SaveActiveEditor
        /// offers an elevated retry (Elevation.cs RetrySaveElevated) instead of just reporting
        /// the failure. A document opened via plain F7 or by opening an existing file leaves
        /// this false, so a permissions error there still fails normally rather than silently
        /// attempting elevation.
        /// </summary>
        internal bool ElevatedSaveOnFail { get; set; }

        /// <summary>This editor's find bar, installed once in the constructor.</summary>
        internal ICSharpCode.AvalonEdit.Search.SearchPanel Find { get; }

        /// <summary>
        /// Raised when Ctrl+wheel changed the size, so the window can push the new one onto
        /// every other open document and repaint the gear's readout.
        /// </summary>
        internal event Action? ZoomChanged;

        /// <summary>Encoding as it was found on disk, written back unchanged on save.</summary>
        private Encoding _encoding = new UTF8Encoding(false);
        private Encoding _savedEncoding = new UTF8Encoding(false);
        private string? _savedTextOverride;
        private byte[]? _incompleteUtf8Bytes;
        private string? _incompleteUtf8Text;

        /// <summary>
        /// SHA-256 of the bytes this document last read from or wrote to disk, or null when there
        /// is nothing to compare against (untitled, demo, or a Save As the user already confirmed).
        /// A save refuses to replace a file that no longer hashes to this (SafeFileWrite).
        /// </summary>
        internal string? DiskHash { get; private set; }

        static EditorControl()
        {
            IsModifiedProperty.OverrideMetadata(typeof(EditorControl),
                new FrameworkPropertyMetadata(false, (d, _) => ((EditorControl)d).ReportDirty()));
        }

        /// <summary>
        /// This document's encoding, for a caller that has to hand it back through AdoptPath -
        /// a rename/move (EditorBar.cs EditorPathBox_KeyDown) keeps the file's existing encoding
        /// rather than resetting it, the same way Save As's own AdoptPath call does not change it.
        /// </summary>
        internal Encoding CurrentEncoding => _encoding;

        /// <summary>
        /// What the bar shows for the encoding: "UTF-8", "UTF-8 BOM", "UTF-16 LE", "ANSI".
        /// </summary>
        /// <remarks>
        /// Worth a readout rather than being left implicit. PowerShell 5.1 reads a BOM-less file
        /// as the system ANSI codepage, so on a script the difference between the first two is
        /// the difference between a prompt full of box drawing and a prompt full of mojibake -
        /// and it is invisible in the text itself.
        /// </remarks>
        internal string EncodingLabel { get; private set; } = "UTF-8";

        /// <summary>What the bar shows for the line ending: "CRLF", "LF", "CR", or empty (hidden) before the first one.</summary>
        internal string NewLineLabel { get; private set; } = string.Empty;

        /// <summary>Raised when typing changes the line ending readout, so the bar can follow.</summary>
        internal event Action? NewLineChanged;

        /// <summary>Raised when the unsaved-changes state flips, so the tab title can follow.</summary>
        internal event Action? DirtyChanged;

        private bool _wasDirty;

        internal int DensityLevel { get; private set; } = 1;

        internal void SetDensity(int level)
        {
            DensityLevel = Math.Max(0, Math.Min(4, level));
            double scale = new double[] { 1.1, 1, 0.95, 0.9, 0.85 }[DensityLevel];
            FontSize = Math.Max(EditorOptions.FontMin, EditorOptions.FontSize * scale);
            double inset = new double[] { 8, 4, 3, 2, 1 }[DensityLevel];
            // Left only: the text runs to the pane's right edge.
            Padding = new Thickness(inset, 0, 0, 0);
        }

        internal EditorControl(string path)
        {
            FilePath = path;
            // Source and text files keep the layout they were written in when the interface reads
            // right to left (LayoutDirection.cs).
            FlowDirection = FlowDirection.LeftToRight;
            _lineWash = new CurrentLineWash(this);
            TextArea.TextView.BackgroundRenderers.Add(_lineWash);

            // Keep the first glyph off the pane edge. This is intentionally tighter than the
            // padding on form fields; the editor should still read as a working surface.
            Padding = new Thickness(4, 0, 0, 0);
            Options.AllowScrollBelowDocument = true;

            // Font, wrap, line numbers, indent and whitespace all come from one place, so the
            // gear, the Fonts dialog, the bar and a newly opened tab can never be showing four
            // different answers.
            EditorOptions.Apply(this);

            // Off deliberately. A script full of URLs would come back underlined in the link
            // color, which fights whatever the syntax theme is doing two characters away - and
            // a stray Ctrl+click in a file you are editing should not open a browser.
            Options.EnableHyperlinks      = false;
            Options.EnableEmailHyperlinks = false;

            // AvalonEdit's own find bar on Ctrl+F. The window's Ctrl+F opens the results
            // filter, which means nothing over a document, so the key handler hands the chord
            // over whenever the editor has focus (EditorTabs.cs).
            //
            // The panel is KEPT rather than installed and forgotten: Install attaches a fresh
            // one every call, so the bar's find button asking for a second would wire a second
            // set of handlers onto the same text area.
            Find = ICSharpCode.AvalonEdit.Search.SearchPanel.Install(this);

            // Assigned only when there IS one: the property is declared non-nullable and its
            // default already is null, so pushing a missing definition through it would be a
            // warning that buys nothing.
            var highlighting = ForExtension(path);
            if (highlighting != null) SyntaxHighlighting = highlighting;

            ApplyTheme();
            BuildMenu();          // EditorMenu.cs - right-click had nothing at all before this
            TextChanged += (_, _) => ReportDirty();
            // The line ending readout follows the text as it is typed, not only as it was opened: a new document
            // gets its first line ending the moment Enter is pressed.
            TextChanged += (_, _) =>
            {
                string label = DescribeNewLine(Text);
                if (label == NewLineLabel) return;
                NewLineLabel = label;
                NewLineChanged?.Invoke();
            };

            // No extension to go by (untitled, or a file like "hosts"): the colors follow what the
            // text looks like, re-guessed after each pause in typing or pasting (LanguageSniffer).
            _sniff = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(350) };
            _sniff.Tick += (_, _) => { _sniff.Stop(); SniffLanguage(); };
            TextChanged += (_, _) => { if (SniffsLanguage) { _sniff.Stop(); _sniff.Start(); } };
        }

        private readonly System.Windows.Threading.DispatcherTimer _sniff;

        private bool SniffsLanguage => Path.GetExtension(FilePath).Length == 0;

        /// <summary>Color an extensionless document by its content. Plain text when unsure.</summary>
        internal void SniffLanguage()
        {
            if (!SniffsLanguage) return;
            // Detect reads only the start, so a large document is not copied whole.
            string? ext = LanguageSniffer.Detect(Document.TextLength > LanguageSniffer.SampleLength
                ? Document.GetText(0, LanguageSniffer.SampleLength) : Text);
            var definition = ext != null ? ForExtension("document" + ext) : null;
            if (ReferenceEquals(definition, SyntaxHighlighting)) return;
            SyntaxHighlighting = definition!;
            ApplyTheme();
        }

        // ═══════════════════════════════════════════════════════════
        //  DISK
        // ═══════════════════════════════════════════════════════════
        /// <summary>Read the file in. Never throws; the caller reports what went wrong.</summary>
        internal bool LoadFile(out string error)
        {
            try
            {
                byte[] bytes = ReadShared(FilePath, out bool activeWriter);
                bool incomplete = activeWriter && TryDecodeGrowingUtf8(bytes, out _, out _);
                Encoding encoding;
                string text;
                string badLabel = string.Empty;
                bool decoded = incomplete
                    ? TryDecodeGrowingUtf8(bytes, out encoding, out text)
                    : TryDecode(bytes, out encoding, out text, out badLabel);
                if (!decoded)
                {
                    // Refused rather than opened with replacement characters: an unchanged save
                    // would then write different bytes over the file. No tab is created.
                    error = string.Format(MainWindow.LocStatic("Str_Ed_BadEncoding"), badLabel);
                    return false;
                }
                _encoding = encoding;
                _savedEncoding = encoding;
                _savedTextOverride = null;
                _incompleteUtf8Bytes = incomplete ? bytes : null;
                _incompleteUtf8Text = incomplete ? text : null;
                DiskHash = Services.VerifiedFile.Sha256(bytes);
                Text = text;

                EncodingLabel = Describe(_encoding);
                NewLineLabel  = DescribeNewLine(Text);

                // Opening a file is not an edit. Without this the first Ctrl+Z would undo the
                // load itself and leave an empty document over a file with contents in it.
                Document.UndoStack.ClearAll();
                IsModified  = false;
                _wasDirty   = false;
                CaretOffset = 0;

                error = string.Empty;
                return true;
            }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        /// <summary>Fill the document from a string rather than from disk, for --demo.</summary>
        /// <remarks>
        /// The real loader reads bytes and sniffs the encoding off them, and a fabricated path
        /// has no bytes to sniff. Highlighting is already chosen in the constructor from the
        /// extension, so a demo document lights up exactly as the real one would. Never marked
        /// dirty: a screenshot should not catch the unsaved dot on a file nobody edited.
        /// </remarks>
        internal void LoadDemo(string text)
        {
            _incompleteUtf8Bytes = null;
            _incompleteUtf8Text = null;
            _encoding     = new UTF8Encoding(false);
            _savedEncoding = _encoding;
            _savedTextOverride = null;
            DiskHash      = null;
            Text          = text;
            EncodingLabel = Describe(_encoding);
            NewLineLabel  = DescribeNewLine(Text);
            Document.UndoStack.ClearAll();   // as in LoadFile - Ctrl+Z must not blank the document
            IsModified    = false;
            _wasDirty     = false;
            CaretOffset   = 0;
        }

        /// <summary>Start an empty, never-saved document. Nothing to read and nothing to sniff.</summary>
        /// <remarks>
        /// Kept apart from LoadFile rather than folded into it as an "empty path" case: LoadFile
        /// reports failure through an out parameter that every caller has to handle, and there
        /// is no way for this to fail.
        /// </remarks>
        internal void LoadEmpty()
        {
            _incompleteUtf8Bytes = null;
            _incompleteUtf8Text = null;
            _encoding     = new UTF8Encoding(false);
            _savedEncoding = _encoding;
            _savedTextOverride = null;
            DiskHash      = null;
            EncodingLabel = Describe(_encoding);
            NewLineLabel  = DescribeNewLine(Text);
            Document.UndoStack.ClearAll();
            IsModified    = false;
            _wasDirty     = false;
        }

        /// <summary>
        /// Stop comparing against the last known disk content. For a Save As the user confirmed
        /// in the file dialog, which already asked about replacing whatever is at that path.
        /// </summary>
        internal void ForgetDiskBaseline() => DiskHash = null;

        /// <summary>
        /// Give an untitled document the path it was just saved to, and the encoding to write
        /// it in. Called from the Save As prompt (MainWindow.PromptSaveAs).
        /// </summary>
        /// <remarks>
        /// Re-runs the highlighting lookup, because the extension is only known now: a blank
        /// buffer saved as .ps1 has to come back colored, or the one thing that says the app has
        /// an editor in it rather than a text box would only ever work on a file opened from a
        /// row. ApplyTheme rather than a bare assignment - the shipped .xshd colors are written
        /// for a white editor and have to be lifted onto this pane (EditorHighlighting).
        /// </remarks>
        internal void AdoptPath(string path, Encoding encoding)
        {
            FilePath      = path;
            _encoding     = encoding;
            EncodingLabel = Describe(encoding);

            // The new extension decides the colors, plain text when it has none of its own, so
            // colors guessed while untitled do not stay on a .txt file. Still no extension:
            // guess again from the text.
            if (SniffsLanguage) SniffLanguage();
            else SyntaxHighlighting = ForExtension(path)!;
            ApplyTheme();
        }

        /// <summary>
        /// Change this document's ACTIVE encoding - what the next save writes - without touching
        /// the text already loaded into it. Wired to the encoding readout's new picker
        /// (EditorBar.cs SetEditorEncoding).
        /// </summary>
        /// <remarks>
        /// Single-mode by design: this is "reopen" and "save as" folded into one, the simpler
        /// half of what VS Code offers as two separate menus. The in-memory text is not
        /// re-decoded from disk, so switching away from a lossy detection (ANSI on bytes that
        /// were not really UTF-8) does not un-corrupt anything already read wrong - it only
        /// changes what gets written from here on. A pick with the same code page and BOM
        /// leaves Dirty untouched, the same way
        /// every other bar toggle only marks dirty on a real change.
        /// </remarks>
        internal void SetEncoding(Encoding encoding)
        {
            string label = Describe(encoding);
            if (SameEncoding(encoding, _encoding)) return;

            _encoding     = encoding;
            EncodingLabel = label;

            // An unsaved encoding change is a real pending change - the next save writes
            // different bytes than the ones on disk even if not one character of text moved.
            ReportDirty();
        }

        /// <summary>Write the file back in the encoding it was read in.</summary>
        /// <param name="accessDenied">
        /// True when the write failed specifically because access was denied - the one case
        /// SaveActiveEditor (EditorTabs.cs) offers an elevated retry for, gated on
        /// <see cref="ElevatedSaveOnFail"/>. Any other failure (disk full, path gone, file
        /// locked by another process) reports normally, because elevation would not fix it.
        /// </param>
        internal bool SaveFile(out string error, out bool accessDenied)
            => SaveFile(out error, out accessDenied, out _);

        /// <param name="changedOnDisk">
        /// True when another program changed, replaced or deleted the file since this document
        /// last read or wrote it. Nothing was written; the caller asks what to keep and passes
        /// <paramref name="overwrite"/> to replace it anyway.
        /// </param>
        internal bool SaveFile(out string error, out bool accessDenied, out bool changedOnDisk, bool overwrite = false)
        {
            accessDenied = false;
            changedOnDisk = false;
            try
            {
                // The encoding instance carries its own preamble, so a file that arrived with a
                // BOM keeps it and one that arrived without stays without. Written whole beside
                // the file and swapped in, so a failed save leaves the old file as it was.
                Services.SafeFileWrite.Write(FilePath, EncodedBytes(), overwrite ? null : DiskHash);
                CompleteSave(_encoding, Text);

                error = string.Empty;
                return true;
            }
            catch (Services.DiskChangedException ex) { changedOnDisk = true; error = ex.Message; return false; }
            catch (UnauthorizedAccessException ex) { accessDenied = true; error = ex.Message; return false; }
            catch (Exception ex) { error = ex.Message; return false; }
        }

        /// <summary>
        /// The current text as the bytes a save would write, preamble included, in this
        /// document's own encoding. Used only to stage the payload for an elevated save retry
        /// (Elevation.cs RetrySaveElevated): the hash of exactly these bytes goes to the elevated
        /// helper, which refuses a staged file that no longer matches.
        /// </summary>
        internal byte[] EncodedBytes() => Encode(Text, _encoding);

        private byte[] Encode(string text, Encoding encoding)
        {
            if (_incompleteUtf8Bytes != null)
            {
                // A writer stopped between UTF-8 bytes. Keep that exact snapshot on an
                // unchanged save; edits must wait for a reload with the complete character.
                if (!string.Equals(text, _incompleteUtf8Text, StringComparison.Ordinal)
                    || !SameEncoding(encoding, _savedEncoding))
                    throw new InvalidOperationException(MainWindow.LocStatic("Str_Ed_IncompleteSnapshot"));
                return (byte[])_incompleteUtf8Bytes.Clone();
            }
            byte[] preamble = encoding.GetPreamble();
            var strict = (Encoding)encoding.Clone();
            strict.EncoderFallback = EncoderFallback.ExceptionFallback;
            byte[] body;
            try { body = strict.GetBytes(text); }
            catch (EncoderFallbackException ex)
            {
                throw new InvalidOperationException(MainWindow.LocStatic("Str_Ed_LossyEncoding"), ex);
            }
            var all = new byte[preamble.Length + body.Length];
            Buffer.BlockCopy(preamble, 0, all, 0, preamble.Length);
            Buffer.BlockCopy(body, 0, all, preamble.Length, body.Length);
            return all;
        }

        /// <summary>
        /// The file's bytes, read alongside any program that still has it open. File.ReadAllBytes
        /// shares only reads, so a log a service or a running build is writing refused to open at
        /// all. Reading never blocks that writer; a save over it still fails and says so.
        /// </summary>
        private static byte[] ReadShared(string path, out bool activeWriter)
        {
            using var stream = new FileStream(path, FileMode.Open, FileAccess.Read,
                                              FileShare.ReadWrite | FileShare.Delete);
            activeWriter = false;
            try
            {
                using var probe = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete);
            }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32) { activeWriter = true; }
            using var copy = new MemoryStream(stream.CanSeek ? (int)Math.Min(stream.Length, int.MaxValue) : 0);
            stream.CopyTo(copy);
            return copy.ToArray();
        }

        private static bool TryDecodeGrowingUtf8(byte[] bytes, out Encoding encoding, out string text)
        {
            bool bom = StartsWith(bytes, 0xEF, 0xBB, 0xBF);
            int skip = bom ? 3 : 0;
            encoding = new UTF8Encoding(bom);
            text = string.Empty;
            int lead = bytes.Length - 1;
            while (lead >= skip && bytes[lead] >= 0x80 && bytes[lead] <= 0xBF) lead--;
            if (lead < skip) return false;
            int expected = bytes[lead] >= 0xC2 && bytes[lead] <= 0xDF ? 2
                : bytes[lead] >= 0xE0 && bytes[lead] <= 0xEF ? 3
                : bytes[lead] >= 0xF0 && bytes[lead] <= 0xF4 ? 4 : 0;
            int tail = bytes.Length - lead;
            if (expected == 0 || tail >= expected) return false;
            try
            {
                var strict = new UTF8Encoding(false, true);
                // A non-flushing strict decoder accepts a pending final character, but
                // still rejects invalid continuation bytes and overlong sequences.
                strict.GetDecoder().GetChars(bytes, skip, bytes.Length - skip, new char[bytes.Length], 0, false);
                text = strict.GetString(bytes, skip, lead - skip);
                if (bom) return true;
                // Without a BOM, ASCII alone cannot distinguish unfinished UTF-8 from ANSI.
                foreach (char character in text) if (character > 0x7F) return true;
                return false;
            }
            catch (DecoderFallbackException) { text = string.Empty; return false; }
        }

        /// <summary>
        /// Decode these bytes in the encoding their byte order mark names, or as UTF-8 or ANSI
        /// when there is none. False, with the claimed encoding's label, when the bytes are not
        /// valid in the encoding the mark claims.
        /// </summary>
        /// <remarks>
        /// Every decoder here THROWS, which is the whole point of it: a lenient one would swap
        /// every byte it did not understand for U+FFFD and the next save would write that
        /// corruption back over the user's file. Valid text decoded strictly writes back to the
        /// same bytes, so the encoding kept for saving is a non-throwing twin.
        ///
        /// FF FE 00 00 starts both a UTF-32 LE mark and a UTF-16 LE mark followed by NUL. It is
        /// UTF-32 when the rest decodes as UTF-32, otherwise UTF-16 when that decodes; either
        /// way the bytes come back unchanged on save.
        ///
        /// Ansi is the system ANSI codepage (see Ansi below) - which is what a .bat or a .reg
        /// written by an older tool actually is - and it is only ever reached when there is no
        /// mark and the bytes are not valid UTF-8, so plain ASCII never lands there.
        /// </remarks>
        private static bool TryDecode(byte[] bytes, out Encoding encoding, out string text, out string badLabel)
        {
            badLabel = string.Empty;

            if (StartsWith(bytes, 0xEF, 0xBB, 0xBF))
                return Strict(bytes, 3, new UTF8Encoding(true, true), new UTF8Encoding(true), out encoding, out text, ref badLabel);

            if (StartsWith(bytes, 0x00, 0x00, 0xFE, 0xFF))
                return Strict(bytes, 4, new UTF32Encoding(true, true, true), new UTF32Encoding(true, true), out encoding, out text, ref badLabel);

            if (StartsWith(bytes, 0xFF, 0xFE, 0x00, 0x00))
            {
                if (Strict(bytes, 4, new UTF32Encoding(false, true, true), new UTF32Encoding(false, true), out encoding, out text, ref badLabel))
                    return true;
                string utf32Label = badLabel;
                if (Strict(bytes, 2, new UnicodeEncoding(false, true, true), new UnicodeEncoding(false, true), out encoding, out text, ref badLabel))
                    return true;
                badLabel = utf32Label;
                return false;
            }

            if (StartsWith(bytes, 0xFF, 0xFE))
                return Strict(bytes, 2, new UnicodeEncoding(false, true, true), new UnicodeEncoding(false, true), out encoding, out text, ref badLabel);

            if (StartsWith(bytes, 0xFE, 0xFF))
                return Strict(bytes, 2, new UnicodeEncoding(true, true, true), new UnicodeEncoding(true, true), out encoding, out text, ref badLabel);

            if (Strict(bytes, 0, new UTF8Encoding(false, true), new UTF8Encoding(false), out encoding, out text, ref badLabel))
                return true;
            var legacy = Ansi;
            var legacyDecoder = (Encoding)legacy.Clone();
            legacyDecoder.DecoderFallback = DecoderFallback.ExceptionFallback;
            return Strict(bytes, 0, legacyDecoder, legacy, out encoding, out text, ref badLabel);
        }

        /// <summary>
        /// The legacy ANSI code page files without a mark are read and written in.
        /// </summary>
        /// <remarks>
        /// Normally Encoding.Default. With Windows set to "Use Unicode UTF-8 for worldwide
        /// language support" that IS UTF-8, and a file written by an older tool in Windows-1252
        /// failed the UTF-8 read and then failed this one too, so the editor refused to open it.
        /// The system locale still names the page its old programs wrote, so that is asked for
        /// instead, and 1252 stands in for a locale that names none.
        /// </remarks>
        internal static Encoding Ansi => _ansi ??= ResolveAnsi(Encoding.Default, SystemLocaleAnsiCodePage());
        private static Encoding? _ansi;

        internal static Encoding ResolveAnsi(Encoding system, int localePage)
        {
            if (system.CodePage != 65001) return system;
            int page = localePage is > 0 and not 65001 and not 1 ? localePage : 1252;
            try { return Encoding.GetEncoding(page); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException) { return Encoding.GetEncoding(1252); }
        }

        private static int SystemLocaleAnsiCodePage()
        {
            var data = new StringBuilder(8);
            return GetLocaleInfoEx("!x-sys-default-locale", LocaleIDefaultAnsiCodePage, data, data.Capacity) > 0
                   && int.TryParse(data.ToString(), out int page) ? page : 0;
        }

        private const uint LocaleIDefaultAnsiCodePage = 0x1004;

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        private static extern int GetLocaleInfoEx(string localeName, uint type, StringBuilder data, int size);

        private static bool Strict(byte[] bytes, int skip, Encoding decoder, Encoding writer,
                                   out Encoding encoding, out string text, ref string badLabel)
        {
            encoding = writer;
            try
            {
                text = decoder.GetString(bytes, skip, bytes.Length - skip);
                return true;
            }
            catch (DecoderFallbackException)
            {
                text = string.Empty;
                badLabel = Describe(writer);
                return false;
            }
        }

        private static bool StartsWith(byte[] bytes, params byte[] mark)
        {
            if (bytes.Length < mark.Length) return false;
            for (int i = 0; i < mark.Length; i++)
                if (bytes[i] != mark[i]) return false;
            return true;
        }

        private static string Describe(Encoding encoding)
        {
            if (encoding is UTF32Encoding u32) return u32.GetPreamble().Length > 0 && u32.GetPreamble()[0] == 0x00
                ? "UTF-32 BE" : "UTF-32 LE";
            if (encoding is UnicodeEncoding u) return u.GetPreamble().Length > 0 && u.GetPreamble()[0] == 0xFE
                ? "UTF-16 BE" : "UTF-16 LE";
            if (encoding is UTF8Encoding utf8) return utf8.GetPreamble().Length > 0 ? "UTF-8 BOM" : "UTF-8";
            return "ANSI";
        }

        /// <summary>
        /// The line ending this file uses, decided by the FIRST one in it.
        /// </summary>
        /// <remarks>
        /// First rather than most common. A mixed file is a real thing - a Windows tool having
        /// appended to something written on Linux - and what matters is what the rest of the
        /// file is going to get when you press Enter, which is what AvalonEdit reads off the
        /// front. Counting would report a majority that nothing actually acts on.
        /// </remarks>
        private static string DescribeNewLine(string text)
        {
            int i = text.IndexOf('\n');
            int r = text.IndexOf('\r');

            if (i < 0 && r < 0) return string.Empty;           // one line, so nothing to report; the bar hides it
            if (i < 0) return "CR";                            // classic Mac, and still out there
            if (r >= 0 && r == i - 1) return "CRLF";
            return "LF";
        }

        /// <summary>The highlighting for this file's extension, or null for plain text.</summary>
        private static IHighlightingDefinition? ForExtension(string path)
        {
            try
            {
                string ext = Path.GetExtension(path);
                if (ext.Length == 0) return null;

                // The formats AvalonEdit does not ship - .bat, .reg, .ini, .yml, .log, .csv -
                // have to be in the manager before it is asked (KillerHighlighting.cs).
                KillerHighlighting.EnsureRegistered();
                return HighlightingManager.Instance.GetDefinitionByExtension(ext);
            }
            catch { return null; }   // a malformed path is the caller's problem, not the theme's
        }

        // ═══════════════════════════════════════════════════════════
        //  DIRTY STATE
        // ═══════════════════════════════════════════════════════════
        /// <summary>True while the document differs from what is on disk.</summary>
        internal bool Dirty => (_savedTextOverride == null ? IsModified
            : !string.Equals(Text, _savedTextOverride, StringComparison.Ordinal))
            || !SameEncoding(_encoding, _savedEncoding);

        /// <summary>Stands for what is unsaved now: equal until the next change, and null with nothing unsaved.</summary>
        internal object? UnsavedState => Dirty ? (Document.Version, _encoding) : null;

        internal void CompleteSave(Encoding encoding, string savedText)
        {
            _savedEncoding = encoding;
            // What is on disk now, so the next save compares against this write, not the load.
            try { DiskHash = Services.VerifiedFile.Sha256(Encode(savedText, encoding)); }
            catch (InvalidOperationException) { DiskHash = null; }
            // A helper may finish after newer edits. Its text is now the disk baseline,
            // while the undo marker still refers to the previous save.
            bool textUnchanged = string.Equals(Text, savedText, StringComparison.Ordinal);
            _savedTextOverride = textUnchanged ? null : savedText;
            if (textUnchanged) IsModified = false;
            ReportDirty();
        }

        private static bool SameEncoding(Encoding left, Encoding right)
        {
            if (left.CodePage != right.CodePage) return false;
            byte[] a = left.GetPreamble(), b = right.GetPreamble();
            if (a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++)
                if (a[i] != b[i]) return false;
            return true;
        }

        // Edge-triggered. TextChanged fires on every keystroke and the tab title only has two
        // states, so raising it per character would repaint the strip for nothing.
        private void ReportDirty()
        {
            if (Dirty == _wasDirty) return;
            _wasDirty = Dirty;
            DirtyChanged?.Invoke();
        }

        // ═══════════════════════════════════════════════════════════
        //  THEME
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Take the colors from the live theme. Re-run after a theme or accent switch
        /// (EditorTabs.RefreshEditorThemes).
        /// </summary>
        /// <remarks>
        /// Resolved once into plain brushes rather than bound as dynamic resources, which is how
        /// the terminal does it too (TerminalPalette.For): two of these are not theme keys at
        /// all but the accent at a computed alpha, and a half-bound half-computed surface would
        /// go out of step the moment one of them changed and the other did not.
        /// </remarks>
        /// <summary>
        /// Puts AvalonEdit's viewer on the kit's ShadowScrollViewer: the horizontal bar floats over
        /// the text instead of reserving a strip along the foot, and the text fades out at an edge with
        /// more behind it, as in the file browser and the table tools. It doesn't on the left, where the
        /// line numbers are a fixed gutter and the text scrolls beside them.
        /// </summary>
        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            if (Template?.FindName("PART_ScrollViewer", this) is System.Windows.Controls.ScrollViewer viewer)
            {
                viewer.SetResourceReference(StyleProperty, "ShadowScrollViewer");
                KillerShell.Controls.ScrollFade.SetEdges(viewer, KillerShell.Controls.FadeEdges.All & ~KillerShell.Controls.FadeEdges.Left);
                // The thumb sits 2px off the pane edge, the edge its 2,2 hover already reaches, instead of
                // the shared 4, which is too far in here. Still 4 wide at rest.
                if (TryFindResource("ScrollThumbMargin") is Thickness thumb && thumb.Right > 2)
                    viewer.Resources["ScrollThumbMargin"] = new Thickness(thumb.Left + thumb.Right - 2, thumb.Top, 2, thumb.Bottom);
                // The vertical bar floats over the text too, the way the horizontal one already does, so the
                // text runs to the pane's right edge instead of stopping at a strip kept for the bar.
                viewer.ApplyTemplate();
                if (viewer.Template?.FindName("ViewportFadeHost", viewer) is FrameworkElement host)
                    System.Windows.Controls.Grid.SetColumnSpan(host, 2);
                // With the view under the bar, the line wash stops at the thumb's right edge (CurrentLineWash.cs).
                _lineWash.Bar = viewer.Template?.FindName("PART_VerticalScrollBar", viewer)
                    as System.Windows.Controls.Primitives.ScrollBar;
            }
        }

        private readonly CurrentLineWash _lineWash;

        private static readonly Pen ClearPen = Freeze(new Pen(Brushes.Transparent, 0));

        private static Pen Freeze(Pen pen) { pen.Freeze(); return pen; }

        internal void ApplyTheme()
        {
            // EditorBackgroundBrush normally mirrors SurfaceBrush, preserving the slightly
            // elevated document page used by the rounded themes. 98SE overrides it to white:
            // a document is a sunken white client area in that UI, while SurfaceBrush is the
            // #c0c0c0 window face and must remain gray for actual chrome and controls.
            Color bg     = Res("EditorBackgroundBrush", Color.FromRgb(0x1E, 0x1E, 0x1E));
            Color fg     = Res("TextBrush",    Color.FromRgb(0xE0, 0xE0, 0xE0));
            Color dim    = Res("DimTextBrush", Color.FromRgb(0x80, 0x80, 0x80));
            Color accent = Res("PrimaryBrush", Color.FromRgb(0x50, 0xAE, 0xE8));

            // Trash Polka: grain only, no fill, so the pane ink behind the page (FilePane.xaml EditorInk) shows through.
            // 98SE: the white page's brush already has the grain on it (Controls/GrainTexture.cs, GrainFields).
            Background            = Controls.MotifSurface.ShowsInk(this) ? GrainOnly()
                                  : KillerFamily.Theming.PaneColors.Find("EditorBackgroundBrush") is ImageBrush page ? page
                                  : SurfaceWithGrain(bg);
            Foreground            = new SolidColorBrush(fg);
            LineNumbersForeground = new SolidColorBrush(dim);

            // The little square where the two scrollbars meet. WPF's stock ScrollViewer template
            // fills it from SystemColors.ControlBrushKey - a light gray whatever theme is on, so
            // it read as a white notch cut into the bottom right corner of the editor. AvalonEdit
            // uses the stock template (TextEditor.xaml), so the fix is to answer that lookup from
            // inside the control rather than to retemplate anything.
            Resources[SystemColors.ControlBrushKey] = new SolidColorBrush(bg);

            // The shipped .xshd colors were written for a white editor and several of them sink
            // into these panes. Hue kept, lightness lifted (EditorHighlighting.cs).
            EditorHighlighting.MakeReadable(SyntaxHighlighting, bg);
            TextArea.TextView.Redraw();

            TextArea.SelectionBrush   = new SolidColorBrush(Color.FromArgb(0x55, accent.R, accent.G, accent.B));
            TextArea.Caret.CaretBrush = new SolidColorBrush(accent);

            // A wash of the accent rather than a gray. The app has six themes and a fixed gray
            // is either invisible on one end of them or a stripe on the other; the accent is the
            // one color guaranteed to have been picked to sit on this pane.
            // CurrentLineWash.cs draws it, so it can stop at the scrollbar; AvalonEdit's own stays clear.
            _lineWash.Brush = new SolidColorBrush(Color.FromArgb(0x18, accent.R, accent.G, accent.B));
            TextArea.TextView.CurrentLineBackground = Brushes.Transparent;

            // AvalonEdit draws the current line with a BORDER as well as a background fill, and
            // only the fill was ever themed here - the border stayed at AvalonEdit's own stock
            // default (an olive/green pen, nothing to do with any KillerShell theme) and read as
            // a stray unthemed outline around the caret's line (2026-08-02). The wash
            // above already marks the line clearly enough on its own; null turns the border off
            // rather than trading one hardcoded color for another. The vendored CurrentLineBorder
            // property predates nullable annotations and is typed as a non-nullable Pen, but the
            // control genuinely accepts null at runtime (that is how you turn the border off).
            // Null never reached the renderer: it is the property's default, so setting it raised no change
            // and the stock green pen stayed, a full-width outline past the scrollbar. A clear pen does.
            TextArea.TextView.CurrentLineBorder = ClearPen;
        }

        private static Color Res(string key, Color fallback) =>
            Controls.GrainTexture.PlainColor(KillerFamily.Theming.PaneColors.Find(key)) ?? fallback;

        /// <summary>
        /// A solid fill with the grain tile washed over it at the theme's GrainOpacity, so the
        /// editor's page reads with the same texture as every other pane surface. AvalonEdit's
        /// Background is a single Brush property with no layering of its own (unlike the file
        /// listing's separate Border-behind-Transparent-content trick), so the two are baked
        /// into one DrawingBrush here instead (2026-08-03 - a prior fix removed grain
        /// from the editor entirely rather than folding it into the background paint, which left
        /// the page with no texture at all).
        /// </summary>
        private static Brush GrainOnly()
        {
            if (Application.Current?.TryFindResource("GrainTileBrush") is not Brush grain) return Brushes.Transparent;
            var brush = grain.Clone();
            brush.Opacity = Application.Current?.TryFindResource("GrainOpacity") is double d ? d : 0.2;
            brush.Freeze();
            return brush;
        }

        private static Brush SurfaceWithGrain(Color bg)
        {
            var solid = new SolidColorBrush(bg);
            if (Application.Current?.TryFindResource("GrainTileBrush") is not Brush grain)
                return solid;
            double opacity = Application.Current?.TryFindResource("GrainOpacity") is double d ? d : 0.2;

            // Bake one 256x256 tile (matching GrainTileBrush's own Viewport in Controls.xaml)
            // of solid-plus-grain, then tile THAT across the control at the same absolute pixel
            // size everywhere else in the app uses. A RelativeToBoundingBox/Stretch=Fill brush
            // would scale the grain with the control's size instead of holding it at a fixed
            // pixel scale, and every Border-based use of GrainTileBrush elsewhere stays fixed.
            var group = new DrawingGroup();
            using (var ctx = group.Open())
            {
                var tile = new Rect(0, 0, 256, 256);
                ctx.DrawRectangle(solid, null, tile);
                ctx.PushOpacity(opacity);
                ctx.DrawRectangle(grain, null, tile);
                ctx.Pop();
            }
            group.Freeze();

            var brush = new DrawingBrush(group)
            {
                Viewport = new Rect(0, 0, 256, 256),
                ViewportUnits = BrushMappingMode.Absolute,
                TileMode = TileMode.Tile,
                Stretch = Stretch.None
            };
            brush.Freeze();
            return brush;
        }

        // ═══════════════════════════════════════════════════════════
        //  ZOOM
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// Ctrl+wheel resizes the text, the way it does in every other editor.
        /// </summary>
        /// <remarks>
        /// It moves the APP-WIDE size and persists it, rather than being a private per-document
        /// zoom. Two knobs for one thing is how the gear's readout ends up lying about what you
        /// are looking at, and nobody wants the second tab they open to be a different size from
        /// the one they just adjusted.
        /// </remarks>
        protected override void OnPreviewMouseWheel(MouseWheelEventArgs e)
        {
            if ((Keyboard.Modifiers & ModifierKeys.Control) == 0) { base.OnPreviewMouseWheel(e); return; }

            double next = EditorOptions.ClampFont(EditorOptions.FontSize + (e.Delta > 0 ? 1 : -1));
            e.Handled = true;
            if (next == EditorOptions.FontSize) return;      // already at an end of the range

            EditorOptions.FontSize = next;
            EditorOptions.Save();
            ZoomChanged?.Invoke();                           // the window fans it out (EditorBar.cs)
        }
    }
}
