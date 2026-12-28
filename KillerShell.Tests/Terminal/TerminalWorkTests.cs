using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using KillerShell.Services;
using KillerShell.Shell;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Moving a terminal tab to another window starts a new shell there and ends the old one. It did so without a word
/// while a program ran in it.</summary>
public sealed class TerminalWorkTests
{
    private const string Shell = @"C:\Program Files\PowerShell\7\pwsh.exe";

    [Theory]
    [InlineData("PowerShell", true, "", null)]
    [InlineData("PowerShell", false, "", "")]           // a script of the shell's own, which has no process
    [InlineData("PowerShell", true, "claude", "claude")]
    [InlineData("PowerShell", false, "git ping git", "git, ping")]
    [InlineData("Wsl", true, "wsl", null)]              // Linux programs are none of Windows' processes
    [InlineData("Wsl", false, "wsl", "")]
    [InlineData("Custom", true, "", "pwsh")]            // nothing says when it is idle
    public void WhatRunsHasANameOrIsAtLeastTold(string kind, bool atPrompt, string programs, string? running)
        => Assert.Equal(running, TerminalWork.Running((TerminalShellKind)Enum.Parse(typeof(TerminalShellKind), kind), Shell, atPrompt, "",
            programs.Split([' '], StringSplitOptions.RemoveEmptyEntries)));

    [Theory]
    [InlineData(@"C:\Users\alice>", true)]
    [InlineData(@"C:\>dir /b", true)]
    [InlineData("Press any key to continue . . .", false)]
    [InlineData("", false)]
    public void CmdIsIdleWhereItsPromptIs(string line, bool idle)
        => Assert.Equal(idle ? null : "", TerminalWork.Running(TerminalShellKind.Cmd, "cmd.exe", false, line, []));

