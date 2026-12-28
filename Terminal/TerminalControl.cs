using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Globalization;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

// The terminal surface: draws the buffer, encodes keystrokes, owns the pty.
//
// Rendering is done by hand rather than with TextBlocks because a terminal is a GRID. Laying
// out 80x25 TextBlocks and letting WPF measure them would be slow and, worse, would let the
// font's own kerning drift columns out of alignment - box drawing and progress bars need
// every cell to land on an exact multiple of the advance width. Drawing GlyphRuns at computed
// origins guarantees that.
//
// Threading: the pipe is read on a background thread, which only ever enqueues bytes. A
// dispatcher timer drains that queue and does the parsing on the UI thread, so the buffer
// needs no lock. The timer also coalesces: dumping a large file arrives as hundreds of reads
// and repaints at most once per tick rather than once per read.
using KillerShell.Services;
using KillerShell.Shell;

namespace KillerShell.Terminal
{
    internal sealed partial class TerminalControl : FrameworkElement
    {
        private const double LeftInset = 4;
        // The first row sat right on the pane's top edge; it gets the same 4px as the left side.
        private const double TopInset = 4;
        // Control characters are built from CODEPOINTS, the same convention the MDL2 glyphs
        // elsewhere in this project use. A literal escape byte in a string is invisible in an
        // editor, cannot be grepped, and does not survive an encoding round trip.
        private static readonly string Esc = ((char)0x1B).ToString();
        private static readonly string Csi = Esc + "[";
        private static readonly string Bs  = ((char)0x08).ToString();
        private static readonly string Del = ((char)0x7F).ToString();
        private static readonly string Nul = ((char)0x00).ToString();

        private readonly TerminalBuffer _buf;
        private VtParser _parser;
        private ITerminalConnection? _pty;
        private object? _reading;            // the output being shown; a reader of an older one only drains it
        private bool _waiting;               // Enter calls Again
        private TerminalInput? _input;
        private StagedInput? _staged;
        private TerminalPalette _palette;

        private readonly Queue<byte[]> _incoming = new();
        private readonly object _gate = new();
        private const int OutputReadSize = 8192;
        private const int PendingOutputLimit = 1024 * 1024;
        private const int OutputDispatchBudget = 65536;
        private int _pendingOutputBytes;
        private bool _closing;
        private DispatcherTimer? _pump;
        private int _drawnVersion = -1;

        private GlyphTypeface? _glyphs;
        private Typeface? _typeface;
        private double _cellW, _cellH, _baseline;
        private int _densityLevel = 1;

        internal void SetDensity(int level)
        {
            level = Math.Max(0, Math.Min(4, level));
            if (_densityLevel == level) return;
            _densityLevel = level;
            ReloadFont();
        }
        private double _fontSize = 12;   // overwritten from the setting in the ctor
        private float _pixelsPerDip = 1f;

        private int _scroll;                 // lines scrolled back; 0 is live
        private bool _cursorOn = true;
        private DispatcherTimer? _blink;

        /// <summary>--demo's canned session, waiting for the control to be given a real size.</summary>
        private string? _demoPending;

        /// <summary>Raised when the child exits, so the tab can close or show a notice.</summary>
        public event Action<int>? Exited;

        /// <summary>Starts the program again, for a tab that offers it on Enter once it ended (Shell/RemoteTabs.cs). A tab without
        /// one stays on its last line.</summary>
        internal Action? Again { get; set; }

        /// <summary>Whether the folder this shell is in is one of this PC's. On a server it isn't, so nothing here opens it.</summary>
        internal bool LocalFolder { get; set; } = true;

        /// <summary>Starts a command in a new console: the command, its folder, and the size. The tests put a stand-in here.</summary>
        internal static Func<string, string, short, short, ITerminalConnection> Open { get; set; } = ConPtySession.Start;

        public TerminalBuffer Buffer => _buf;

        private static readonly DependencyPropertyKey ScreenBackgroundPropertyKey = DependencyProperty.RegisterReadOnly(
            nameof(ScreenBackground), typeof(Brush), typeof(TerminalControl), new PropertyMetadata(null));
        public static readonly DependencyProperty ScreenBackgroundProperty = ScreenBackgroundPropertyKey.DependencyProperty;
        public Brush ScreenBackground => (Brush)GetValue(ScreenBackgroundProperty);

        private static readonly DependencyPropertyKey ScreenForegroundPropertyKey = DependencyProperty.RegisterReadOnly(
            nameof(ScreenForeground), typeof(Brush), typeof(TerminalControl), new PropertyMetadata(null));
        public static readonly DependencyProperty ScreenForegroundProperty = ScreenForegroundPropertyKey.DependencyProperty;
        public Brush ScreenForeground => (Brush)GetValue(ScreenForegroundProperty);

        private void RefreshScreenBrushes()
        {
            var brush = new SolidColorBrush(_palette.Background);
            brush.Freeze();
            SetValue(ScreenBackgroundPropertyKey, brush);
            var foreground = new SolidColorBrush(_palette.Foreground);
            foreground.Freeze();
            SetValue(ScreenForegroundPropertyKey, foreground);
        }

        public TerminalControl(TerminalSkin skin, Action<AutomationPeer, AutomationEvents>? automationEventSink = null,
                               Action<string>? clipboardWrite = null, Func<IDataObject?>? clipboardRead = null)
        {
            _clipboardRead = clipboardRead ?? Clipboard.GetDataObject;
            // The terminal draws its own glyph runs on a character grid; a right-to-left interface
            // language must not mirror it, or every line would read backwards (LayoutDirection.cs).
            FlowDirection = FlowDirection.LeftToRight;
            _automationEventSink = automationEventSink ?? ((peer, notification) => peer.RaiseAutomationEvent(notification));
            _clipboardWrite = clipboardWrite ?? Clipboard.SetText;
            _palette = TerminalPalette.For(skin);
            RefreshScreenBrushes();
            _buf = new TerminalBuffer(80, 25);
            _parser = new VtParser(_buf);

            Focusable = true;
            FocusVisualStyle = null;
            ClipToBounds = true;

            // Ideal, not Display. Display mode rounds advance widths to whole pixels, and a
            // rounded advance multiplied by 200 columns walks the grid out of alignment, which
            // comes apart worst on box drawing. The cost is very slightly softer glyphs.
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Ideal);

            // The buffer emits COMPLETE replies, escape included, so they pass straight
            // through. Prefixing another escape here would double it.
            _buf.Respond += Send;
            _buf.Prompted += Prompted;

            // Before LoadFont, since the cell metrics are derived from the size.
            _fontSize = MainWindow.TerminalFontSize;

            LoadFont();
            Loaded += (_, _) => Focus();
        }

        /// <summary>
        /// Pixel width <paramref name="cols"/> columns need at the current font. Zero until the
        /// typeface has resolved, so callers must treat 0 as "not ready".
        /// </summary>
        public double WidthForColumns(int cols) => LeftInset + cols * _cellW;

        public void SetFontSize(double size)
        {
            _fontSize = Math.Max(8, Math.Min(28, size));
            LoadFont();
            ApplySize();
            InvalidateVisual();

            // Readout in the window's status line - "Text Size: 110%" - the same feedback the
            // app-wide zoom gives. Best-effort: a terminal being resized
            // before the window exists just skips it.
            (System.Windows.Application.Current?.MainWindow as KillerShell.Shell.MainWindow)
                ?.ShowTerminalTextSize(_fontSize);
        }

        /// <summary>True when the screen leaves its fill off and shows the pane ink behind it (Trash Polka, default
        /// skin). The LCD skin keeps its own phosphor black on every theme.</summary>
        internal bool ShowsScreenInk => _palette.Skin == TerminalSkin.Default && Controls.MotifSurface.ShowsInk(this);

        public void SetSkin(TerminalSkin skin)
        {
            _palette = TerminalPalette.For(skin);
            RefreshScreenBrushes();
            InvalidateVisual();
        }

        /// <summary>Rebuild theme-derived colors. Called on a theme or accent switch.</summary>
        public void RefreshTheme()
        {
            _palette = TerminalPalette.For(_palette.Skin);
            RefreshScreenBrushes();
            InvalidateVisual();
        }

        // ═══════════════════════════════════════════════════════════
        //  FONT
        // ═══════════════════════════════════════════════════════════
        // Cascadia first because it is the console face Windows ships now and it carries the
        // box drawing and powerline glyphs a modern prompt uses; Consolas is the guaranteed
        // fallback. All monospace, so one advance width describes the whole grid.
        private static readonly string[] FontOrder =
        [
            "Cascadia Mono", "Cascadia Code", "Consolas", "Lucida Console", "Courier New",
        ];

