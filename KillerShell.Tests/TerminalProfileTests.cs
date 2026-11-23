using System;
using System.Linq;
using System.Text;
using System.Windows.Media;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests;

public sealed class TerminalProfileTests
{
    [Theory]
    [InlineData(@"\\wsl.localhost\Ubuntu\home\steve\My Project", "Ubuntu", "/home/steve/My Project")]
    [InlineData(@"\\wsl$\Ubuntu-24.04\", "Ubuntu-24.04", "/")]
    [InlineData(@"\\WSL.LOCALHOST\Debian", "Debian", "/")]
    public void WslPathsPreserveDistributionAndLinuxCase(string path, string distro, string linux)
    {
        Assert.True(WslDistributions.TryParsePath(path, out string actualDistro, out string actualLinux));
        Assert.Equal(distro, actualDistro);
        Assert.Equal(linux, actualLinux);
        Assert.Equal(linux, WslDistributions.ToLinuxPath(path, distro));
        Assert.True(WslDistributions.PathsEqual(path, WslDistributions.ToWindowsPath(distro, linux)));
    }

    [Theory]
    [InlineData(@"C:\My Project", "/mnt/c/My Project")]
    [InlineData("/home/steve/Project", "/home/steve/Project")]
    [InlineData(@"\\wsl$\Debian\home\a", "~")]
    [InlineData(@"\\server\share", "~")]
    [InlineData(null, "~")]
    public void WslStartPathsMapWindowsDrivesAndAvoidOtherDistributions(string? path, string expected)
        => Assert.Equal(expected, WslDistributions.ToLinuxPath(path, "Ubuntu"));

    [Fact]
    public void AHandedOffProgramWearsTheDefaultProfilesLookAndStartsNothing()
    {
        var look = TerminalProfile.Cmd();
        string program = System.IO.Path.Combine(Environment.SystemDirectory, "edit.exe");

        var handoff = TerminalProfile.Handoff(look, elevated: false, programPath: program);

        Assert.Equal(look.Skin, handoff.Skin);
        Assert.Equal(string.Empty, handoff.CommandLine);
        // Not a shell, so Custom: the title bar reads "Terminal" rather than naming one.
        Assert.Equal(TerminalShellKind.Custom, handoff.Kind);
        Assert.Equal(program, handoff.ExePath);
    }

    // A PowerShell started from its Start menu shortcut hands over a console titled "Windows
    // PowerShell", not a path; the process says which file it runs.
    [Fact]
    public void AHandedOffProgramIsKnownByTheFileItsProcessRuns()
    {
        using var self = System.Diagnostics.Process.GetCurrentProcess();
        Assert.Equal(self.MainModule!.FileName, KillerShell.Shell.MainWindow.ImagePath(self.Id), ignoreCase: true);
        Assert.Null(KillerShell.Shell.MainWindow.ImagePath(0));
    }

    [Theory]
    [InlineData("cmd.exe", "Cmd", "cls\r")]
    [InlineData("powershell.exe", "PowerShell", "cls\r")]
    [InlineData("pwsh.exe", "PowerShell", "cls\r")]
    [InlineData("python.exe", "Custom", "clear\r")]
    public void AHandedOffShellGetsItsOwnCommands(string program, string kindName, string clear)
    {
        var kind = (TerminalShellKind)Enum.Parse(typeof(TerminalShellKind), kindName);
        var handoff = TerminalProfile.Handoff(TerminalProfile.Cmd(), elevated: false,
                                              programPath: System.IO.Path.Combine(@"C:\Windows\System32", program));

        // Clear and the folder box type into the program, so they have to speak its language.
        Assert.Equal(kind, handoff.Kind);
        Assert.Equal(clear, handoff.ClearCommand);
    }

    [Fact]
    public void LinuxFolderMembershipIsCaseSensitive()
    {
        Assert.False(WslDistributions.PathsEqual(@"\\wsl$\Ubuntu\home\Project", @"\\wsl.localhost\Ubuntu\home\project"));
        Assert.True(WslDistributions.PathsEqual(@"C:\Project", @"c:\project"));
    }

    [Fact]
    public void CustomProfileAndElevationSurviveHandoffWithoutSettings()
    {
        var entry = new TerminalProfileEntry { Name = "Custom PowerShell", Executable = @"C:\My Tools\pwsh.exe", Arguments = "-NoLogo -NoProfile",
            StartFolder = @"D:\My Projects", Kind = TerminalShellKind.Custom, CustomKind = TerminalShellKind.PowerShell, Elevated = true, Hidden = true };
        var copy = Assert.Single(TerminalProfileStore.Deserialize(TerminalProfileStore.Serialize([entry])));
        Assert.Equal(entry.Arguments, copy.Arguments);
        Assert.True(copy.Hidden);
        var restored = TerminalProfile.FromHandoffToken(copy.Resolve().HandoffToken());
        Assert.NotNull(restored);
        Assert.Equal(TerminalShellKind.PowerShell, restored!.Kind);
        Assert.Equal(entry.Name, restored.Name);
        Assert.Equal(entry.StartFolder, restored.StartFolder);
        Assert.True(restored.Elevated);
        Assert.Equal("\"C:\\My Tools\\pwsh.exe\" -NoLogo -NoProfile", restored.CommandLine);
        Assert.DoesNotContain("KillerPrompt", restored.CommandLine);
    }

    [Fact]
    public void WslLaunchLoadsBashStartupBeforeEditablePromptAndReportsCwd()
    {
        var profile = TerminalProfile.Wsl("Ubuntu-24.04");
        string command = profile.LaunchCommand("/home/steve/My Project");
        Assert.Contains("--distribution Ubuntu-24.04 --cd \"/home/steve/My Project\" --exec bash", command);
        Assert.DoesNotContain("PowerShell", command);
        var encoded = System.Text.RegularExpressions.Regex.Match(command, "printf %s ([A-Za-z0-9+/=]+)").Groups[1].Value;
        string script = Encoding.UTF8.GetString(Convert.FromBase64String(encoded));
        Assert.Contains(". ~/.bashrc", script);
        Assert.Contains("KS_DISTRO='Ubuntu-24.04'", script);
        Assert.Contains("KillerPrompt.bash", script);
        Assert.True(script.IndexOf(". ~/.bashrc", StringComparison.Ordinal) < script.IndexOf("KillerPrompt.bash", StringComparison.Ordinal));
        Assert.Contains("PROMPT_COMMAND+=", script);
        Assert.DoesNotContain("PS1=", script);
        Assert.Equal("clear\r", profile.ClearCommand);
        Assert.Equal(@"\\wsl.localhost\Ubuntu-24.04\home\steve", profile.BrowsePath("/home/steve"));
        var restored = TerminalProfile.FromHandoffToken(profile.HandoffToken());
        Assert.Equal("Ubuntu-24.04", restored!.Distribution);
    }

    [Fact]
    public void ShellCommandsQuoteLiteralPaths()
    {
        var wsl = TerminalProfile.Wsl("Ubuntu");
        Assert.Equal("cd -- '/home/a'\"'\"'b/$project'\r", wsl.ChangeDirectoryCommand("/home/a'b/$project"));
        Assert.Equal("cd ~\r", wsl.ChangeDirectoryCommand("~"));
        var ps = new TerminalProfileEntry { Kind = TerminalShellKind.Custom, CustomKind = TerminalShellKind.PowerShell, Executable = "pwsh.exe" }.Resolve();
        Assert.Equal("Set-Location -LiteralPath 'C:\\a''b\\$project'\r", ps.ChangeDirectoryCommand(@"C:\a'b\$project"));
        Assert.Equal("cd /d \"D:\\Projects\"\r", TerminalProfile.Cmd().ChangeDirectoryCommand(@"D:\Projects"));
    }

    [Fact]
    public void InvalidSavedDataAndHandoffFailSafely()
    {
        Assert.Empty(TerminalProfileStore.Deserialize("<broken"));
        Assert.Null(TerminalProfile.FromHandoffToken("not base64"));
        Assert.False(WslDistributions.TryParsePath(@"\\wsl$\", out _, out _));
        Assert.Throws<ArgumentException>(() => TerminalProfile.Wsl("Ubuntu\";bad"));
    }

    [Theory]
    [InlineData("Ubuntu extra")]
    [InlineData("Ubuntu\t--exec")]
    [InlineData("Ubuntu\r\n--exec")]
    public void WslDistributionCannotInjectAnotherLaunchArgument(string name)
    {
        Assert.False(WslDistributions.ValidName(name));
        Assert.Throws<ArgumentException>(() => TerminalProfile.Wsl(name));
    }

    [Theory]
    [InlineData("abc", "\"abc\"")]
    [InlineData("C:\\", "\"C:\\\\\"")]
    [InlineData("a\"b", "\"a\\\"b\"")]
    public void WindowsArgumentQuotingPreservesQuotesAndTrailingSlashes(string argument, string expected)
        => Assert.Equal(expected, WslDistributions.QuoteArgument(argument));

    [Fact]
    public void PromptArrowTipKeepsTheBarColorWhileTextIsStillLifted()
    {
        // The bar and its tip as KillerPrompt.bash writes them: accent background, then the accent on the pane.
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        byte[] data = Encoding.UTF8.GetBytes(
            "\u001b[48;2;232;72;90m\u001b[38;2;255;253;232m Ubuntu \u001b[0m\u001b[38;2;232;72;90mx\u001b[0m");
        parser.Feed(data, data.Length);
        var palette = TerminalPalette.For(TerminalSkin.Default);
        var line = buffer.LineAt(0);
        int tip = Array.FindIndex(line, cell => cell.Ch == 0xE0B0);
        Assert.True(tip > 0);
        Color bar = palette.Resolve(line[0].Bg, true);
        // Trash Polka's terminal pane, where the accent falls under the 4:1 guard.
        var pane = Color.FromRgb(0x3A, 0x3A, 0x3A);

        Assert.Equal(bar, palette.Readable(palette.Resolve(line[tip].Fg, false), pane, line[tip].Ch));
        // The same color as text on the pane is still lifted, so the guard keeps doing its job.
        Assert.NotEqual(bar, palette.Readable(palette.Resolve(line[tip + 1].Fg, false), pane, line[tip + 1].Ch));
    }

    [Fact]
    public void LinuxCwdReportFlowsThroughTerminalParser()
    {
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        string? cwd = null;
        buffer.DirectoryChanged += directory => cwd = directory;
        byte[] data = Encoding.UTF8.GetBytes("\u001b]9;9;/home/steve/My Project\u0007");
        parser.Feed(data, data.Length);
        Assert.Equal("/home/steve/My Project", cwd);
    }

    [Theory]
    [InlineData("/home/steve/trailing  ", "/home/steve/trailing  ")]
    [InlineData("/home/steve/  leading", "/home/steve/  leading")]
    [InlineData("/home/steve/caf\u00e9 \U0001f4c1", "/home/steve/caf\u00e9 \U0001f4c1")]
    [InlineData("/home/steve/a\"b", "/home/steve/a\"b")]
    [InlineData("\"C:\\Users\\steve\"", "C:\\Users\\steve")]
    public void ReportedFoldersKeepEveryCharacter(string payload, string expected)
    {
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        var seen = new System.Collections.Generic.List<string>();
        buffer.DirectoryChanged += seen.Add;
        byte[] data = Encoding.UTF8.GetBytes("\u001b]9;9;" + payload + "\u0007");
        parser.Feed(data, data.Length);
        Assert.Equal(new[] { expected }, seen);
        Assert.Equal(expected, buffer.WorkingDirectory);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("\"\"")]
    public void EmptyFolderReportsAreIgnored(string payload)
    {
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        string? cwd = null;
        buffer.DirectoryChanged += directory => cwd = directory;
        byte[] data = Encoding.UTF8.GetBytes("\u001b]9;9;" + payload + "\u0007");
        parser.Feed(data, data.Length);
        Assert.Null(cwd);
    }

    [Theory]
    [InlineData("\u001b]7;file://attacker/share/x\u0007")]
    [InlineData("\u001b]9;9;\\\\attacker\\share\u0007")]
    [InlineData("\u001b]9;9;//attacker/share\u0007")]
    [InlineData("\u001b]9;9;\\\\?\\UNC\\attacker\\share\u0007")]
    // The NT object-manager spelling of the same share, which Win32 hands straight to the
    // redirector, and its forward-slash form; a volume GUID path is not a folder to follow.
    [InlineData("\u001b]9;9;\\??\\UNC\\attacker\\share\u0007")]
    [InlineData("\u001b]9;9;/??/UNC/attacker/share\u0007")]
    [InlineData("\u001b]9;9;\\??\\Volume{00000000-0000-0000-0000-000000000000}\\x\u0007")]
    public void PrintedNetworkPathsDoNotBecomeTheTabFolder(string output)
    {
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        string? cwd = null;
        buffer.DirectoryChanged += directory => cwd = directory;
        byte[] data = Encoding.UTF8.GetBytes(output);
        parser.Feed(data, data.Length);
        Assert.Null(cwd);
    }

    [Theory]
    [InlineData("\u001b]7;file:///C:/Users/steve\u0007", "C:\\Users\\steve")]
    [InlineData("\u001b]9;9;C:\\Users\\steve\u0007", "C:\\Users\\steve")]
    [InlineData("\u001b]9;9;\\\\wsl.localhost\\Ubuntu\\home\u0007", "\\\\wsl.localhost\\Ubuntu\\home")]
    [InlineData("\u001b]9;9;\\\\wsl$\\Ubuntu\\home\u0007", "\\\\wsl$\\Ubuntu\\home")]
    [InlineData("\u001b]9;9;\\??\\C:\\Users\u0007", "\\??\\C:\\Users")]
    public void LocalAndWslFoldersStillFollowTheShell(string output, string expected)
    {
        var buffer = new TerminalBuffer(80, 25);
        var parser = new VtParser(buffer);
        string? cwd = null;
        buffer.DirectoryChanged += directory => cwd = directory;
        byte[] data = Encoding.UTF8.GetBytes(output);
        parser.Feed(data, data.Length);
        Assert.Equal(expected, cwd);
    }

    [Theory]
    [InlineData(System.Windows.Input.Key.F4, true, true)]
    [InlineData(System.Windows.Input.Key.F4, false, false)]
    [InlineData(System.Windows.Input.Key.B, true, false)]
    [InlineData(System.Windows.Input.Key.F5, true, false)]
    public void AltF4IsLeftForTheWindowToClose(System.Windows.Input.Key key, bool alt, bool window)
        => Assert.Equal(window, TerminalControl.BelongsToWindow(key, alt));

    [Fact]
    public void ChoosingProfileDoesNotAlsoLaunchDefaultThroughParentMenu()
    {
        Exception? failure = null;
        string stage = "starting the STA thread";
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                System.Threading.Volatile.Write(ref stage, "constructing the terminal");
                var terminal = new TerminalControl(TerminalSkin.Lcd) { ShellKind = TerminalShellKind.Wsl };
                System.Threading.Volatile.Write(ref stage, "building the menu");
                int defaultLaunches = 0;
                terminal.MenuCommand += _ => defaultLaunches++;
                // The New shell tile's flyout is filled by the window; this stands in with one shell row.
                System.Windows.Controls.MenuItem? child = null;
                int selectedLaunches = 0;
                terminal.LaunchSubmenuOpening += holder =>
                {
                    child = new System.Windows.Controls.MenuItem { Header = "Ubuntu" };
                    child.Click += (_, _) => selectedLaunches++;
                    holder.Items.Add(child);
                };
                const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
                var menu = (System.Windows.Controls.ContextMenu)typeof(TerminalControl).GetMethod("BuildMenu", Private)!.Invoke(terminal, null)!;
                Assert.NotNull(KillerShell.Controls.CardMenus.TileButton(menu, "newshell"));
                System.Threading.Volatile.Write(ref stage, "raising the profile click");
                child!.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.ClickEvent));
                System.Threading.Volatile.Write(ref stage, "checking menu behavior");
                Assert.Equal(1, selectedLaunches);
                Assert.Equal(0, defaultLaunches);
                // WSL has a prompt script but no PowerShell $PROFILE.
                typeof(TerminalControl).GetMethod("ApplyTileState", Private)!.Invoke(terminal, new object[] { menu });
                Assert.False(KillerShell.Controls.CardMenus.TileButton(menu, "profile")!.IsEnabled);
                Assert.True(KillerShell.Controls.CardMenus.TileButton(menu, "editprompt")!.IsEnabled);
                Assert.False(KillerShell.Controls.CardMenus.TileButton(menu, "reloadprofile")!.IsEnabled);
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        // 30 seconds: on the 2 GiB lab guest, mid-suite, this thread once sat over 10 seconds before
        // its first line ran ("starting the STA thread"), with nothing of the menu yet involved.
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The profile menu fixture timed out while " + System.Threading.Volatile.Read(ref stage) + ".");
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