    [Fact]
    public void AProgramIsFoundThroughTheShellsThatStartedIt()
    {
        string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
        using var shell = Process.Start(new ProcessStartInfo(cmd, "/D /C \"" + cmd + " /D /C ping -n 30 127.0.0.1 >nul & rem\"") { UseShellExecute = false, CreateNoWindow = true })!;
        try { Assert.True(SpinWait.SpinUntil(() => TerminalWork.Programs(shell.Id).SequenceEqual(["ping"], StringComparer.OrdinalIgnoreCase), 10000), string.Join(" ", TerminalWork.Programs(shell.Id))); }
        finally
        {
            using var end = Process.Start(new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "taskkill.exe"), "/f /t /pid " + shell.Id) { UseShellExecute = false, CreateNoWindow = true })!;
            end.WaitForExit(10000);
        }
        Assert.Empty(TerminalWork.Programs(shell.Id));
    }

    // Notepad started from a shell stays open when the shell ends, so it is nothing to ask about.
    [Fact]
    public void AProgramWithWindowsOfItsOwnDoesntCount()
    {
        Assert.True(TerminalWork.OpensWindows(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe")));
        Assert.False(TerminalWork.OpensWindows(Path.Combine(Environment.SystemDirectory, "ping.exe")));
        Assert.False(TerminalWork.OpensWindows(@"C:\not\there.exe"));
    }

    [Theory]
    [InlineData(null, false, true, 0)]       // an idle shell moves as before
    [InlineData("claude", false, false, 1)]
    [InlineData("", false, false, 1)]
    [InlineData("claude", true, true, 1)]
    public void AMoveThatEndsAProgramNeedsAYes(string? running, bool yes, bool moves, int asked)
    {
        int questions = 0;
        Assert.Equal(moves, MainWindow.MayEnd(running, _ => { questions++; return yes; }));
        Assert.Equal(asked, questions);
    }

    [Theory]
    [InlineData(null, "-", "-")]                    // idle shells: the question stays as it is
    [InlineData("claude, ping", "claude", "-", "ping", "", "Claude")]
    [InlineData("", "-", "")]
    public void AWindowTellsWhatRunsInAllItsTerminals(string? told, params string[] terminals)
        => Assert.Equal(told, MainWindow.RunningIn(terminals.Select(one => one == "-" ? null : one)));

    [Fact]
    public Task RealShellsTellWhenTheyAreBusy() => RuntimeComponentProcess.Run(nameof(TerminalWorkScenario), 120000);
}

public static class TerminalWorkScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        try
        {
            string cmd = Path.Combine(Environment.SystemDirectory, "cmd.exe");
            In(cmd + " /D /K prompt $p$g", TerminalShellKind.Cmd, cmd, (term, until) =>
            {
                until(null);
                term.Send("ping -n 60 127.0.0.1 >nul\r");
                until("ping");
                Views.Pump(1000);       // it has to listen first
                term.Send("\u0003");
                until(null);
                term.Send("pause\r");
                until("");
            });

            string shell = Path.Combine(Environment.SystemDirectory, @"WindowsPowerShell\v1.0\powershell.exe");
            const string prompt = "function prompt{[string][char]27+']9;9;C:\\Windows'+[char]7+'> '}";
            In(shell + " -NoLogo -NoProfile -NoExit -Command \"" + prompt + "\"", TerminalShellKind.PowerShell, shell, (term, until) =>
            {
                until(null);
                term.Send("Start-Sleep 3\r");
                until("");       // the shell itself is at it, with no program to name
                until(null);     // the same folder is reported again, and that counts
                term.Send("Start-Sleep 2\r");
                term.Send("Start-Sleep 4\r");
                Views.Pump(3000);
                Assert.Equal("", term.Running(shell));   // the one typed ahead runs now, though a prompt came between
                until(null);
                term.Send("Read-Host\r");
                Views.Pump(2000);       // typed before it listens, the shell keeps the words for its own next prompt
                term.Send("this Enter is for Read-Host\r");
                Views.Pump(1000);
                until(null);     // so no prompt of its own follows it
            });

            var question = MainWindow.EndQuestion("claude");
            Assert.True(((Button)question.FindName("CancelButton")).IsDefault);
            Assert.False(((Button)question.FindName("OkButton")).IsDefault);
            Assert.Equal("Still running in this terminal: claude", ((TextBlock)question.FindName("HeadingText")).Text);
            Assert.Equal("A program may still be running in this terminal.", ((TextBlock)MainWindow.EndQuestion("").FindName("HeadingText")).Text);

            // Quitting and updating name them in the question they ask anyway, and Enter then keeps them.
            foreach (var (running, says) in new[] { ("claude", "This ends what still runs in the terminals: claude"), ("", "A program may still be running in a terminal. This ends it.") })
            {
                var quit = MainWindow.QuitQuestion(running, closeTabs: false);
                Assert.Equal(("Quit KillerShell?", says), (Text(quit, "HeadingText"), Text(quit, "DetailText")));
                Assert.Equal(Visibility.Visible, ((UIElement)quit.FindName("DetailText")).Visibility);
                Assert.True(((Button)quit.FindName("CancelButton")).IsDefault);
                Assert.Equal(Visibility.Visible, ((UIElement)quit.FindName("Check2")).Visibility);
                var update = new KillerShell.Controls.ConfirmDialog("Update?", "It reopens.", "Update", "Not now");
                MainWindow.NameRunning(update, running);
                Assert.Equal("It reopens.\n\n" + says, Text(update, "DetailText"));
                Assert.True(((Button)update.FindName("CancelButton")).IsDefault);
            }
            var idle = MainWindow.QuitQuestion(null, closeTabs: true);
            Assert.Equal(Visibility.Collapsed, ((UIElement)idle.FindName("DetailText")).Visibility);
            Assert.True(((Button)idle.FindName("OkButton")).IsDefault);
            Assert.True(idle.Check1Checked);

            foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 }) Draw(theme);
        }
        finally { app.Shutdown(); }
    }

    private static string Text(Window question, string part) => ((TextBlock)question.FindName(part)).Text;

    /// <summary>Pictures of the question, when they are asked for.</summary>
    private static void Draw(Theme theme)
    {
        if (string.IsNullOrEmpty(Environment.GetEnvironmentVariable("KILLERSHELL_UI_EVIDENCE"))) return;
        ThemeManager.LoadDict(theme, Accent.Blue);
        Draw(MainWindow.EndQuestion("claude"), "move-" + theme);
        Draw(MainWindow.QuitQuestion("claude, ping", closeTabs: false), "quit-" + theme);
    }

    private static void Draw(Window question, string name)
    {
        var content = (FrameworkElement)question.Content;
        question.Content = null;
        content.Opacity = 1;      // it fades in once it is shown
        var stage = new Border { Child = content, Resources = question.Resources, UseLayoutRounding = true };
        TextElement.SetForeground(stage, question.Foreground);
        stage.Measure(new Size(900, 600));
        stage.Arrange(new Rect(stage.DesiredSize));
        stage.UpdateLayout();
        Views.Save(stage, name);
    }

    private static void In(string command, TerminalShellKind kind, string exe, Action<TerminalControl, Action<string?>> test)
    {
        int step = 0;
        var term = new TerminalControl(TerminalSkin.Default) { ShellKind = kind };
        try
        {
            term.Measure(new Size(800, 500));
            term.Arrange(new Rect(0, 0, 800, 500));
            term.Start(command, Path.GetTempPath());
            test(term, running =>
            {
                step++;
                var clock = Stopwatch.StartNew();
                while (!string.Equals(term.Running(exe), running, StringComparison.OrdinalIgnoreCase) && clock.ElapsedMilliseconds < 15000) Views.Pump(50);
                string? now = term.Running(exe);
                Assert.True(string.Equals(running, now, StringComparison.OrdinalIgnoreCase), $"{kind}, step {step}: expected {running ?? "idle"}, but it was {now ?? "idle"}.");
            });
        }
        finally { term.Close(); }
    }
}
