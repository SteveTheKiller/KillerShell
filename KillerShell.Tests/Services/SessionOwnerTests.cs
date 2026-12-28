using System;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Desktop;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Services
{
    // A second KillerShell came up with every tab of the first whenever a plain start didn't find the first one:
    // it was busy, or both were started at nearly the same time. Now only one at a time has the remembered tabs.
    public class SessionOwnerTests
    {
        private readonly string _name = @"Local\KillerShell.Tests." + Guid.NewGuid().ToString("N");

        [Fact]
        public void OnlyOneHasTheTabs()
        {
            using var first = new SessionOwner(_name);
            Assert.True(first.Take(0));
            Assert.True(first.Take(0));   // it still has them
            Assert.False(Elsewhere(second => second.Take(0)));
            first.Release();
            Assert.True(Elsewhere(second => second.Take(0)));
        }

        [Fact]
        public void OneThatIsClosingIsWaitedFor()
        {
            using var held = new ManualResetEventSlim();
            var closing = new Thread(() =>
            {
                using var first = new SessionOwner(_name);
                first.Take(0);
                held.Set();
                Thread.Sleep(300);
                first.Release();
            });
            closing.Start();
            held.Wait();
            using var next = new SessionOwner(_name);
            Assert.True(next.Take(10000));
            closing.Join();
        }

        [Fact]
        public Task OneThatCrashedLeavesThem() => RuntimeComponentProcess.Run(nameof(CrashedSessionScenario));

        [Fact]
        public void AWindowIsOnlyAskedForTheTabsWhenItWouldShowThem()
        {
            Assert.True(MainWindow.TakesSession([], elevated: false, taskWindow: false, demo: false, () => true));
            Assert.False(MainWindow.TakesSession([], elevated: false, taskWindow: false, demo: false, () => false));   // another window has them
            Assert.True(MainWindow.TakesSession([@"C:\Users"], elevated: false, taskWindow: false, demo: false, () => true));
            bool asked = false;
            bool Ask() => asked = true;
            Assert.False(MainWindow.TakesSession(["--new-window"], elevated: false, taskWindow: false, demo: false, Ask));
            Assert.False(MainWindow.TakesSession([], elevated: true, taskWindow: false, demo: false, Ask));
            Assert.False(MainWindow.TakesSession([], elevated: false, taskWindow: true, demo: false, Ask));
            Assert.False(MainWindow.TakesSession([], elevated: false, taskWindow: false, demo: true, Ask));
            Assert.False(asked);
        }

        // "New window" on KillerShell's own taskbar button. Its program alone only brings the open window forward.
        [Fact]
        public void NewWindowOnTheTaskbarAsksKillerShellForOne()
        {
            string own = typeof(App).Assembly.Location;
            Assert.Equal((own, "--new-window"), TaskCard.AnotherWindow(new TaskApp(own.ToLowerInvariant(), "KillerShell", own)));
            Assert.Equal((@"D:\Portable\KillerShell.exe", "--new-window"), TaskCard.AnotherWindow(new TaskApp(@"d:\portable\killershell.exe", "KillerShell", @"D:\Portable\KillerShell.exe")));
            Assert.Null(TaskCard.AnotherWindow(new TaskApp("notes", "Notes", @"C:\Apps\Notes.exe")));
            Assert.Null(TaskCard.AnotherWindow(new TaskApp("notes", "Notes", "")));
        }

        private bool Elsewhere(Func<SessionOwner, bool> ask)
        {
            bool answer = false;
            var thread = new Thread(() => { using var other = new SessionOwner(_name); answer = ask(other); });
            thread.Start();
            thread.Join();
            return answer;
        }
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class CrashedSessionScenario
    {
        public static void Run()
        {
            string name = @"Local\KillerShell.Tests." + Guid.NewGuid().ToString("N");
            using var kept = new Mutex(false, name);   // so the name outlives the thread that ends without letting go
            var gone = new Thread(() => new SessionOwner(name).Take(0));
            gone.Start();
            gone.Join();
            using var next = new SessionOwner(name);
            Assert.True(next.Take(5000));
        }
    }
}
