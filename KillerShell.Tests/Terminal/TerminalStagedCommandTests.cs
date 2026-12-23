using System;
using System.IO;
using System.IO.Pipes;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Threading;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The control is built but never shown, and a pipe stands in for its shell, so no window or shell opens.
public sealed class TerminalStagedCommandTests
{
    [Fact]
    public void ACommandIsTypedOnceTheShellReportsItsFolder() => InTerminal((terminal, shell) =>
    {
        terminal.Stage("run", reportsDirectory: true);
        var typed = Task.Run(() => shell.Read(3));
        Pump(200);
        Assert.False(typed.IsCompleted, "The command was typed before the shell was listening.");

        ReportFolder(terminal);
        for (int i = 0; i < 500 && !typed.IsCompleted; i++) Pump(20);
        Assert.True(typed.IsCompleted, "The command was never typed.");
        Assert.Equal("run", typed.Result);

        ReportFolder(terminal);
        Pump(200);
        terminal.Close();
        Assert.Equal("", shell.ReadToEnd());   // no Enter, and not a second time
    });

    [Fact]
    public void ATerminalThatIsClosedFirstTypesNothing() => InTerminal((terminal, shell) =>
    {
        terminal.Stage("run", reportsDirectory: true);
        terminal.Close();
        ReportFolder(terminal);
        Pump(200);
        Assert.Equal("", shell.ReadToEnd());
    });

    private static void ReportFolder(TerminalControl terminal)
    {
        byte[] report = Encoding.UTF8.GetBytes("\u001b]7;file:///C:/one\u0007");
        new VtParser(terminal.Buffer).Feed(report, report.Length);
    }

    private static void Pump(int milliseconds)
    {
        var frame = new DispatcherFrame();
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(milliseconds) };
        timer.Tick += (_, _) => { timer.Stop(); frame.Continue = false; };
        timer.Start();
        Dispatcher.PushFrame(frame);
    }

    private static void InTerminal(Action<TerminalControl, Shell> test)
    {
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            using var shell = new Shell();
            var terminal = new TerminalControl(TerminalSkin.Default);
            try
            {
                terminal.Attach(shell);
                test(terminal, shell);
            }
            catch (Exception error) { failure = error; }
            finally { terminal.Close(); Dispatcher.CurrentDispatcher.InvokeShutdown(); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(60)));
        Assert.True(failure == null, failure?.ToString());
    }

    /// <summary>A shell that draws nothing and never ends. What is typed at it comes out of <see cref="Read"/>.</summary>
    private sealed class Shell : ITerminalConnection
    {
        private readonly AnonymousPipeServerStream _typed = new(PipeDirection.Out);
        private readonly AnonymousPipeClientStream _heard;

        internal Shell() => _heard = new AnonymousPipeClientStream(PipeDirection.In, _typed.ClientSafePipeHandle);

        public Stream Output => Stream.Null;
        public Stream Input => _typed;
        public bool HasExited => false;
        public event Action<int>? Exited { add { } remove { } }
        public void Resize(short cols, short rows) { }

        internal string Read(int count)
        {
            var bytes = new byte[count];
            int read = 0, n;
            while (read < count && (n = _heard.Read(bytes, read, count - read)) > 0) read += n;
            return Encoding.UTF8.GetString(bytes, 0, read);
        }

        /// <summary>What was typed since, up to where the terminal closed.</summary>
        internal string ReadToEnd() => new StreamReader(_heard).ReadToEnd();

        /// <summary>The terminal lets go of its shell.</summary>
        public void Dispose() => _typed.Dispose();
    }
}