        // ── The fallback face ────────────────────────────────────
        // NO stock Windows monospaced font has the powerline separators or the git branch mark,
        // and Consolas does not even have the prompt's chevron - so on a machine that has never
        // had a Nerd Font installed, the shipped prompt came out as a row of boxes. Bundling a
        // whole Nerd Font to fix that costs 2.6 MB, 99% of which is icons nobody's prompt draws.
        //
        // So the exe carries twenty-six glyphs instead (Fonts/KillerGlyphs.ttf, 2.9 KB) and a
        // cell is drawn from them only when the CHOSEN face has nothing for that codepoint. The
        // user's font choice is untouched; it just stops being able to fail on those glyphs.
        private static GlyphTypeface? _fallbackFace;
        private static bool _fallbackTried;

        private GlyphTypeface? _fallback;

        /// <summary>Horizontal stretch that makes a fallback glyph fill the chosen font's cell.</summary>
        /// <remarks>
        /// The two faces have different advance widths - the fallback is half an em, Consolas is
        /// nearer 0.55 - and a powerline separator is a solid triangle that has to butt against
        /// the next cell. Left unscaled it leaves a hairline gap exactly where the eye is drawn.
        /// </remarks>
        private double _fallbackScale = 1;

        /// <summary>Why the fallback did not load, empty when it did. Surfaced by KS_GLYPHS.</summary>
        internal static string FallbackStatus { get; private set; } = string.Empty;

        /// <summary>
        /// The bundled face, resolved once per process.
        /// </summary>
        /// <remarks>
        /// THREE URI forms, tried in order, because there is no way to test this from a headless
        /// session - WPF's font cache refuses to initialize outside an interactive one, so every
        /// form throws there whether it is right or wrong. Rather than ship one guess, all three
        /// spellings that reach a Resource in this assembly are tried:
        ///
        ///   1. GlyphTypeface straight off the pack URI, assembly named. No family-name lookup
        ///      at all, so a mismatch between the font's name table and the string here cannot
        ///      break it.
        ///   2. FontFamily against the assembly's component root - the code equivalent of the
        ///      wordmark font's XAML form in Controls.xaml.
        ///   3. FontFamily against the application root, which is what most examples show but
        ///      which resolves against the ENTRY assembly and so is the most fragile of the three.
        ///
        /// The first that yields a face with the powerline separator in it wins.
        /// </remarks>
        private static GlyphTypeface? Fallback()
        {
            if (_fallbackTried) return _fallbackFace;
            _fallbackTried = true;

            var errors = new List<string>();

            try
            {
                // Lowercase, the address BundledFonts keeps it in memory under.
                var gt = new GlyphTypeface(
                    new Uri("pack://application:,,,/KillerShell;component/Fonts/killerglyphs.ttf"));
                if (gt.CharacterToGlyphMap.ContainsKey(0xE0B0)) { _fallbackFace = gt; return gt; }
                errors.Add("direct: loaded but no E0B0");
            }
            catch (Exception ex) { errors.Add("direct: " + ex.Message); }

            foreach (var root in new[] { "pack://application:,,,/KillerShell;component/",
                                         "pack://application:,,,/" })
            {
                try
                {
                    var fam = new FontFamily(new Uri(root), "./Fonts/#KillerGlyphs");
                    var tf = new Typeface(fam, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                    if (tf.TryGetGlyphTypeface(out var gt)
                        && gt.CharacterToGlyphMap.ContainsKey(0xE0B0))
                    {
                        _fallbackFace = gt;
                        return gt;
                    }
                    errors.Add(root + ": no face");
                }
                catch (Exception ex) { errors.Add(root + ": " + ex.Message); }
            }

            // Swallowed as far as the UI goes - a missing fallback must never stop a shell
            // opening - but recorded, because "the glyphs are boxes" is otherwise indis-
            // tinguishable from "this font has no glyphs", which is the whole thing this
            // feature exists to tell apart.
            FallbackStatus = string.Join(" | ", errors);
            return null;
        }

        /// <summary>
        /// Re-resolve the typeface and repaint. Called when the font dialog changes the terminal
        /// slot, so an open shell picks the new face up live rather than on the next tab.
        /// </summary>
        public void ReloadFont()
        {
            LoadFont();
            ApplySize();
            InvalidateVisual();
        }

        private void LoadFont()
        {
            // Tried in order: the user's pick from the font dialog, then the app's preferred
            // face if this machine has it (Fonts.cs DefaultMonoFont - empty when it does not),
            // then the chain below. Each candidate still has to pass the glyph checks, so a
            // proportional or broken face falls through rather than shearing the grid.
            var head = new List<string>(2);
            if (!string.IsNullOrEmpty(MainWindow.TerminalFontFamily)) head.Add(MainWindow.TerminalFontFamily);
            if (!string.IsNullOrEmpty(MainWindow.DefaultMonoFont))    head.Add(MainWindow.DefaultMonoFont);

            string[] order;
            if (head.Count == 0) order = FontOrder;
            else
            {
                order = new string[head.Count + FontOrder.Length];
                head.CopyTo(order, 0);
                FontOrder.CopyTo(order, head.Count);
            }

            foreach (var name in order)
            {
                try
                {
                    var tf = new Typeface(new FontFamily(name), FontStyles.Normal,
                                          FontWeights.Normal, FontStretches.Normal);
                    if (!tf.TryGetGlyphTypeface(out var gt)) continue;
                    if (!gt.CharacterToGlyphMap.ContainsKey('M')) continue;

                    _glyphs = gt;
                    _typeface = tf;

                    // SNAPPED TO WHOLE DEVICE PIXELS, not rounded to two decimals. Every glyph
                    // origin in the grid is a multiple of these three numbers (x = col * _cellW,
                    // y = row * _cellH + _baseline), so a fractional cell size puts most of the
                    // screen's text at subpixel offsets - and DrawGlyphRun rasterizes exactly
                    // where it is told, with none of the grid-fitting a TextBlock would get.
                    // That is why the terminal always looked soft while the rest of the app was
                    // crisp (2026-08-09). A cell width of 6.62 DIPs means column 3 starts at
                    // 19.86: blurry on every column that is not a whole pixel.
                    // Divided back out of ppd so these stay DIPs, which is what the drawing code
                    // and the row/column arithmetic both work in.
                    double ppd = _pixelsPerDip > 0 ? _pixelsPerDip : 1.0;
                    _cellW = Math.Max(1.0, Math.Round(gt.AdvanceWidths[gt.CharacterToGlyphMap['M']] * _fontSize * ppd)) / ppd;
                    double leading = new double[] { 4, 2, 1, 0.5, 0 }[_densityLevel];
                    _cellH = Math.Max(1.0, Math.Ceiling((gt.Height * _fontSize + leading) * ppd)) / ppd;
                    _baseline = Math.Round(gt.Baseline * _fontSize * ppd) / ppd;

                    // Measured against the fallback's OWN advance rather than assumed to be half
                    // an em, so re-subsetting the font from a different source cannot quietly put
                    // every powerline separator a few pixels short.
                    _fallback = Fallback();
                    _fallbackScale = 1;
                    if (_fallback != null
                        && _fallback.CharacterToGlyphMap.TryGetValue(0xE0B0, out ushort probe))
                    {
                        double own = _fallback.AdvanceWidths[probe] * _fontSize;
                        if (own > 0.01) _fallbackScale = Math.Round(_cellW / own, 4);
                    }
                    return;
                }
                catch { /* try the next face */ }
            }
        }

        // ═══════════════════════════════════════════════════════════
        //  SESSION
        // ═══════════════════════════════════════════════════════════
        /// <summary>
        /// A row of the bundled glyphs plus a verdict, printed into the buffer.
        /// </summary>
        /// <remarks>
        /// Set KS_GLYPHS=1 to get it on every shell. It exists because the fallback cannot be
        /// tested anywhere except in a running window - WPF will not initialize a font cache in
        /// a headless session - and "those are boxes" otherwise gives no way to tell a fallback
        /// that failed to load from a font that simply has no glyphs.
        /// </remarks>
        private void GlyphSelfTest()
        {
            if (Environment.GetEnvironmentVariable("KS_GLYPHS") != "1") return;

            string sample = string.Concat(
                ((char)0xE0B0).ToString(), " ", ((char)0xE0A0).ToString(), " ",
                ((char)0x276F).ToString(), " ", ((char)0x2191).ToString(),
                ((char)0x2193).ToString(), " ", ((char)0x00B1).ToString());

            string verdict = _fallback != null
                ? "fallback loaded, scale " + _fallbackScale.ToString("0.###",
                      System.Globalization.CultureInfo.InvariantCulture)
                : "FALLBACK NOT LOADED - " + (FallbackStatus.Length > 0 ? FallbackStatus : "unknown");

            WriteLocal("\r\n  glyph check  " + sample + "   (" + verdict + ")\r\n"
                     + "  any box above is a codepoint neither your font nor the bundled one has\r\n\r\n");
        }

        public void Start(string commandLine, string workingDir)
        {
            ApplySize();
            GlyphSelfTest();

            ITerminalConnection pty;
            try
            {
                pty = Open(commandLine, workingDir, (short)_buf.Cols, (short)_buf.Rows);
            }
            catch (Exception ex)
            {
                // Printed INTO the buffer rather than thrown: the tab is already open, and a
                // message where the shell would have been is more use than a dialog.
                WriteLocal("\r\n  " + MainWindow.LocStatic("Str_Term_StartFailed") + "\r\n");
                WriteLocal("  " + ex.Message + "\r\n", BidiText.ReadsRightToLeft(ex.Message) == true);   // may be in Windows' language
                if (Again != null) Wait(MainWindow.LocStatic("Str_Term_Again"));
                return;
            }

            Connect(pty);
        }

        /// <summary>
        /// Shows a console Windows handed over (HandoffConnection.cs) instead of one this control
        /// started. The program is already running, so the first thing it hears is its real size.
        /// </summary>
        internal void Attach(ITerminalConnection connection)
        {
            ApplySize();
            GlyphSelfTest();
            connection.Resize((short)_buf.Cols, (short)_buf.Rows);
            Connect(connection);
        }

        private void Connect(ITerminalConnection connection)
        {
            LetGo();
            _waiting = false;
            if (Again != null)
            {
                _parser = new VtParser(_buf);
                _buf.StartOver();
            }
            _pty = connection;
            (_atPrompt, _maybeAtPrompt, _ahead) = (false, false, 0);
            _input = new TerminalInput(_pty.Input);
            _pty.Exited += code => Dispatcher.BeginInvoke(new Action(() =>
            {
                if (_closing || !ReferenceEquals(_pty, connection)) return;
                _staged?.Dispose();
                _input?.Stop();
                if (Again != null) { OfferAgain(connection, code); return; }
                WriteLocal("\r\n" + HowItEnded(code) + "\r\n");
                Exited?.Invoke(code);
            }));

            ReadOutput(_pty.Output);
        }

        private static string HowItEnded(int code)
        {
            // Between right-to-left words the minus of a code such as -1073741510 would stand behind it without a mark. It goes
            // into the cell of the space before it, so the number itself copies without it.
            string mark = code < 0 && LayoutDirection.Current == FlowDirection.RightToLeft ? "\u200E" : string.Empty;
            return string.Format(MainWindow.LocStatic("Str_Term_Exited"), mark + code.ToString(CultureInfo.InvariantCulture));
        }

        /// <summary>Says that the program ended and what Enter does. Windows tells of the end before the program's last words
        /// arrive, and for a connection those say why it failed, so they get a moment to come first.</summary>
        private void OfferAgain(ITerminalConnection connection, int code)
        {
            var last = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(150) };
            last.Tick += (_, _) =>
            {
                last.Stop();
                if (_closing || !ReferenceEquals(_pty, connection)) return;
                while (ProcessOutput() > 0) { }
                _parser = new VtParser(_buf);    // the last one may be stuck in half a sequence
                _buf.EndProgram();
                Wait(HowItEnded(code) + "\r\n" + MainWindow.LocStatic("Str_Term_Again"));
                Exited?.Invoke(code);
            };
            last.Start();
        }

