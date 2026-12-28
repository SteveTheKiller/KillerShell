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
            static bool Takes(string[] args, Func<bool> take, bool elevated = false, bool task = false, bool demo = false, bool open = false)
                => MainWindow.TakesSession(args, elevated, task, demo, open, take);
            Assert.True(Takes([], () => true));
            Assert.False(Takes([], () => false));   // another window has them
            Assert.True(Takes([@"C:\Users"], () => true));
            Assert.True(Takes(["--no-tray-wake"], () => true, open: true));   // the updated KillerShell goes on where the old one was
            bool asked = false;
            bool Ask() => asked = true;
            Assert.False(Takes([], Ask, open: true));   // a window is open: this one gets a tab of its own
            Assert.False(Takes([@"C:\Users"], Ask, open: true));
            Assert.False(Takes(["--new-window"], Ask));
            Assert.False(Takes([], Ask, elevated: true));
            Assert.False(Takes([], Ask, task: true));
            Assert.False(Takes([], Ask, demo: true));
            Assert.False(asked);
        }

        [Fact]
        public void AWindowKnowsWhetherAnotherIsOpen()
        {
            using var first = new SessionOwner(_name);
            Assert.False(first.Join());
            Assert.False(first.Join());   // it isn't another one itself
            Assert.True(Elsewhere(second => second.Join()));
            first.Leave();
            Assert.False(Elsewhere(second => second.Join()));
        }

        // Settings opened from the taskbar has a main window behind it that is never shown. A start beside it brings the tabs.
        [Fact]
        public void OnlyAWindowPeopleSeeCountsAsOpen()
        {
            const string exe = @"C:\Apps\KillerShell.exe";
            Assert.True(MainWindow.CountsAsOpen([exe], demo: false, elevated: false, console: false));
            Assert.True(MainWindow.CountsAsOpen([exe, "--new-window"], demo: false, elevated: false, console: false));
            Assert.False(MainWindow.CountsAsOpen([exe, "--new-window", "--settings"], demo: false, elevated: false, console: false));
            Assert.False(MainWindow.CountsAsOpen([exe, "--new-window", MainWindow.PcSettingsFlag], demo: false, elevated: false, console: false));
            Assert.False(MainWindow.CountsAsOpen([exe], demo: true, elevated: false, console: false));
            Assert.False(MainWindow.CountsAsOpen([exe], demo: false, elevated: true, console: false));
            Assert.False(MainWindow.CountsAsOpen([exe], demo: false, elevated: false, console: true));
        }

        // The button of KillerShell's own windows, and of any other program.
        [Theory]
        [InlineData(true, false, 1, TaskPress.Window)]
        [InlineData(true, false, 2, TaskPress.Previews)]
        [InlineData(true, false, 0, TaskPress.Start)]
        [InlineData(true, true, 1, TaskPress.Another)]
        [InlineData(true, true, 2, TaskPress.Another)]
        [InlineData(true, true, 0, TaskPress.Another)]
        [InlineData(false, false, 1, TaskPress.Window)]
        [InlineData(false, true, 1, TaskPress.Window)]
        [InlineData(false, true, 0, TaskPress.Start)]
        public void ShiftAndAClickOpensOneMoreKillerShell(bool own, bool shift, int windows, object does)
            => Assert.Equal(does, TaskCard.Clicked(own, shift, windows));

        [Theory]
        [InlineData(true, 0, TaskPress.Another)]
        [InlineData(true, 1, TaskPress.Another)]
        [InlineData(true, 3, TaskPress.Another)]
        [InlineData(false, 0, TaskPress.Nothing)]
        [InlineData(false, 1, TaskPress.Close)]
        [InlineData(false, 2, TaskPress.Nothing)]
        public void SoDoesAMiddleClick(bool own, int windows, object does) => Assert.Equal(does, TaskCard.MiddleClicked(own, windows));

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
