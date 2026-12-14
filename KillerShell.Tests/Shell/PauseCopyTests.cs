using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using KillerShell.Services;
using Xunit;

// The runtime scenario runner resolves scenarios in this namespace (TerminalOutputFlowTests.cs).
namespace KillerShell.Tests.Terminal;

/// <summary>The Pause button on the copy window, with a real copy behind it. With KILLERSHELL_UI_EVIDENCE set, the window is saved as pictures.</summary>
[Collection(NativeAccessibilityCollection.Name)]
[Trait("Category", "Window")]
public sealed class PauseCopyTests
{
    [Fact]
    public Task ACopyWaitsAndCarriesOn()
        => RuntimeComponentProcess.Run(nameof(PauseCopyScenario), 120000);
}

public static class PauseCopyScenario
{
    private const long Size = 512L << 20;

    public static void Run()
    {
        LayoutDirection.Install();
        using var fixture = new ShellWindowFixture();
        string file = Path.Combine(fixture.Root, "Recording.wav");
        using (var big = File.Create(file)) big.SetLength(Size);

        foreach (var locale in new[] { Locale.EnUS, Locale.De, Locale.Ar })
        {
            LocaleManager.Apply(locale);
            string target = Directory.CreateDirectory(Path.Combine(fixture.Root, "to-" + locale)).FullName;
            var result = Copy(fixture.Window, file, target, dialog =>
            {
                var pause = (Button)dialog.FindName("PauseButton");
                var label = (TextBlock)dialog.FindName("OpLabel");
                var count = (TextBlock)dialog.FindName("CountLabel");
                string running = label.Text;
                Views.Click(pause);
                Views.Pump(600);
                string before = count.Text;
                Assert.Equal(dialog.FindResource("Str_Fo_Paused"), label.Text);
                Assert.Equal(dialog.FindResource("Str_Btn_Resume"), pause.Content);
                Views.Save((FrameworkElement)dialog.Content, $"pause-{locale}".ToLowerInvariant());
                Views.Pump(800);
                Assert.Equal(before, count.Text);
                Assert.True(dialog.IsVisible, "the copy ended while it was paused");
                Views.Click(pause);
                Assert.Equal(running, label.Text);
                Assert.Equal(dialog.FindResource("Str_Btn_Pause"), pause.Content);
            });
            Assert.Equal(1, result.Succeeded);
            Assert.Equal(Size, new FileInfo(Path.Combine(target, "Recording.wav")).Length);
            Directory.Delete(target, true);
        }

        // Closing a paused copy cancels it, and nothing half copied stays behind.
        LocaleManager.Apply(Locale.EnUS);
        string canceled = Directory.CreateDirectory(Path.Combine(fixture.Root, "canceled")).FullName;
        Assert.True(Copy(fixture.Window, file, canceled, dialog =>
        {
            Views.Click((Button)dialog.FindName("PauseButton"));
            Views.Pump(400);
            dialog.Close();
        }).Canceled);
        Assert.Empty(Directory.GetFileSystemEntries(canceled));
    }

    private static FileOpResult Copy(Window owner, string file, string target, Action<FileOpDialog> during)
    {
        Exception? failure = null;
        bool ran = false;
        var timer = new DispatcherTimer(DispatcherPriority.Send) { Interval = TimeSpan.FromMilliseconds(1) };
        timer.Tick += (_, _) =>
        {
            var dialog = Application.Current.Windows.OfType<FileOpDialog>().FirstOrDefault(each => each.IsLoaded);
            if (dialog == null || ran) return;
            ran = true;
            timer.Stop();
            try { during(dialog); }
            catch (Exception ex) { failure = ex; dialog.Close(); }
        };
        timer.Start();
        var result = FileOpDialog.CopyOrMove(owner, [file], target, move: false);
        timer.Stop();
        if (failure != null) throw new InvalidOperationException("while the copy ran", failure);
        Assert.True(ran, "the copy ended before it could be paused");
        return result;
    }
}