        /// <summary>Shows a line and starts nothing until Enter.</summary>
        internal void Wait(string notice)
        {
            _waiting = true;
            WriteLocal("\r\n" + notice + "\r\n");
        }

        /// <summary>Whether a key was the Enter that starts the program again. Held down it was meant for the program that just
        /// ended, so it does nothing.</summary>
        internal bool EnterAgain(Key key, ModifierKeys modifiers, bool repeat)
        {
            if (!_waiting || Again == null || key != Key.Enter || modifiers != ModifierKeys.None) return false;
            if (repeat) return true;
            _waiting = false;
            _scroll = 0;
            ClearSelection();
            Again();
            return true;
        }

        /// <summary>Lets go of the program that ran here, off this thread, because Windows holds it up until its output is read.</summary>
        private void LetGo()
        {
            _pump?.Stop();
            _blink?.Stop();
            _input?.Stop();
            _input = null;
            var pty = _pty;
            _pty = null;
            if (pty != null)
                new Thread(pty.Dispose) { IsBackground = true, Name = "ConPTY cleanup" }.Start();
        }

        internal void ReadOutput(Stream stream)
        {
            var reading = new object();
            lock (_gate)
            {
                _reading = reading;
                _incoming.Clear();
                _pendingOutputBytes = 0;
                Monitor.PulseAll(_gate);
            }
            var reader = new Thread(() =>
            {
                var buf = new byte[OutputReadSize];
                try
                {
                    int n;
                    while ((n = stream.Read(buf, 0, buf.Length)) > 0)
                    {
                        var chunk = new byte[n];
                        Array.Copy(buf, chunk, n);
                        lock (_gate)
                        {
                            // Reserve the reader buffer and its copied chunk. Count the parser's
                            // current chunk until parsing completes, so it stays in this budget.
                            while (!_closing && _reading == reading &&
                                   (_pendingOutputBytes + n > PendingOutputLimit - 2 * OutputReadSize || _incoming.Count >= 128))
                                Monitor.Wait(_gate);
                            if (_closing || _reading != reading) continue; // Disposal still needs the pipe drained.
                            _incoming.Enqueue(chunk);
                            _pendingOutputBytes += n;
                        }
                    }
                }
                catch { /* the pipe closing is the normal way out */ }
            })
            { IsBackground = true, Name = "ConPTY read" };
            reader.Start();

            _pump = new DispatcherTimer(DispatcherPriority.Render)
            { Interval = TimeSpan.FromMilliseconds(16) };
            _pump.Tick += (_, _) => ProcessOutput();
            _pump.Start();

            _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
            _blink.Tick += (_, _) =>
            {
                if (!_buf.CursorBlink) { _cursorOn = true; return; }
                _cursorOn = !_cursorOn;
                InvalidateVisual();
            };
            _blink.Start();
        }

