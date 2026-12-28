using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using KillerShell.Services;
using KillerShell.Terminal;
using Xunit;

namespace KillerShell.Tests.Terminal;

/// <summary>Ctrl+V with a screenshot on the clipboard did nothing in a terminal, so none got into Claude Code. The clipboard here is
/// always a made-up one.</summary>
public sealed class PastedPictureTests
{
    [Theory]
    [InlineData("PowerShell", "pwsh claude", @"C:\Temp\a.png", @"C:\Temp\a.png")]
    [InlineData("PowerShell", "pwsh", @"C:\My Temp\a.png", "\"C:\\My Temp\\a.png\"")]
    [InlineData("Wsl", "wsl wsl", @"C:\Temp\a.png", "/mnt/c/Temp/a.png")]
    [InlineData("Wsl", "wsl", @"C:\My Temp\a.png", "'/mnt/c/My Temp/a.png'")]
    [InlineData("Cmd", "cmd WSL", @"C:\Temp\a.png", "/mnt/c/Temp/a.png")]
    [InlineData("Custom", "ssh", @"C:\Temp\a.png", null)]
    [InlineData("PowerShell", "pwsh ssh", @"C:\Temp\a.png", null)]
    public void TheProgramGetsAPathItCanOpen(string kind, string programs, string file, string? said)
    {
        string[] running = programs.Split(' ');
        Assert.Equal(said != null, PastedPicture.CanOpen(running));
        if (said != null) Assert.Equal(said, PastedPicture.PathFor(file, (TerminalShellKind)Enum.Parse(typeof(TerminalShellKind), kind), running));
    }

    [Fact]
    public Task AScreenshotIsPastedAsAFile() => RuntimeComponentProcess.Run(nameof(PastedPictureScenario), 120000);
}

public static class PastedPictureScenario
{
    public static void Run()
    {
        var app = RuntimeComponentProcess.StartApplication();
        string folder = PastedPicture.Folder = Path.Combine(Path.GetTempPath(), "ks-pasted-" + Guid.NewGuid().ToString("N"));
        try
        {
            Directory.CreateDirectory(folder);
            string old = Path.Combine(folder, "picture-old.png"), other = Path.Combine(folder, "notes.txt");
            File.WriteAllText(old, "");
            File.WriteAllText(other, "");
            File.SetLastWriteTimeUtc(old, DateTime.UtcNow.AddDays(-2));
            File.SetLastWriteTimeUtc(other, DateTime.UtcNow.AddDays(-2));

            var picture = new WriteableBitmap(3, 2, 96, 96, PixelFormats.Bgr32, null);
            picture.WritePixels(new Int32Rect(0, 0, 1, 1), new[] { 0xFF0000 }, 4, 0);
            var file = new MemoryStream();
            var encoder = new PngBitmapEncoder { Frames = { BitmapFrame.Create(picture) } };
            encoder.Save(file);
            byte[] png = file.ToArray();

            var held = new DataObject();
            string sent = "", told = "";
            var term = new TerminalControl(TerminalSkin.Default, clipboardRead: () => held) { ShellKind = TerminalShellKind.PowerShell, Typed = text => sent += text };
            term.Notice += key => told += key;

            term.Paste();                          // nothing there
            Assert.Equal(("", ""), (sent, told));

            held.SetData("PNG", new MemoryStream(png));
            term.Paste();
            string first = sent;
            Assert.StartsWith(folder, first);
            Assert.Equal(png, File.ReadAllBytes(first));
            Assert.False(File.Exists(old));
            Assert.True(File.Exists(other));

            // Most programs leave only a bitmap there.
            held = new DataObject();
            held.SetData(DataFormats.Dib, new MemoryStream(ClipPicture.ToDib(png)!));
            sent = "";
            term.Paste();
            using (var saved = File.OpenRead(sent))
                Assert.Equal((3, 2), (BitmapFrame.Create(saved, BitmapCreateOptions.None, BitmapCacheOption.OnLoad).PixelWidth, 2));

            // In a program that asks for it, the path is marked as pasted, like any other text.
            byte[] on = Encoding.ASCII.GetBytes("\u001b[?2004h");
            new VtParser(term.Buffer).Feed(on, on.Length);
            sent = "";
            term.Paste();
            Assert.StartsWith("\u001b[200~" + folder, sent);
            Assert.EndsWith(".png\u001b[201~", sent);

            // Excel and browsers put a picture beside the text. The text is what is meant.
            held.SetData(DataFormats.UnicodeText, "a\tb");
            sent = "";
            term.Paste();
            Assert.Equal("\u001b[200~a\tb\u001b[201~", sent);

            // What can't be done is told, and nothing is sent.
            held = new DataObject();
            held.SetData(DataFormats.Dib, new MemoryStream(new byte[12]));
            sent = "";
            term.Paste();
            Assert.Equal(("", "Str_Term_PictureFailed"), (sent, told));
            held.SetData("PNG", new MemoryStream(png));
            told = "";
            term.Paste();
            term.Paste();
            Assert.Equal("Str_Status_Ready", told);   // the next one that works takes it back, once
            sent = told = "";
            int files = Directory.GetFiles(folder).Length;
            var server = new TerminalControl(TerminalSkin.Default, clipboardRead: () => held) { ShellKind = TerminalShellKind.Custom, ShellPath = @"C:\Windows\System32\OpenSSH\ssh.exe", Typed = text => sent += text };
            server.Notice += key => told += key;
            server.Paste();
            Assert.Equal(("", "Str_Term_PictureOther", files), (sent, told, Directory.GetFiles(folder).Length));

            // The files go with their terminal.
            Assert.True(File.Exists(first));
            term.Close();
            Assert.Equal([other], Directory.GetFiles(folder));

            // Claude Code's own key for it on Windows.
            Assert.Equal("\u001bv", term.Encode(Key.V, false, false, true));
        }
        finally
        {
            app.Shutdown();
            Directory.Delete(folder, true);
        }
    }
}
