using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The lines KillerShell itself writes in a terminal, such as "Press Enter to connect again", in the languages that read
// right to left. What a program writes stays on the grid, letter by letter, as before. The control is built but never
// shown, and what it draws is read from its own drawing, so no window opens.
public sealed class TerminalOwnLinesTests
{
    [Fact]
    public Task TheyReadTheWayTheirLanguageDoes() => RuntimeComponentProcess.Run(nameof(TerminalOwnLinesScenario), 120000);

    /// <summary>A server's last words and all of KillerShell's lines under them, in every language that reads right to left.</summary>
    [EvidenceFact]
    public Task PicturesOfThem() => RuntimeComponentProcess.Run(nameof(TerminalOwnLinesPictureScenario), 120000);
}

public static class TerminalOwnLinesPictureScenario
{
    public static void Run()
    {
        System.IO.Packaging.PackUriHelper.Create(new Uri("http://localhost/"));
        string look = Environment.GetEnvironmentVariable("KILLERSHELL_UI_LOOK") ?? "Dark";
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            ThemeManager.LoadDict((Theme)Enum.Parse(typeof(Theme), look), Accent.Blue);
            foreach (var locale in new[] { Locale.Ar, Locale.FaIR, Locale.HeIL, Locale.UrPK, Locale.EnUS, Locale.HiIN, Locale.Bn })
                foreach (var skin in new[] { TerminalSkin.Default, TerminalSkin.Lcd })
                {
                    LocaleManager.Apply(locale);
                    var terminal = new TerminalControl(skin);
                    var size = new Size(700, 190);
                    Lay();
                    terminal.Again = () => { };
                    var server = new RemoteTabsScenario.Server();
                    terminal.Attach(server);
                    server.Says("deploy@web01:~$ exit\r\nlogout\r\nConnection to 10.20.4.10 closed.\r\n");
                    Views.Pump(100);
                    server.Ends(-1073741510);
                    Views.Pump(400);
                    terminal.Wait(MainWindow.LocStatic("Str_Term_StartFailed") + "\r\n" + MainWindow.LocStatic("Str_Term_InputBusy"));
                    Lay();
                    Views.Save(terminal, "own-" + look.ToLowerInvariant() + "-" + skin.ToString().ToLowerInvariant() + "-" + locale.ToString().ToLowerInvariant());
                    terminal.Close();

                    void Lay()
                    {
                        terminal.Measure(size);
                        terminal.Arrange(new Rect(size));
                        terminal.UpdateLayout();
                        Views.Pump(50);
                    }
                }
        }
        finally { app.Shutdown(); }
    }
}

public static class TerminalOwnLinesScenario
{
    // In Urdu two of them start with a word in Latin letters, one of them with the server's name.
    private static readonly string[] Keys = ["Str_Term_Again", "Str_Term_Exited", "Str_Term_StartFailed", "Str_Term_InputBusy", "Str_Remote_Enter", "Str_Remote_NoSsh"];

    private static string Line(string key) => string.Format(MainWindow.LocStatic(key), key == "Str_Remote_Enter" ? "web01" : 255);
    private static readonly Locale[] RightToLeft = [Locale.Ar, Locale.FaIR, Locale.HeIL, Locale.UrPK];
    private static string? _copied;

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        try
        {
            foreach (var one in new Action[]
            {
                TheirLettersStandInReadingOrder, TheTextOnTheGridStaysAsItWasWritten, WhatAProgramWritesStaysOnTheGrid, EnglishIsDrawnAsBefore,
                ARowThatStartsWithALatinWordReadsLikeTheRest, AMinusStandsBeforeItsNumber, AnErrorInAnotherLanguageReadsItsOwnWay, HindiAndBengaliAreNotSqueezedIntoCells,
                ItFitsWhenTheWindowGetsNarrowerLater,
            })
                try { one(); }
                catch (Exception error) { failures.Add(one.Method.Name + ": " + error); }
        }
        finally { app.Shutdown(); }
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static void TheirLettersStandInReadingOrder()
    {
        foreach (var locale in RightToLeft)
        {
            LocaleManager.Apply(locale);
            foreach (string key in Keys)
            {
                string line = Line(key);
                var terminal = Terminal(900);
                terminal.Wait(line);
                var pieces = Drawn(terminal);
                string where = locale + ", " + key + ": " + Places(pieces);
                Assert.True(Letters(line) == FromTheRight(pieces), where);
                Assert.All(pieces.Where(piece => piece.Text.Any(char.IsLetter)), piece => Assert.True(piece.RightToLeft == piece.Text.Any(IsRightToLeft), where));
                Assert.InRange(pieces.Min(piece => piece.Box.Left), 4, 4 + terminal.WidthForColumns(1));   // where every line starts
                Assert.InRange(pieces.Max(piece => piece.Box.Right), 0, 900);
                terminal.Close();
            }
        }
    }