        /// <summary>
        /// Show a canned session with nothing behind it. What --demo opens instead of Start.
        /// </summary>
        /// <remarks>
        /// No pseudoconsole is created AT ALL, which is the point: a capture can never end up
        /// with a real shell running inside it, and nothing typed at the tab can reach a machine
        /// - Send already no-ops without a pty. There is no reader thread and no pump timer
        /// either, because nothing will ever arrive to drain. The glyph self-test is skipped as
        /// well: it is a diagnostic banner, and here it would be the first thing in the shot.
        ///
        /// The text goes through the same local-write path the self-test and the shell-failure
        /// notice use, so it is parsed as VT and comes out colored, and the buffer's version
        /// bump is what gets it drawn. The blink timer is started exactly as Start does it, so
        /// the demo shell has a live cursor sitting at its prompt.
        /// </remarks>
        public void StartDemo(string canned)
        {
            // Held rather than written here. StartDemo runs while the tab is still being built,
            // which is before WPF has measured this control: ActualWidth is 0, so ApplySize
            // makes the buffer one column by one row, and feeding it a full session scrolls the
            // whole thing into scrollback and draws an empty terminal. A real shell never hits
            // this because its output arrives on the pump AFTER layout. ApplySize flushes this
            // as soon as the control has a genuine size.
            _demoPending = canned;
            ApplySize();

            _blink = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(530) };
            _blink.Tick += (_, _) =>
            {
                if (!_buf.CursorBlink) { _cursorOn = true; return; }
                _cursorOn = !_cursorOn;
                InvalidateVisual();
            };
            _blink.Start();
        }

        internal int ProcessOutput()
        {
            int consumed = 0;
            bool any = false;
            var clock = Stopwatch.StartNew();
            while (consumed < OutputDispatchBudget && (consumed == 0 || clock.ElapsedMilliseconds < 8))
            {
                byte[] chunk;
                lock (_gate)
                {
                    if (_closing || _incoming.Count == 0) break;
                    chunk = _incoming.Dequeue();
                }
                try { _parser.Feed(chunk, chunk.Length); }
                finally
                {
                    lock (_gate)
                    {
                        _pendingOutputBytes -= chunk.Length;
                        Monitor.PulseAll(_gate);
                    }
                }
                consumed += chunk.Length;
                any = true;
            }
            if (any) _scroll = 0;               // new output jumps back to the bottom
            if (any) QueueAutomationChange(text: true, selection: true);
            if (_buf.Version != _drawnVersion) InvalidateVisual();
            return consumed;
        }

        /// <summary>Writes lines of KillerShell's own, without sending them to the shell.</summary>
        // The language decides which way they read, not their first word: that can be a server's name.
        private void WriteLocal(string s) => WriteLocal(s, LayoutDirection.Current == FlowDirection.RightToLeft);

        private void WriteLocal(string s, bool rightToLeft)
        {
            try
            {
                for (int at = 0, end; at < s.Length; at = end)
                {
                    end = s.IndexOf('\n', at) + 1;
                    if (end == 0) end = s.Length;
                    string line = s.Substring(at, end - at);
                    _buf.Way = WayOf(line, rightToLeft);
                    Show(line);
                }
            }
            finally { _buf.Way = LineWay.Cells; }
        }

        // Letters that join or change beside each other can't be drawn one by one: Arabic and Hebrew, and from Hindi and Bengali
        // to Burmese.
        private static LineWay WayOf(string line, bool rightToLeft)
        {
            foreach (char c in line)
                if (c is >= '\u0590' and <= '\u109F') return rightToLeft ? LineWay.RightToLeft : LineWay.LeftToRight;
            return LineWay.Cells;
        }

        /// <summary>Feed text to our own parser as if a program had written it.</summary>
        private void Show(string s)
        {
            var b = Encoding.UTF8.GetBytes(s);
            _parser.Feed(b, b.Length);
            QueueAutomationChange(text: true, selection: true);
            InvalidateVisual();
        }

        // Where the shell stands, by its prompt's own report. An Enter typed while something runs gets a prompt later, so those are
        // counted. But a script or a Linux program may have taken it for itself, and then the count never comes out. So a prompt
        // that came early also counts when the cursor's line begins the way the last sure prompt did.
        private bool _atPrompt, _maybeAtPrompt;
        private int _ahead;
        private string _promptStart = string.Empty;

        private bool AtPrompt => _atPrompt || _maybeAtPrompt && !_buf.AltScreen && _promptStart.Length > 0
            && CursorLine().StartsWith(_promptStart, StringComparison.Ordinal);

        private string CursorLine() => TextOf(_buf.LineAt(_buf.ScrollbackCount + _buf.CursorRow));

        private void Entered(string s)
        {
            if (s.IndexOf('\r') < 0 || s.StartsWith(Csi + "200~", StringComparison.Ordinal)) return;
            if (_atPrompt)
            {
                string line = CursorLine();
                _promptStart = line.Substring(0, Math.Min(line.Length, line.Length - line.TrimStart().Length + 2));
            }
            if (AtPrompt) _ahead = 0;
            else if (Running(string.Empty) is not { Length: > 0 }) _ahead++;   // a program that Windows sees takes it for itself
            _atPrompt = _maybeAtPrompt = false;
        }

        private void Prompted()
        {
            if (_ahead > 0) (_ahead, _maybeAtPrompt) = (_ahead - 1, true);
            else _atPrompt = true;
        }

        private System.Collections.Generic.IReadOnlyList<string> Programs() => _pty is ConPtySession own ? TerminalWork.Programs(own.ProcessId) : [];

        /// <summary>What closing this terminal would end besides an idle shell: its name, or an empty text when something seems to
        /// run and can't be named. Null when there is nothing.</summary>
        internal string? Running(string shell)
        {
            if (_pty == null || _pty.HasExited) return null;
            try { return TerminalWork.Running(ShellKind, shell, AtPrompt, CursorLine(), Programs()); }
            catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { return string.Empty; }
        }

        private static string TextOf(Cell[] line)
        {
            var text = new StringBuilder(line.Length);
            foreach (var cell in line) text.Append(cell.Ch is 0 or (>= 0xD800 and <= 0xDFFF) ? " " : char.ConvertFromUtf32(cell.Ch));
            return text.ToString();
        }

        public void Send(string s)
        {
            if (_pty == null || _pty.HasExited || string.IsNullOrEmpty(s)) return;
            Entered(s);
            if (_input != null && !_input.TrySend(s))
                WriteLocal("\r\n" + MainWindow.LocStatic("Str_Term_InputBusy") + "\r\n");
        }

        /// <summary>
        /// Types a command into a fresh shell without running it. It is sent on the first prompt report, a short
        /// settle after the first title for a shell that reports no directory, or after the timeout, so cmd and a
        /// shell without the prompt script still get it. A terminal whose shell ends or that is closed first drops it.
        /// </summary>
        internal void Stage(string command, bool reportsDirectory)
        {
            _staged?.Dispose();
            _staged = new StagedInput(_buf, command, text => Dispatcher.BeginInvoke(new Action(() => Send(text))),
                TimeSpan.FromSeconds(3), reportsDirectory);
        }

        public void Close()
        {
            _staged?.Dispose();
            _automationEvents?.Stop();
            _waiting = false;
            lock (_gate)
            {
                _closing = true;
                _incoming.Clear();
                _pendingOutputBytes = 0;
                Monitor.PulseAll(_gate);
            }
            LetGo();
            PastedPicture.Forget(_pictures);
        }

        // ═══════════════════════════════════════════════════════════
        //  SIZE
        // ═══════════════════════════════════════════════════════════
        protected override void OnRenderSizeChanged(SizeChangedInfo info)
        {
            base.OnRenderSizeChanged(info);

            // The cell metrics are snapped to whole DEVICE pixels (LoadFont), so they are only
            // correct for the DPI they were computed at - and the first LoadFont runs from the
            // constructor, before this control has ever been measured and while pixelsPerDip is
            // still its 1.0 default. Re-snapping whenever the DPI actually changes is what makes
            // the text crisp on a high-DPI monitor and after a drag to a monitor with different
            // scaling, rather than only on a 96 DPI display.
            FitGridTo(VisualTreeHelper.GetDpi(this).PixelsPerDip);
            ApplySize();
        }

        /// <summary>A move to a monitor with another scale leaves this control's size in DIPs alone, so
        /// OnRenderSizeChanged may never run for it.</summary>
        protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
        {
            base.OnDpiChanged(oldDpi, newDpi);
            FitGridTo(newDpi.PixelsPerDip);
            ApplySize();
            InvalidateVisual();
        }

        private void FitGridTo(double pixelsPerDip)
        {
            if (Math.Abs(pixelsPerDip - _pixelsPerDip) <= 0.0001) return;
            _pixelsPerDip = (float)pixelsPerDip;
            LoadFont();
        }

        private void ApplySize()
        {
            if (_cellW <= 0 || _cellH <= 0) return;

            // A newly created tab has not been measured yet. Keep the constructor's 80x25
            // startup buffer until WPF gives the control a real size: a warm PowerShell can
            // emit its first prompt before that first measure, and shrinking the buffer to 1x1
            // here pushes the entire prompt into scrollback. The PTY remains alive and accepts
            // input, which is why the tab then looks blank except for its cursor.
            if (ActualWidth <= LeftInset || ActualHeight <= TopInset) return;

            int cols = Math.Max(1, (int)(Math.Max(0, ActualWidth - LeftInset) / _cellW));
            int rows = Math.Max(1, (int)((ActualHeight - TopInset) / _cellH));

            if (cols != _buf.Cols || rows != _buf.Rows)
            {
                _buf.Resize(cols, rows);
                QueueAutomationChange(text: true, selection: true);
                _pty?.Resize((short)cols, (short)rows);
                InvalidateVisual();
            }

            FlushDemo(cols, rows);
        }

        /// <summary>
        /// Writes --demo's canned session once the control is actually big enough to hold it.
        /// </summary>
        /// <remarks>
        /// The size test is not paranoia. Before WPF measures this control ActualWidth is 0, so
        /// the arithmetic above clamps to a 1x1 buffer, and a session written into that is gone
        /// - every line scrolls into scrollback a single column wide. Waiting for a plausible
        /// terminal shape means the first frame a reader ever sees is the finished session.
        /// </remarks>
        private void FlushDemo(int cols, int rows)
        {
            if (_demoPending == null || cols < 20 || rows < 5) return;

            string canned = _demoPending;
            _demoPending = null;      // cleared first: Show can re-enter through layout
            Show(canned);
        }

        // ═══════════════════════════════════════════════════════════
        //  RENDER
        // ═══════════════════════════════════════════════════════════
        protected override void OnRender(DrawingContext dc)
        {
            _drawnVersion = _buf.Version;

            var rect = new Rect(0, 0, ActualWidth, ActualHeight);
            // Trash Polka: the default screen leaves its fill off so the pane ink behind it (FilePane.xaml TerminalInk)
            // shows in every blank cell. The LCD skin keeps its own phosphor black.
            if (!ShowsScreenInk)
            {
                var bg = new SolidColorBrush(_palette.Background);
                bg.Freeze();
                dc.DrawRectangle(bg, null, rect);
            }

            // Grain sits on the background only, the same as every other pane surface in the
            // app - drawn here rather than as a separate Border, because this control fills its
            // whole rect opaquely itself (the line above), so nothing behind it could ever show
            // through. Glyphs are drawn after this and land on top, so the texture never covers
            // the writing (2026-08-03 - a prior fix removed grain from here entirely
            // instead of moving it into the paint, which left the terminal with no texture at
            // all rather than texture only where there is no text).
            if (TryFindResource("GrainTileBrush") is Brush grain)
            {
                double opacity = TryFindResource("GrainOpacity") is double d ? d : 0.2;
                dc.PushOpacity(opacity);
                dc.DrawRectangle(grain, null, rect);
                dc.Pop();
            }

            if (_glyphs == null) return;

            int first = Math.Max(0, _buf.ScrollbackCount - _scroll);

            // The edge cues every kit list and the editor wear (Controls.xaml ScrollTopCue, FilePane.xaml.cs
            // SyncScrollChrome): with lines past an edge, the text dissolves into it and a shadow sits over it.
            // Above means scrollback above the first visible row; below means scrolled back off the live screen.
            // EdgeFadeOpacity is 0 on 98SE, which has neither.
            double edge = TryFindResource("EdgeFadeOpacity") is double e ? e : 1.0;
            // Above counts only rows with something on them: a fresh tab's blank pushed-up rows get no shadow.
            double topCue = first > 0 && _buf.HasTextAbove(first) ? edge * Math.Min(1, first * _cellH / 30.0) : 0;
            double bottomCue = _scroll > 0 ? edge * Math.Min(1, _scroll * _cellH / 34.0) : 0;
            var fade = topCue > 0 || bottomCue > 0 ? EdgeFade(ActualHeight, topCue, bottomCue) : null;
            if (fade != null) dc.PushOpacityMask(fade);
            dc.PushTransform(new TranslateTransform(LeftInset, TopInset));

            for (int r = 0; r < _buf.Rows; r++)
            {
                var line = _buf.LineAt(first + r);
                double y = r * _cellH;
                DrawBackgrounds(dc, line, y);
                DrawGlyphs(dc, line, y);
            }

            DrawSelection(dc, first);   // TerminalSelection.cs
            DrawCursor(dc);
            dc.Pop();
            if (fade != null) dc.Pop();

            if (_palette.Scanlines) DrawScanlines(dc);
            // The text fades by the same amount on every theme; only the shadow is gentler on Light.
            double shade = TryFindResource("EdgeShadowOpacity") is double s ? s : 1.0;
            DrawEdgeShadows(dc, rect, topCue * shade, bottomCue * shade);
        }

        // The kit's ScrollTopCue gradient, which Controls.xaml writes inline rather than as a resource.
        private static readonly Brush TopCueBrush = FrozenCue(new LinearGradientBrush(new GradientStopCollection
        {
            new GradientStop(Color.FromArgb(0x80, 0, 0, 0), 0),
            new GradientStop(Color.FromArgb(0x38, 0, 0, 0), 0.35),
            new GradientStop(Color.FromArgb(0x00, 0, 0, 0), 1),
        }, new Point(0, 0), new Point(0, 1)));

        private static Brush FrozenCue(Brush brush) { brush.Freeze(); return brush; }

        /// <summary>The text's opacity down the screen: solid in the middle, dissolving over the last 30px at the top
        /// and 34px at the bottom, the editor's own ramps (FilePane.xaml.cs BuildVerticalFade).</summary>
        private static Brush EdgeFade(double height, double top, double bottom)
        {
            double O(double px) => Math.Min(1, Math.Max(0, px / Math.Max(1, height)));
            Color A(double strength) => Color.FromArgb((byte)Math.Round(255 * (1 - Math.Min(1, Math.Max(0, strength)))), 0, 0, 0);
            var brush = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(0, 1) };
            brush.GradientStops.Add(new GradientStop(A(top), 0));
            brush.GradientStops.Add(new GradientStop(A(top * 0.35), O(11)));
            brush.GradientStops.Add(new GradientStop(Colors.Black, O(30)));
            brush.GradientStops.Add(new GradientStop(Colors.Black, O(height - 34)));
            brush.GradientStops.Add(new GradientStop(A(bottom * 0.35), O(height - 12)));
            brush.GradientStops.Add(new GradientStop(A(bottom), 1));
            brush.Freeze();
            return brush;
        }

        /// <summary>The shadow over each edge with lines past it: the kit's 24px top and 28px bottom cues.</summary>
        private void DrawEdgeShadows(DrawingContext dc, Rect rect, double top, double bottom)
        {
            if (top > 0)
            {
                dc.PushOpacity(top);
                dc.DrawRectangle(TopCueBrush, null, new Rect(0, 0, rect.Width, Math.Min(24, rect.Height)));
                dc.Pop();
            }
            if (bottom > 0 && TryFindResource("ScrollBottomCueBrush") is Brush cue)
            {
                double h = Math.Min(28, rect.Height);
                dc.PushOpacity(bottom);
                dc.DrawRectangle(cue, null, new Rect(0, rect.Height - h, rect.Width, h));
                dc.Pop();
            }
        }

        private void DrawBackgrounds(DrawingContext dc, Cell[] line, double y)
        {
            int c = 0;
            while (c < line.Length)
            {
                var color = CellBg(line[c]);
                int start = c;
                while (c < line.Length && CellBg(line[c]) == color) c++;
                if (color != _palette.Background)
                {
                    var b = new SolidColorBrush(color);
                    b.Freeze();
                    dc.DrawRectangle(b, null,
                        new Rect(start * _cellW, y, (c - start) * _cellW, _cellH));
                }
            }
        }

        private Color CellBg(Cell cell)
        {
            bool inv = (cell.Flags & CellFlags.Inverse) != 0;
            return _palette.Resolve(inv ? cell.Fg : cell.Bg, !inv);
        }

        private Color CellFg(Cell cell)
        {
            if ((cell.Flags & CellFlags.Hidden) != 0) return CellBg(cell);
            bool inv = (cell.Flags & CellFlags.Inverse) != 0;
            var fg = _palette.Resolve(inv ? cell.Bg : cell.Fg, inv);

            // Corrected against THIS cell's background, not against the pane: a cell with an
            // explicit SGR background is its own little surface, and blue-on-blue inside a
            // highlighted run is just as unreadable as blue-on-blue over the theme.
            return _palette.Readable(fg, CellBg(cell), cell.Ch);
        }

        /// <summary>Opacity of faint (SGR 2) text: low enough that an inline prediction is
        /// obviously not typed text, high enough to still read.</summary>
        private const byte FaintAlpha = 0x66;

        private void DrawGlyphs(DrawingContext dc, Cell[] line, double y)
        {
            var gt = _glyphs!;
            int c = 0;
            while (c < line.Length)
            {
                if (line[c].Way != LineWay.Cells) { c = DrawAsText(dc, line, c, y); continue; }
                if (line[c].Ch == 0 || (line[c].Ch == ' ' && line[c].Combining == null)) { c++; continue; }

                var fg = CellFg(line[c]);
                var flags = line[c].Flags;
                int start = c;
                if (line[c].Combining != null)
                {
                    bool dim = (flags & CellFlags.Faint) != 0;
                    var ink = new SolidColorBrush(dim ? Color.FromArgb(FaintAlpha, fg.R, fg.G, fg.B) : fg);
                    ink.Freeze();
                    double clusterX = c * _cellW, width = Math.Max(1, (int)line[c].Width) * _cellW;
                    DrawCombined(dc, line[c], clusterX, y, ink);
                    if ((flags & CellFlags.Underline) != 0)
                        dc.DrawRectangle(ink, null, new Rect(clusterX, y + _baseline + 1.5, width, 1));
                    if ((flags & CellFlags.Strike) != 0)
                        dc.DrawRectangle(ink, null, new Rect(clusterX, y + _baseline * 0.65, width, 1));
                    c += Math.Max(1, (int)line[c].Width);
                    continue;
                }

                // Which face this run is drawn from. A GlyphRun carries exactly ONE typeface, so
                // a cell that has to come from the bundled fallback breaks the run.
                var face = FaceFor(gt, line[c].Ch);
                bool viaFallback = !ReferenceEquals(face, gt);

                var indices = new List<ushort>();
                var widths = new List<double>();

                while (c < line.Length && line[c].Ch != 0 && line[c].Ch != ' '
                       && !line[c].IsContinuation && line[c].Combining == null
                       && CellFg(line[c]) == fg && line[c].Flags == flags
                       && ReferenceEquals(FaceFor(gt, line[c].Ch), face)
                       // A fallback cell is taken ONE at a time: it is drawn inside a horizontal
                       // scale anchored at the run's origin, and that transform would misplace
                       // every cell after the first.
                       && (indices.Count == 0 || !viaFallback))
                {
                    // A codepoint neither face has becomes a box rather than vanishing silently,
                    // which is how you notice a missing font.
                    int cp = line[c].Ch;
                    if (!face.CharacterToGlyphMap.TryGetValue(cp, out ushort gi))
                        face.CharacterToGlyphMap.TryGetValue(0x25A1, out gi);

                    indices.Add(gi);
                    int columns = Math.Max(1, (int)line[c].Width);
                    widths.Add(columns * _cellW);
                    c += columns;
                }

                if (indices.Count == 0) continue;

                double x = start * _cellW;

                // Faint (SGR 2) is how PSReadLine draws its inline prediction, and that text has
                // to read as a suggestion rather than as something already typed. CellFg has
                // already lifted the color to full contrast, so faint is applied here, after it,
                // and strongly enough that it never passes for typed text.
                bool faint = (flags & CellFlags.Faint) != 0;
                var brush = new SolidColorBrush(faint ? Color.FromArgb(FaintAlpha, fg.R, fg.G, fg.B) : fg);
                brush.Freeze();

                // Stretch a BUNDLED-fallback glyph out to the chosen font's cell width, anchored
                // at this cell's own left edge so nothing downstream of it moves. Only the
                // bundled face: _fallbackScale was measured against ITS advance, and a system-
                // fallback glyph drawn through it would come out the wrong width. System faces
                // draw unscaled on the cell advance instead.
                bool stretch = ReferenceEquals(face, _fallback) && Math.Abs(_fallbackScale - 1) > 0.005;
                if (stretch) dc.PushTransform(new ScaleTransform(_fallbackScale, 1, x, 0));

                // Phosphor bleed: the same run again, translucent and a hair low, UNDER the
                // crisp one. Not a blur effect - a bitmap effect over text destroys ClearType,
                // which is the family rule, and an offset copy reads as bleed anyway.
                if (_palette.Glow > 0)
                {
                    // Faint text bleeds faintly too, or the glow alone would bring it back up.
                    double glowAlpha = 70 * _palette.Glow * (faint ? FaintAlpha / 255.0 : 1);
                    var glow = new SolidColorBrush(
                        Color.FromArgb((byte)glowAlpha, fg.R, fg.G, fg.B));
                    glow.Freeze();
                    var under = MakeRun(face, indices, widths, new Point(x, y + _baseline + 0.7));
                    if (under != null) dc.DrawGlyphRun(glow, under);
                }

                var run = MakeRun(face, indices, widths, new Point(x, y + _baseline));
                if (run != null) dc.DrawGlyphRun(brush, run);

                if (stretch) dc.Pop();

                double w = (c - start) * _cellW;
                if ((flags & CellFlags.Underline) != 0)
                    dc.DrawRectangle(brush, null, new Rect(x, y + _baseline + 1.5, w, 1));
                if ((flags & CellFlags.Strike) != 0)
                    dc.DrawRectangle(brush, null, new Rect(x, y + _baseline * 0.65, w, 1));
            }
        }

        /// <summary>
        /// The face <paramref name="cp"/> is drawn from: the chosen one, the bundled fallback
        /// when the chosen one has no glyph for it, or a SYSTEM face when neither does.
        /// </summary>
        /// <remarks>
        /// Returns the primary for a codepoint NO face has, so the box-drawing substitution
        /// in the caller happens against the font the rest of the line is in.
        /// </remarks>
        private GlyphTypeface FaceFor(GlyphTypeface primary, int cp)
        {
            if (primary.CharacterToGlyphMap.ContainsKey(cp)) return primary;
            if (_fallback != null && _fallback.CharacterToGlyphMap.ContainsKey(cp)) return _fallback;
            return SystemFaceFor(cp) ?? primary;
        }

        private void DrawCombined(DrawingContext dc, Cell cell, double x, double y, Brush ink)
        {
            double width = Math.Max(1, (int)cell.Width) * _cellW;
            dc.PushClip(new RectangleGeometry(new Rect(x, y, width, _cellH)));
            DrawText(dc, cell.Text, FlowDirection.LeftToRight, x, y, width, ink);
            dc.Pop();
        }

        /// <summary>Draws the part of a line of KillerShell's own that is in this row as one text (LineWay), so its letters join and
        /// stand in reading order. It begins where its first cell does, like any line.</summary>
        /// <returns>The cell after it.</returns>
        private int DrawAsText(DrawingContext dc, Cell[] line, int start, double y)
        {
            var way = line[start].Way;
            int next = start;
            while (next < line.Length && line[next].Way == way) next++;
            int end = next;
            while (start < end && line[start].Ch == ' ') start++;
            while (end > start && line[end - 1].Ch == ' ') end--;
            if (start == end) return next;

            // It may need more room than its cells, and has the rest of the row when nothing else is there.
            int room = next;
            while (room < line.Length && line[room].Ch == 0) room++;
            if (room < line.Length) room = end;
            room = Math.Max(start + 1, Math.Min(room, _buf.Cols));   // a row above the screen is as long as the window was wide then

            var text = new StringBuilder();
            for (int c = start; c < end; c++) text.Append(line[c].Text);
            // The whole line is written in one go, so its first cell has the looks of all of them.
            var fg = CellFg(line[start]);
            byte strength = (line[start].Flags & CellFlags.Faint) != 0 ? FaintAlpha : (byte)0xFF;
            double x = start * _cellW, width = (room - start) * _cellW;
            if (_palette.Glow > 0) Draw(y + 0.7, (byte)(70 * _palette.Glow * strength / 255));
            Draw(y, strength);
            return next;

            void Draw(double top, byte alpha)
            {
                var ink = new SolidColorBrush(Color.FromArgb(alpha, fg.R, fg.G, fg.B));
                ink.Freeze();
                DrawText(dc, text.ToString(), way == LineWay.RightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight, x, top, width, ink);
            }
        }

        /// <summary>Draws a text from this left edge, narrowed when it's wider than its room.</summary>
        private void DrawText(DrawingContext dc, string words, FlowDirection way, double x, double y, double width, Brush ink)
        {
            if (_typeface == null) return;
            var text = new FormattedText(words, CultureInfo.InvariantCulture, way, _typeface, _fontSize, ink, _pixelsPerDip);
            double own = text.WidthIncludingTrailingWhitespace;
            dc.PushTransform(new ScaleTransform(own > width ? width / own : 1, 1, x, 0));
            // A text that reads right to left is placed by its right edge.
            dc.DrawText(text, new Point(way == FlowDirection.RightToLeft ? x + own : x, y + _baseline - text.Baseline));
            dc.Pop();
        }

        // ── System font fallback ─────────────────────────────────
        // DrawGlyphRun has none of DrawText's automatic font linking, so before this existed a
        // codepoint outside the chosen face and the bundled twenty-six rendered as a box - a
        // prompt whose Nerd-Font icons are not in the chosen font came out as a row of them.
        // Resolved per CODEPOINT, once per process, cached forever (null too - "nothing
        // installed can draw this" is just as cacheable), shared by every open terminal.
        private static readonly Dictionary<int, GlyphTypeface?> _sysFaceCache = [];

        private static GlyphTypeface? SystemFaceFor(int cp)
        {
            lock (_sysFaceCache)
                if (_sysFaceCache.TryGetValue(cp, out var cached)) return cached;

            GlyphTypeface? found = null;
            try
            {
                if (cp is >= 0xE000 and <= 0xF8FF)
                {
                    // Private Use Area: the art is font-SPECIFIC, so only a Nerd Font is
                    // correct for a Nerd Font icon - resolving these against Segoe MDL2 or
                    // any other PUA-carrying face would draw a real glyph with the WRONG
                    // meaning, which is worse than a box. Scan installed families for the
                    // Nerd Font naming conventions only.
                    foreach (var fam in Fonts.SystemFontFamilies)
                    {
                        string name = fam.Source ?? string.Empty;
                        if (name.IndexOf("Nerd Font", StringComparison.OrdinalIgnoreCase) < 0
                            && name.IndexOf("NerdFont", StringComparison.OrdinalIgnoreCase) < 0
                            && !name.EndsWith(" NF", StringComparison.OrdinalIgnoreCase)) continue;
                        if (TryFaceFor(fam, cp, out found)) break;
                    }
                }
                else
                {
                    // Ordinary symbols (arrows, dingbats, emoji, CJK, ...): the Segoe trio
                    // covers nearly everything cheaply; a one-time full scan is the long tail.
                    foreach (var name in new[] { "Segoe UI Symbol", "Segoe UI Emoji", "Segoe UI" })
                        if (TryFaceFor(new FontFamily(name), cp, out found)) break;

                    if (found == null)
                        foreach (var fam in Fonts.SystemFontFamilies)
                            if (TryFaceFor(fam, cp, out found)) break;
                }
            }
            catch { found = null; }

            lock (_sysFaceCache) _sysFaceCache[cp] = found;
            return found;
        }

        private static bool TryFaceFor(FontFamily fam, int cp, out GlyphTypeface? face)
        {
            face = null;
            try
            {
                var tf = new Typeface(fam, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal);
                if (tf.TryGetGlyphTypeface(out var gt) && gt.CharacterToGlyphMap.ContainsKey(cp))
                {
                    face = gt;
                    return true;
                }
            }
            catch { /* a face that will not resolve is just not a candidate */ }
            return false;
        }

        /// <summary>
        /// The pixelsPerDip overload on purpose: the older constructor is obsolete from 4.6.2
        /// on, and this project builds warning free.
        /// </summary>
        private GlyphRun? MakeRun(GlyphTypeface gt, IList<ushort> indices, IList<double> widths, Point origin)
        {
            try
            {
                return new GlyphRun(gt, 0, false, _fontSize, _pixelsPerDip, indices, origin,
                                    widths, null, null, null, null, null, null);
            }
            catch { return null; }   // a face that refuses a run must not take the pane down
        }

        private void DrawCursor(DrawingContext dc)
        {
            if (!_buf.CursorVisible || !_cursorOn || _scroll != 0 || !IsKeyboardFocusWithin) return;

            var line = _buf.LineAt(_buf.ScrollbackCount + _buf.CursorRow);
            int column = _buf.CursorCol;
            if (line[column].IsContinuation) column--;
            var cell = line[column];
            double width = Math.Max(1, (int)cell.Width) * _cellW;
            double x = column * _cellW;
            double y = _buf.CursorRow * _cellH;
            var b = new SolidColorBrush(_palette.Cursor);
            b.Freeze();

            switch (_buf.CursorShape)
            {
                case 1: dc.DrawRectangle(b, null, new Rect(x, y + _cellH - 2, width, 2)); break;
                case 2: dc.DrawRectangle(b, null, new Rect(x, y, 2, _cellH)); break;
                default:
                    dc.DrawRectangle(b, null, new Rect(x, y, width, _cellH));

                    // Repaint the glyph underneath in the background color, so a block cursor
                    // does not hide the character it is sitting on. Through FaceFor, so a
                    // fallback-drawn glyph (a prompt icon, exactly where the cursor usually
                    // sits) gets the same treatment as one from the chosen face.
                    // In a line drawn as a text another letter may stand there.
                    if (cell.Ch != 0 && (cell.Ch != ' ' || cell.Combining != null) && cell.Way == LineWay.Cells && _glyphs != null)
                    {
                        var hole = new SolidColorBrush(_palette.Background);
                        hole.Freeze();
                        if (cell.Combining != null) { DrawCombined(dc, cell, x, y, hole); break; }
                        var face = FaceFor(_glyphs, cell.Ch);
                        if (face.CharacterToGlyphMap.TryGetValue(cell.Ch, out ushort gi))
                        {
                            var run = MakeRun(face, [gi], [width], new Point(x, y + _baseline));
                            if (run != null) dc.DrawGlyphRun(hole, run);
                        }
                    }
                    break;
            }
        }

        // Every other device pixel, at low alpha. Drawn last so it lies OVER the glyphs, which
        // is what makes it read as a screen rather than as a texture behind the text.
        private void DrawScanlines(DrawingContext dc)
        {
            var b = new SolidColorBrush(Color.FromArgb(0x30, 0, 0, 0));
            b.Freeze();
            for (double y = 0; y < ActualHeight; y += 2)
                dc.DrawRectangle(b, null, new Rect(0, y, ActualWidth, 1));
        }

        // ═══════════════════════════════════════════════════════════
        //  SCROLLBACK
        // ═══════════════════════════════════════════════════════════
        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            // Ctrl+wheel resizes the text, as it does in Windows Terminal and every browser.
            // The status line shows the resulting percentage (AppScale.ShowTerminalTextSize).
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0)
            {
                SetFontSize(_fontSize + (e.Delta > 0 ? 1 : -1));
                e.Handled = true;
                return;
            }

            // The alternate screen has no scrollback of its own, so the wheel belongs to the
            // application running in it (less, vim) rather than to us.
            if (_buf.AltScreen)
            {
                string arrow = Csi + (e.Delta > 0 ? "A" : "B");
                Send(arrow + arrow + arrow);
                e.Handled = true;
                return;
            }

            int lines = Math.Max(1, SystemParameters.WheelScrollLines);
            _scroll = Math.Max(0, Math.Min(_buf.ScrollbackCount,
                                           _scroll + (e.Delta > 0 ? lines : -lines)));
            InvalidateVisual();
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus();

            // Middle-click pastes, the way it does in a terminal everywhere else.
            if (e.ChangedButton == MouseButton.Middle) { Paste(); e.Handled = true; return; }

            if (e.ChangedButton == MouseButton.Left && !_hasSelection) ClearSelection();
            SelectionMouseDown(e);           // TerminalSelection.cs
            QueueAutomationChange(selection: true);
            base.OnMouseDown(e);
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            SelectionMouseMove(e);
            QueueAutomationChange(selection: true);
            base.OnMouseMove(e);
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            SelectionMouseUp();
            QueueAutomationChange(selection: true);
            base.OnMouseUp(e);
        }

        // ═══════════════════════════════════════════════════════════
        //  KEYBOARD
        // ═══════════════════════════════════════════════════════════
        protected override void OnTextInput(TextCompositionEventArgs e)
        {
            if (string.IsNullOrEmpty(e.Text)) return;

            // Control characters arrive through OnPreviewKeyDown, where the modifier is still
            // visible; letting them through here as well would send everything twice.
            if (e.Text.Length == 1 && e.Text[0] < 0x20) return;

            Send(e.Text);
            _scroll = 0;
            e.Handled = true;
        }

        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            var mods = Keyboard.Modifiers;
            bool ctrl = (mods & ModifierKeys.Control) != 0;
            bool shift = (mods & ModifierKeys.Shift) != 0;
            bool alt = (mods & ModifierKeys.Alt) != 0;

            if (BelongsToWindow(key, alt)) return;
            if (HandleTerminalChord(key, ctrl, shift, alt)) { e.Handled = true; return; }

            // Ctrl+C copies WHEN THERE IS A SELECTION and interrupts otherwise, which is what
            // Windows Terminal does. Copy returning false is what makes the fall-through work,
            // so a runaway command is still killable with the chord everyone reaches for.
            if (ctrl && !shift && !alt && key == Key.C && CopySelection())
            {
                ClearSelection();
                e.Handled = true;
                return;
            }

            if (EnterAgain(key, mods, e.IsRepeat)) { e.Handled = true; return; }

            string? seq = Encode(key, ctrl, shift, alt);
            if (seq == null) return;

            // Typing dismisses a selection, the way it does in an editor.
            ClearSelection();
            Send(seq);
            _scroll = 0;
            e.Handled = true;
        }

        protected override void OnPreviewKeyUp(KeyEventArgs e)
        {
            var key = e.Key == Key.System ? e.SystemKey : e.Key;
            if (key == Key.Apps && Keyboard.Modifiers == ModifierKeys.None)
            {
                ShowMenu(keyboard: true);
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyUp(e);
        }

        /// <summary>
        /// Chords Windows itself acts on, which the terminal must leave unhandled so the window
        /// receives them. Alt chords are unwrapped from Key.System so Alt+letter reaches the
        /// shell as Meta, and without this Alt+F4 was encoded as F4 and marked handled: the
        /// shell got a stray F4 and the window never closed. Alt+Space needs no entry here,
        /// because Encode has nothing for it.
        /// </summary>
        internal static bool BelongsToWindow(Key key, bool alt) => alt && key == Key.F4;

        /// <summary>
        /// The TERMINAL's own chords, taken from Windows Terminal's defaults so a hand trained
        /// there arrives expecting them. Everything here acts on the view - clipboard, zoom,
        /// scrollback - and none of it is sent to the shell.
        /// </summary>
        /// <remarks>
        /// PSReadLine's bindings are deliberately NOT in this list. Ctrl+A, Ctrl+E, Ctrl+R,
        /// Alt+F, Ctrl+Left and the rest belong to the shell and are already handled by
        /// encoding them faithfully and getting out of the way. Implementing them here would
        /// mean reimplementing a line editor that is already running.
        /// </remarks>
        private bool HandleTerminalChord(Key key, bool ctrl, bool shift, bool alt)
        {
            if (alt) return false;

            if (ctrl && shift)
            {
                switch (key)
                {
                    case Key.C: CopySelection(); ClearSelection(); return true;
                    case Key.V: Paste(); return true;
                    case Key.A: SelectAll(); return true;

                    // Scroll the view without disturbing the command line.
                    case Key.Up:       ScrollBy(1); return true;
                    case Key.Down:     ScrollBy(-1); return true;
                    case Key.PageUp:   ScrollBy(_buf.Rows); return true;
                    case Key.PageDown: ScrollBy(-_buf.Rows); return true;
                    case Key.Home:     ScrollTo(_buf.ScrollbackCount); return true;
                    case Key.End:      ScrollTo(0); return true;
                }
                return false;
            }

            if (ctrl)
            {
                switch (key)
                {
                    // Both the main row and the numpad, because a keyboard has two of each and
                    // OemPlus is what the unshifted "+" key reports.
                    case Key.OemPlus: case Key.Add:       SetFontSize(_fontSize + 1); return true;
                    case Key.OemMinus: case Key.Subtract: SetFontSize(_fontSize - 1); return true;
                    case Key.D0: case Key.NumPad0:        SetFontSize(13); return true;

                    // Bare Ctrl+V pastes, same as Windows Terminal. Without this case it fell
                    // through to Encode()'s generic Ctrl+letter handling below, which sends the
                    // raw C0 control byte (SYN, 0x16) to the shell instead of the clipboard -
                    // a no-op in cmd.exe and unreliable in PowerShell. Ctrl+Shift+V and
                    // Shift+Insert above already do this; this just gives the unshifted chord
                    // the same treatment instead of leaving it as the only common paste
                    // shortcut that silently did nothing.
                    case Key.V: Paste(); return true;
                }
            }

            if (shift && key == Key.Insert) { Paste(); return true; }

            return false;
        }

        private void ScrollBy(int lines) => ScrollTo(_scroll + lines);

        private void ScrollTo(int lines)
        {
            _scroll = Math.Max(0, Math.Min(_buf.ScrollbackCount, lines));
            InvalidateVisual();
        }

        /// <summary>What the Space key sends: NUL for Ctrl+Space, nothing for any other chord
        /// here (a plain Space is text and reaches the shell through TextInput).</summary>
        internal static string? SpaceBytes(bool ctrl, bool alt) => ctrl && !alt ? Nul : null;

        internal string? Encode(Key key, bool ctrl, bool shift, bool alt)
        {
            // Arrows and Home/End change form when the shell asks for application mode, which
            // PSReadLine does. Getting this wrong is why arrow keys print gibberish. A MODIFIED
            // arrow is always CSI form regardless, with the modifier as a parameter.
            int mod = 1 + (shift ? 1 : 0) + (alt ? 2 : 0) + (ctrl ? 4 : 0);

            // TWO parameter forms, and mixing them up is the classic bug here. A cursor key
            // takes CSI 1;5D - the leading 1 is not optional, and CSI ;5D is simply malformed,
            // which is what breaks Ctrl+Left word navigation in PSReadLine. A tilde key takes
            // CSI 3;5~, where the number IS the key and the modifier follows it.
            string mArrow = mod > 1 ? "1;" + mod : "";
            string mTilde = mod > 1 ? ";" + mod : "";
            string pre = mod > 1 ? Csi : (_buf.AppCursorKeys ? Esc + "O" : Csi);

            switch (key)
            {
                case Key.Up:    return pre + mArrow + "A";
                case Key.Down:  return pre + mArrow + "B";
                case Key.Right: return pre + mArrow + "C";
                case Key.Left:  return pre + mArrow + "D";
                case Key.Home:  return pre + mArrow + "H";
                case Key.End:   return pre + mArrow + "F";

                case Key.Enter:  return alt ? Esc + "\r" : "\r";
                case Key.Tab:    return shift ? Csi + "Z" : "\t";
                case Key.Escape: return Esc;

                // DEL (0x7F) for Backspace, BS (0x08) for Ctrl+Backspace. This is what xterm and
                // Windows Terminal both send, and the mapping here was the other way round,
                // which is what made a plain Backspace delete a whole WORD (2026-08-09).
                //
                // Why that happens: 0x08 IS Ctrl+H, and conpty translates an incoming 0x08 into
                // a VK_BACK key record with the CONTROL flag set. PSReadLine binds
                // Ctrl+Backspace to BackwardKillWord, so every plain Backspace arrived at the
                // prompt as "delete the previous word". 0x7F arrives as VK_BACK with no
                // modifiers, which is the ordinary delete-one-character binding.
                // If some future shell cannot delete at all with this, that shell wants the BS
                // convention and the fix is a per-profile option, NOT flipping this back - the
                // word-delete is the more damaging failure and PowerShell is the default here.
                case Key.Back:   return ctrl ? Bs : Del;

                case Key.Delete:   return Csi + "3" + mTilde + "~";
                case Key.Insert:   return Csi + "2" + mTilde + "~";
                case Key.PageUp:   return Csi + "5" + mTilde + "~";
                case Key.PageDown: return Csi + "6" + mTilde + "~";

                case Key.F1:  return Esc + "OP";
                case Key.F2:  return Esc + "OQ";
                case Key.F3:  return Esc + "OR";
                case Key.F4:  return Esc + "OS";
                case Key.F5:  return Csi + "15~";
                case Key.F6:  return Csi + "17~";
                case Key.F7:  return Csi + "18~";
                case Key.F8:  return Csi + "19~";
                case Key.F9:  return Csi + "20~";
                case Key.F10: return Csi + "21~";
                case Key.F11: return Csi + "23~";
                case Key.F12: return Csi + "24~";

                case Key.Space: return SpaceBytes(ctrl, alt);
            }

            if (ctrl && !alt && key >= Key.A && key <= Key.Z)
                return ((char)(key - Key.A + 1)).ToString();

            // Alt+letter is escape then the letter, which is how a shell reads Meta.
            if (alt && !ctrl && key >= Key.A && key <= Key.Z)
                return Esc + (char)((shift ? 'A' : 'a') + (key - Key.A));

            return null;
        }

        private readonly Func<IDataObject?> _clipboardRead;
        private readonly System.Collections.Generic.List<string> _pictures = [];   // the files of the ones pasted here (PastedPicture.cs)

        /// <summary>The program this terminal was started with.</summary>
        internal string ShellPath { get; set; } = string.Empty;

        /// <summary>Hears a text's key when something has to be told that isn't the program's business.</summary>
        internal event Action<string>? Notice;

        /// <summary>Gets what is pasted in place of the program. For tests.</summary>
        internal Action<string>? Typed { get; init; }

        internal void Paste()
        {
            if (Typed == null && _pty is not { HasExited: false }) return;
            try
            {
                if (_clipboardRead() is not { } held) return;
                if (held.GetDataPresent(DataFormats.UnicodeText) && held.GetData(DataFormats.UnicodeText) is string { Length: > 0 } text) Put(text);
                else if (PastedPicture.IsIn(held)) PastePicture(held);
            }
            catch (System.Runtime.InteropServices.ExternalException) { /* another app holding the clipboard is not our problem */ }
        }

        private void Put(string text)
        {
            (Typed ?? Send)(PasteBytes(text, _buf.BracketedPaste));
            _scroll = 0;
            if (_told) Notice?.Invoke("Str_Status_Ready");
            _told = false;
        }

        private bool _told;

        private void Tell(string key)
        {
            _told = true;
            Notice?.Invoke(key);
        }

        private void PastePicture(IDataObject held)
        {
            var programs = new System.Collections.Generic.List<string> { System.IO.Path.GetFileNameWithoutExtension(ShellPath) };
            try { programs.AddRange(Programs()); }
            catch (System.ComponentModel.Win32Exception) { /* then what the terminal started with has to do */ }
            if (!PastedPicture.CanOpen(programs)) { Tell("Str_Term_PictureOther"); return; }
            try
            {
                if (PastedPicture.Read(held) is { } png)
                {
                    string file = PastedPicture.Save(png);
                    _pictures.Add(file);
                    Put(PastedPicture.PathFor(file, ShellKind, programs));
                    return;
                }
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* told below */ }
            Tell("Str_Term_PictureFailed");
        }

        /// <summary>What a paste of <paramref name="text"/> sends to the shell.</summary>
        internal static string PasteBytes(string text, bool bracketed)
        {
            // A shell reads Enter as CR. Pasting CRLF would submit every line twice.
            text = text.Replace("\r\n", "\r").Replace('\n', '\r');

            // Control characters other than tab and CR are dropped. ESC above all: pasted text
            // carrying its own ESC[201~ would end the bracketed paste early and the shell would
            // run whatever followed on arrival. C1 controls go too, since U+009B is an 8-bit CSI.
            var clean = new System.Text.StringBuilder(text.Length);
            foreach (char c in text)
            {
                if (c == '\t' || c == '\r') { clean.Append(c); continue; }
                if (c < 0x20 || (c >= 0x7F && c <= 0x9F)) continue;
                clean.Append(c);
            }
            text = clean.ToString();

            // Bracketed paste tells the shell this is pasted text, so PSReadLine holds a
            // multi-line paste as one editable block instead of running each line on arrival.
            return bracketed ? Csi + "200~" + text + Csi + "201~" : text;
        }

        protected override void OnGotKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnGotKeyboardFocus(e);
            InvalidateVisual();
        }

        protected override void OnLostKeyboardFocus(KeyboardFocusChangedEventArgs e)
        {
            base.OnLostKeyboardFocus(e);
            InvalidateVisual();
        }
    }
}
