using System;
using System.IO;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    // What a hung graphics driver does to a start is tested with the shared guard (KillerUI, tests/DrawingGuard). These are
    // KillerShell's own rules.
    public class FirstDrawingTests
    {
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
            => Assert.Equal(again, FirstDrawing.StartsAgain(args));

        // The install dialogs need the grain too, and so does a start under a debugger, which the guard leaves alone.
        [Theory]
        [InlineData]
        [InlineData("--demo")]
        [InlineData("--new-window", @"C:\no such folder")]
        [InlineData("/uninstall")]
        [InlineData("--restart-process-elevated", "1")]
        public void EveryStartDrawsOnce(params string[] args)
        {
            int drawn = 0;
            FirstDrawing.Run(() => drawn++, args);
            Assert.Equal(1, drawn);
        }

        [Fact]
        public void TheFirstDrawingOfAWindowAndOfTheTaskbarIsWatched()
        {
            string root = AppContext.BaseDirectory;
            while (!File.Exists(Path.Combine(root, "KillerShell.csproj"))) root = Path.GetDirectoryName(root)!;
            string app = File.ReadAllText(Path.Combine(root, "App.xaml.cs"));
            Assert.Contains("FirstDrawing.Run(() => AppMainWindow.PublishGrainTile()", app);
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
            => Assert.Equal(without, FirstDrawing.BarGoesWithout(oneBefore, drew, tight));
    }
}
