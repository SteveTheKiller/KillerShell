using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Services
{
    // A graphics driver that hangs while it loads keeps Windows' loader lock, so nothing in that process can load a
    // library or start a thread anymore. The stand-in holds the real lock.
    public class DrawingGuardTests
    {
        [Fact]
        public async Task AStartThatCannotDrawIsStartedAgainOnceAndEnds()
            => Assert.Equal("again 1", await Hang(nameof(HungDrawingScenario), expected: true));

        [Fact]
        public async Task TheSecondTryOnlyEnds() => Assert.Equal("", await Hang(nameof(HungAgainScenario), expected: false));

        [Fact]
        public Task AStartThatDrawsGoesOn() => RuntimeComponentProcess.Run(nameof(HealthyDrawingScenario));

        [Theory]
        [InlineData(true)]
        [InlineData(true, "--new-window", @"C:\Windows\.")]
        [InlineData(true, @"C:\Windows\win.ini")]
        [InlineData(true, "--demo")]
        [InlineData(false, "/uninstall")]
        [InlineData(false, "/uninstall-silent")]
        [InlineData(false, "/remove-machine-conflict")]
        [InlineData(false, "/apply-verified-update", "x")]
        [InlineData(false, "--restart-process-elevated", "1")]
        [InlineData(false, "--recycle", @"C:\file")]
        [InlineData(false, "--elevated-save", "x")]
        [InlineData(false, "--update-helper", "x")]
        public void OnlyAStartThatOpensAWindowIsStartedAgain(bool again, params string[] args)
            => Assert.Equal(again, DrawingGuard.StartsAgain(args));

        [Fact]
        public void TheFirstDrawingOfAWindowAndOfTheTaskbarIsWatched()
        {
            string root = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(root, "KillerShell.csproj"))) root = Path.GetDirectoryName(root)!;
            string app = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));
            Assert.Contains("DrawingGuard.Run(() => AppMainWindow.PublishGrainTile()", app);
            // The process that draws Trash Polka's pictures has nobody who would end it.
            Assert.InRange(app.IndexOf("DrawingGuard.TryOut()", StringComparison.Ordinal), 0, app.IndexOf("ThemeMotif.TryRunCacheBuilder(", StringComparison.Ordinal));
            string bars = File.ReadAllText(Path.Combine(root, "Desktop", "Bars.cs"));
            Assert.InRange(bars.IndexOf("DesktopSession.Drawn()", StringComparison.Ordinal), bars.IndexOf("Shell.MainWindow.PublishGrainTile()", StringComparison.Ordinal), bars.Length);
        }

        // The keeper ends a bar that hangs. The next one then draws without the graphics card.
        [Theory]
        [InlineData(false, false, false, false)]   // the first bar
        [InlineData(true, true, false, false)]     // the last one drew, and failed later
        [InlineData(true, false, false, true)]     // the last one never drew
        [InlineData(true, false, true, false)]     // too little memory is no driver fault
        public void ATaskbarThatNeverDrewIsFollowedByOneWithoutTheGraphicsCard(bool oneBefore, bool drew, bool tight, bool without)
            => Assert.Equal(without, DrawingGuard.BarGoesWithout(oneBefore, drew, tight));

        private static async Task<string> Hang(string scenario, bool expected)
        {
            string marker = Path.Combine(Path.GetTempPath(), "ks-drawing-" + Guid.NewGuid().ToString("N") + ".txt");
            Environment.SetEnvironmentVariable("KS_TEST_MARKER", marker);
            try
            {
                await RuntimeComponentProcess.Run(scenario, 25000);
                for (int i = 0; ; i++)
                {
                    try
                    {
                        string text = File.Exists(marker) ? File.ReadAllText(marker).Trim() : "";
                        if (text.Length > 0 || i >= (expected ? 100 : 20)) return text;
                    }
                    catch (IOException) when (i < 100) { }   // it is still being written
                    await Task.Delay(100);
                }
            }
            finally
            {
                Environment.SetEnvironmentVariable("KS_TEST_MARKER", null);
                File.Delete(marker);
            }
        }
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class HungDrawingScenario
    {
        public static void Run() => Hang(startAgain: true);

        internal static void Hang(bool startAgain)
        {
            string shell = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            string command = "cmd.exe /d /c >\"" + Environment.GetEnvironmentVariable("KS_TEST_MARKER") + "\" echo again %" + DrawingGuard.Variable + "%";
            DrawingGuard.Run(() =>
            {
                using var held = new ManualResetEventSlim();
                new Thread(() =>
                {
                    Marshal.ThrowExceptionForHR(LdrLockLoaderLock(0, out _, out _));
                    held.Set();
                    while (true) { }
                }) { IsBackground = true }.Start();
                held.Wait();
                Thread.Sleep(Timeout.Infinite);
            }, 1000, startAgain ? shell : null, command, endCode: 0);
            throw new InvalidOperationException("The start that hung went on.");
        }

        [DllImport("ntdll.dll")] private static extern int LdrLockLoaderLock(uint flags, out uint state, out IntPtr cookie);
    }

    public static class HungAgainScenario
    {
        public static void Run() => HungDrawingScenario.Hang(startAgain: false);
    }

    public static class HealthyDrawingScenario
    {
        public static void Run()
        {
            bool drew = false;
            DrawingGuard.Run(() => drew = true, 4000, null, "", endCode: 1);
            Assert.True(drew);
            Assert.Throws<InvalidOperationException>(() => DrawingGuard.Run(() => throw new InvalidOperationException(), 4000, null, "", endCode: 1));
            Thread.Sleep(5000);   // the limits go by, and this process is still here
        }
    }
}