    private static void TheTextOnTheGridStaysAsItWasWritten()
    {
        foreach (var locale in RightToLeft)
        {
            LocaleManager.Apply(locale);
            var terminal = Terminal(900);
            terminal.Wait(Again);
            Lay(terminal);
            Assert.Equal(Again, Rows(terminal).Single(row => row.Length > 0));
            terminal.SelectAll();
            Assert.True(terminal.CopySelection());
            Assert.Equal(Again, _copied?.Trim());
            terminal.Close();

            // Nothing hidden comes along with the number either.
            terminal = Terminal(900);
            var server = new RemoteTabsScenario.Server();
            terminal.Attach(server);
            server.Ends();
            Views.Pump(200);
            terminal.SelectAll();
            Assert.True(terminal.CopySelection());
            Assert.Equal(Line("Str_Term_Exited"), _copied?.Trim());
            terminal.Close();
        }
    }

    // A line above the screen keeps its length when the window gets narrower. One that reads from the right would lose its start.
    private static void ItFitsWhenTheWindowGetsNarrowerLater()
    {
        LocaleManager.Apply(Locale.FaIR);
        var terminal = Terminal(900);
        string line = Line("Str_Term_InputBusy");
        terminal.Wait(line);
        Lay(terminal);
        terminal.Wait(string.Concat(Enumerable.Repeat("\r\n", terminal.Buffer.Rows)));
        terminal.Tag = 300.0;
        Lay(terminal);
        for (int notch = 0; notch < terminal.Buffer.ScrollbackCount; notch++)   // all the way up
            terminal.RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, 0, 120) { RoutedEvent = UIElement.MouseWheelEvent });
        var pieces = Drawn(terminal);
        Assert.True(Letters(line) == FromTheRight(pieces), Places(pieces));
        Assert.InRange(pieces.Max(piece => piece.Box.Right), 0, 300);
        terminal.Close();
    }

    // A program that knows these languages puts the letters where they belong itself, and one that doesn't moves the cursor by cells.
    private static void WhatAProgramWritesStaysOnTheGrid()
    {
        LocaleManager.Apply(Locale.FaIR);
        var terminal = Terminal(900);
        var server = new RemoteTabsScenario.Server();
        terminal.Attach(server);
        server.Says(Again);
        Views.Pump(200);
        OnTheGrid();

        // Also after a line of KillerShell's own, and when it writes over that one.
        terminal.Wait(Again);
        server.Says("\u001b[2J\u001b[1;1H" + Again);
        Views.Pump(200);
        OnTheGrid();
        terminal.Wait(Again);
        int own = Rows(terminal).FindLastIndex(row => row.Length > 0) - terminal.Buffer.ScrollbackCount;
        server.Says("\u001b[1;1H\u001b[K\u001b[" + (own + 1) + ";1H" + Again);
        Views.Pump(200);
        OnTheGrid();
        terminal.Close();

        void OnTheGrid()
        {
            var pieces = Drawn(terminal);
            Assert.DoesNotContain(pieces, piece => piece.RightToLeft);
            Assert.True(Letters(Again) == Letters(string.Concat(pieces.OrderBy(piece => piece.Box.X).Select(piece => piece.Text))), Places(pieces));
        }
    }

    private static void EnglishIsDrawnAsBefore()
    {
        LocaleManager.Apply(Locale.EnUS);
        var own = Terminal(900);
        own.Wait(Again);
        var program = Terminal(900);
        var server = new RemoteTabsScenario.Server();
        program.Attach(server);
        server.Says("\r\n" + Again);
        Views.Pump(200);
        Assert.Equal(Places(Drawn(program)), Places(Drawn(own)));
        own.Close();
        program.Close();
    }

    private static void ARowThatStartsWithALatinWordReadsLikeTheRest()
    {
        LocaleManager.Apply(Locale.FaIR);
        int before = Again.IndexOf("Enter", StringComparison.Ordinal);
        var terminal = Terminal(900);
        terminal.Tag = terminal.WidthForColumns(before) + 2;
        Lay(terminal);
        terminal.Wait(Again);
        var pieces = Drawn(terminal);
        Assert.Contains(Rows(terminal), row => row.StartsWith("Enter", StringComparison.Ordinal));
        var enter = pieces.Single(piece => piece.Text.Contains("Enter"));
        var rest = pieces.Where(piece => piece.Text.Any(IsRightToLeft) && piece.Box.Bottom > enter.Box.Top).ToList();
        Assert.NotEmpty(rest);
        Assert.All(rest, piece => Assert.True(piece.Box.Right < enter.Box.Left + 1, Places(pieces)));
        Assert.All(pieces, piece => Assert.InRange(piece.Box.Right, 0, (double)terminal.Tag));
        terminal.Close();
    }

    private static void AMinusStandsBeforeItsNumber()
    {
        foreach (var locale in RightToLeft)
            foreach (bool connection in new[] { false, true })
            {
                LocaleManager.Apply(locale);
                var terminal = Terminal(900);
                if (connection) terminal.Again = () => { };
                var server = new RemoteTabsScenario.Server();
                terminal.Attach(server);
                server.Ends(-1073741510);   // closed with Ctrl+C
                Views.Pump(400);
                var pieces = Drawn(terminal);
                string number = Letters(string.Concat(pieces.Where(piece => !piece.RightToLeft && piece.Text.Any(letter => letter == '-' || char.IsDigit(letter)))
                    .OrderBy(piece => piece.Box.X).Select(piece => piece.Text)));
                Assert.True(number == "-1073741510", locale + ": " + Places(pieces));
                terminal.Close();
            }
    }

    // Windows says what went wrong in its own language.
    private static void AnErrorInAnotherLanguageReadsItsOwnWay()
    {
        LocaleManager.Apply(Locale.HeIL);
        var pieces = Failing("The file is missing.");
        Assert.Equal("Thefileismissing.", string.Concat(pieces.Where(piece => !piece.Text.Any(IsRightToLeft)).OrderBy(piece => piece.Box.X)
            .Select(piece => Letters(piece.Text)).Where(text => text.Any(char.IsLetter))));
        Assert.Contains(pieces, piece => piece.RightToLeft);

        LocaleManager.Apply(Locale.EnUS);
        pieces = Failing("ssh.exe: \u05D4\u05E7\u05D5\u05D1\u05E5 \u05D7\u05E1\u05E8");   // the file is missing
        var words = pieces.Where(piece => piece.Text.Any(IsRightToLeft)).ToList();
        Assert.All(words, piece => Assert.True(piece.RightToLeft, Places(pieces)));
        Assert.Equal("\u05D4\u05E7\u05D5\u05D1\u05E5\u05D7\u05E1\u05E8", FromTheRight(words));
        Assert.True(pieces.Single(piece => piece.Text.Contains("exe")).Box.Right < words.Min(piece => piece.Box.Left), Places(pieces));

        static List<Piece> Failing(string why)
        {
            var open = TerminalControl.Open;
            var terminal = Terminal(900);
            try
            {
                TerminalControl.Open = (_, _, _, _) => throw new InvalidOperationException(why);
                terminal.Start("nothing", string.Empty);
                return Drawn(terminal);
            }
            finally
            {
                TerminalControl.Open = open;
                terminal.Close();
            }
        }
    }

    // Their letters join into syllables of very different widths.
    private static void HindiAndBengaliAreNotSqueezedIntoCells()
    {
        foreach (var locale in new[] { Locale.HiIN, Locale.Bn })
        {
            LocaleManager.Apply(locale);
            foreach (string key in Keys)
            {
                string line = Line(key);
                var terminal = Terminal(900);
                terminal.Wait(line);
                var pieces = Drawn(terminal);
                string where = locale + ", " + key + ": " + Places(pieces);
                Assert.All(pieces, piece => Assert.True(piece.Scale == 1 && !piece.RightToLeft, where));
                Assert.True(Letters(line) == Letters(string.Concat(pieces.OrderBy(piece => piece.Box.X).Select(piece => piece.Text))), where);
                terminal.Close();
            }
        }
    }

    private static string Again => MainWindow.LocStatic("Str_Term_Again");

    // ───────────────────────────── Reading what was drawn ─────────────────────────────

    private readonly struct Piece(string text, Rect box, bool rightToLeft, double scale)
    {
        internal double Scale => scale;
        internal string Text => text;
        internal Rect Box => box;
        internal bool RightToLeft => rightToLeft;
    }

    private static TerminalControl Terminal(double wide)
    {
        var terminal = new TerminalControl(TerminalSkin.Default, clipboardWrite: text => _copied = text) { Tag = wide };
        Lay(terminal);
        return terminal;
    }

    private static void Lay(TerminalControl terminal)
    {
        var size = new Size((double)terminal.Tag, 300);
        terminal.Measure(size);
        terminal.Arrange(new Rect(size));
        terminal.UpdateLayout();
        terminal.Dispatcher.Invoke(() => { }, DispatcherPriority.ContextIdle);
    }

    private static List<Piece> Drawn(TerminalControl terminal)
    {
        Lay(terminal);
        var found = new List<Piece>();
        Look(VisualTreeHelper.GetDrawing(terminal), Matrix.Identity);
        return found;

        void Look(Drawing? drawing, Matrix place)
        {
            if (drawing is DrawingGroup group)
            {
                if (group.Transform is { } moved) place = Matrix.Multiply(moved.Value, place);
                foreach (var part in group.Children) Look(part, place);
            }
            else if (drawing is GlyphRunDrawing { GlyphRun: { } run })
            {
                // The grid's runs don't say which letters they are, so those are looked up in the font.
                string text = run.Characters is { } letters ? new string([.. letters]) : string.Concat(run.GlyphIndices.Select(glyph => LetterOf(run.GlyphTypeface, glyph)));
                if (Letters(text).Length > 0) found.Add(new Piece(text, Rect.Transform(run.BuildGeometry().Bounds, place), run.BidiLevel % 2 == 1, place.M11));
            }
        }
    }

    private static string LetterOf(GlyphTypeface font, ushort glyph)
    {
        if (!Fonts.TryGetValue(font, out var letters))
            Fonts[font] = letters = font.CharacterToGlyphMap.Where(pair => pair.Key < 0x900).GroupBy(pair => pair.Value).ToDictionary(same => same.Key, same => (char)same.First().Key);
        return letters.TryGetValue(glyph, out char letter) ? letter.ToString() : "?";
    }

    private static readonly Dictionary<GlyphTypeface, Dictionary<ushort, char>> Fonts = [];

    private static List<string> Rows(TerminalControl terminal)
        => [.. Enumerable.Range(0, terminal.Buffer.TotalLines).Select(line => string.Concat(terminal.Buffer.LineAt(line).Select(cell => cell.Text)).TrimEnd())];

    private static string FromTheRight(IEnumerable<Piece> pieces) => Letters(string.Concat(pieces.OrderByDescending(piece => piece.Box.Right).Select(piece => piece.Text)));

    private static string Places(IEnumerable<Piece> pieces) => string.Join(" | ", pieces.Select(piece => piece.Text + " at " + piece.Box));

    // Without spaces and the marks that only say how letters join.
    private static string Letters(string text) => new([.. text.Where(letter => !char.IsWhiteSpace(letter) && char.GetUnicodeCategory(letter) != UnicodeCategory.Format)]);

    private static bool IsRightToLeft(char letter) => letter is >= '\u0590' and <= '\u08FF';
}
