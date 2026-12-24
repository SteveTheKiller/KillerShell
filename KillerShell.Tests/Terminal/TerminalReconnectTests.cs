using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Pipes;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Threading;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

// A tab whose connection ended keeps what was on it, and Enter connects again. The control is built but never shown, and
// pipes stand in for the server, so no window opens and nothing is started.
public sealed class TerminalReconnectTests
{
    [Fact]
    public Task ATabWhoseConnectionEndedConnectsAgainOnEnter() => RuntimeComponentProcess.Run(nameof(TerminalReconnectScenario), 120000);
}

public static class TerminalReconnectScenario
{
    private const string Esc = "\u001b";
    private static string Notice => MainWindow.LocStatic("Str_Term_Again");

    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        var failures = new List<string>();
        Action<Scene>[] cases =
        [
            TheNoticeComesAfterTheLastWordsAndEnterConnectsOnce, WhileItRunsEnterIsTheProgramsOwn, AnOrdinaryShellThatEndedStaysAsItWas,
            TheNewConnectionStartsOnAnEmptyScreenAndTheOldTextIsAboveIt, AConnectionThatDropsInAFullScreenProgramLeavesNothingSwitchedOn,
            TheOldConnectionHasNoSayInTheNewOne, WhatTheOldOneStillSaysAfterEnterIsLeftOut, ARestoredTabWaitsForEnter,
            WhenNothingCouldBeStartedEnterTriesAgain, AClosedTabIsNotConnectedAgain,
        ];
        foreach (var one in cases)
        {
            var scene = new Scene();
            try { one(scene); }
            catch (Exception error) { failures.Add(one.Method.Name + ": " + error); }
            finally { scene.Terminal.Close(); }
        }
        app.Shutdown();
        Assert.True(failures.Count == 0, string.Join("\n\n", failures));
    }

    private static void TheNoticeComesAfterTheLastWordsAndEnterConnectsOnce(Scene test)
    {
        var first = test.Connect();
        first.Says("welcome\r\n");
        first.Ends(255, "ssh: Connection timed out");
        test.Until(() => test.Text().Contains(Notice));
        test.InOrder("welcome", "Connection timed out", "255", Notice);
        Assert.Equal(1, test.Started);

        Assert.False(test.Terminal.EnterAgain(Key.Space, ModifierKeys.None, repeat: false));
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.Control, repeat: false));
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.Alt, repeat: false));
        Assert.True(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: true));   // held down since the command that ended it
        Assert.Equal(1, test.Started);

        test.Enter();
        Assert.Equal(2, test.Started);
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));   // it runs, so Enter is its own
        Assert.Equal(2, test.Started);
    }

    private static void WhileItRunsEnterIsTheProgramsOwn(Scene test)
    {
        test.Connect();
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));
        Assert.Equal(1, test.Started);
    }

    private static void AnOrdinaryShellThatEndedStaysAsItWas(Scene test)
    {
        test.Terminal.Again = null;
        test.Connect().Ends(0);
        test.Until(() => test.Exits.Count == 1);
        test.Pump(300);
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));
        Assert.DoesNotContain(Notice, test.Text());
    }

    private static void TheNewConnectionStartsOnAnEmptyScreenAndTheOldTextIsAboveIt(Scene test)
    {
        var first = test.Connect();
        first.Says("one\r\ntwo\r\n");
        first.Ends(255);
        test.Until(() => test.Text().Contains(Notice));
        test.Enter();
        var buffer = test.Terminal.Buffer;
        Assert.Equal((0, 0), (buffer.CursorRow, buffer.CursorCol));
        Assert.All(Enumerable.Range(0, buffer.Rows), row => Assert.Equal("", test.Line(buffer.ScrollbackCount + row)));

        // Windows clears the screen of a new console before anything else.
        test.Servers[1].Says(Esc + "[2J" + Esc + "[Hhello again");
        test.Until(() => test.Text().Contains("hello again"));
        test.InOrder("one", "two", Notice, "hello again");
    }

    private static void AConnectionThatDropsInAFullScreenProgramLeavesNothingSwitchedOn(Scene test)
    {
        var first = test.Connect();
        first.Says("before\r\n" + Esc + "[?1049h" + Esc + "[?1h" + Esc + "[?2004h" + Esc + "[?25l" + Esc + "[?7l" + Esc + "[?6h" + Esc + "[2;4r"
            + Esc + "[4h" + Esc + "[41mthe editor" + Esc + "]0;half a tit");
        test.Until(() => test.Text().Contains("the editor"));
        first.Ends(255);
        test.Until(() => test.Text().Contains(Notice));
        var buffer = test.Terminal.Buffer;
        Assert.Contains("the editor", test.Text());   // what was on it stays until Enter
        Assert.True(buffer.CursorVisible);
        Assert.Equal((false, false), (buffer.AppCursorKeys, buffer.BracketedPaste));

        test.Enter();
        Assert.False(buffer.AltScreen);
        Assert.Contains("before", test.Text());
        test.Servers[1].Says(string.Concat(Enumerable.Range(0, buffer.Rows + 2).Select(line => "line " + line + "\r\n")));
        test.Until(() => test.Text().Contains("line " + (buffer.Rows + 1)));
        int at = Enumerable.Range(0, buffer.TotalLines).First(line => test.Line(line) == "line 0");
        Assert.All(Enumerable.Range(0, buffer.Rows + 2), line => Assert.Equal("line " + line, test.Line(at + line)));   // no region left
        Assert.Equal(TerminalBuffer.DefaultColor, buffer.LineAt(at)[0].Bg);
    }

    private static void TheOldConnectionHasNoSayInTheNewOne(Scene test)
    {
        var first = test.Connect();
        first.Ends(255);
        test.Until(() => test.Text().Contains(Notice));
        test.Enter();
        var second = test.Servers[1];
        test.Until(() => first.Disposed.IsSet);

        first.Ends(1);
        second.Says("mine");
        test.Until(() => test.Text().Contains("mine"));
        test.Pump(300);
        Assert.Equal([255], test.Exits);
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));
        Assert.False(second.Disposed.IsSet);

        test.Terminal.Send("ls");
        Assert.Equal("ls", second.Hears(2));

        second.Ends(0);
        test.Until(() => test.Exits.Count == 2);
        test.Until(() => test.Text().LastIndexOf(Notice, StringComparison.Ordinal) > test.Text().IndexOf("mine", StringComparison.Ordinal));
        test.Enter();
        Assert.Equal(3, test.Started);
        test.Terminal.Close();
        Assert.True(test.Servers[2].Disposed.Wait(10000));
    }

    private static void WhatTheOldOneStillSaysAfterEnterIsLeftOut(Scene test)
    {
        var first = test.Connect(keepsTalking: true);
        first.Ends(255);
        test.Until(() => test.Text().Contains(Notice));
        test.Enter();
        first.Says("a late word");
        test.Servers[1].Says("mine");
        test.Until(() => test.Text().Contains("mine"));
        test.Pump(300);
        Assert.DoesNotContain("a late word", test.Text());
    }

    private static void ARestoredTabWaitsForEnter(Scene test)
    {
        test.Terminal.Wait("press it");
        test.Pump(300);
        Assert.Equal(0, test.Started);
        Assert.Contains("press it", test.Text());
        test.Enter();
        Assert.Equal(1, test.Started);
    }

    private static void WhenNothingCouldBeStartedEnterTriesAgain(Scene test)
    {
        int tries = 0;
        test.Terminal.Again = () => { tries++; test.Terminal.Wait("it is gone"); };
        test.Terminal.Wait("press it");
        test.Enter();
        test.Enter();
        Assert.Equal(2, tries);
    }

    private static void AClosedTabIsNotConnectedAgain(Scene test)
    {
        test.Connect().Ends(255);
        test.Terminal.Close();
        test.Pump(300);
        Assert.False(test.Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));
        Assert.Equal(1, test.Started);
    }

    private sealed class Scene
    {
        internal TerminalControl Terminal { get; } = new(TerminalSkin.Default);
        internal List<Server> Servers { get; } = [];
        internal List<int> Exits { get; } = [];
        internal int Started => Servers.Count;

        internal Scene()
        {
            Terminal.Again = () => Connect();
            Terminal.Exited += Exits.Add;
        }

        internal Server Connect(bool keepsTalking = false)
        {
            var server = new Server(keepsTalking);
            Servers.Add(server);
            Terminal.Attach(server);
            return server;
        }

        internal void Enter() => Assert.True(Terminal.EnterAgain(Key.Enter, ModifierKeys.None, repeat: false));

        internal string Line(int line) => string.Concat(Terminal.Buffer.LineAt(line).Select(cell => cell.Text)).TrimEnd();

        internal string Text() => string.Join("\n", Enumerable.Range(0, Terminal.Buffer.TotalLines).Select(Line));

        internal void InOrder(params string[] parts)
        {
            string text = Text();
            int from = 0;
            foreach (string part in parts)
            {
                int at = text.IndexOf(part, from, StringComparison.Ordinal);
                Assert.True(at >= 0, "\"" + part + "\" isn't in its place:\n" + text);
                from = at + part.Length;
            }
        }

        internal void Until(Func<bool> done)
        {
            for (int i = 0; i < 250 && !done(); i++) Pump(20);
            Assert.True(done(), "It never came. On the screen:\n" + Text());
        }

        internal void Pump(int milliseconds)
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
            timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }
    }

    private sealed class Server : ITerminalConnection
    {
        private readonly AnonymousPipeServerStream _typed = new(PipeDirection.Out), _said = new(PipeDirection.Out);
        private readonly AnonymousPipeClientStream _heard, _shown;
        private readonly bool _keepsTalking;

        internal Server(bool keepsTalking)
        {
            _keepsTalking = keepsTalking;
            _heard = new AnonymousPipeClientStream(PipeDirection.In, _typed.ClientSafePipeHandle);
            _shown = new AnonymousPipeClientStream(PipeDirection.In, _said.ClientSafePipeHandle);
        }

        internal ManualResetEventSlim Disposed { get; } = new();
        public Stream Output => _shown;
        public Stream Input => _typed;
        public bool HasExited { get; private set; }
        public event Action<int>? Exited;
        public void Resize(short cols, short rows) { }

        internal void Says(string text)
        {
            byte[] bytes = Encoding.UTF8.GetBytes(text);
            _said.Write(bytes, 0, bytes.Length);
        }

        /// <summary>Ends the way ssh does: Windows tells of it first, and its last words come a moment later.</summary>
        internal void Ends(int code, string lastWords = "")
        {
            HasExited = true;
            Exited?.Invoke(code);
            if (lastWords.Length > 0) Task.Run(() => { Thread.Sleep(30); Says(lastWords); });
        }

        internal string Hears(int count)
        {
            var bytes = new byte[count];
            int read = 0, n;
            while (read < count && (n = _heard.Read(bytes, read, count - read)) > 0) read += n;
            return Encoding.UTF8.GetString(bytes, 0, read);
        }

        public void Dispose()
        {
            if (!_keepsTalking) _said.Dispose();
            _typed.Dispose();
            Disposed.Set();
        }
    }
}
