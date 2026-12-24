using System;
using System.Collections.Concurrent;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Interop;
using KillerShell.Services;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Services
{
    // The real clipboard, so only on a lab PC: it replaces what is on it.
    [Trait("Category", "Window")]
    public sealed class WindowsClipboardWindowTests
    {
        [Fact]
        public Task CopiesAreHeardAndRead() => RuntimeComponentProcess.Run(nameof(WindowsClipboardScenario));
    }
}

namespace KillerShell.Tests.Terminal
{
    public static class WindowsClipboardScenario
    {
        private const string Private = "ExcludeClipboardContentFromMonitorProcessing";

        private sealed class Heard(IClipboardHeld clip)
        {
            internal readonly string Owner = clip.Owner;
            internal readonly string[] Formats = [.. clip.Formats];
            internal readonly string? Text = Read(clip, ClipFormats.Text, Encoding.Unicode), Html = Read(clip, ClipFormats.Html, Encoding.UTF8);
            internal readonly byte[]? Png = clip.Read(ClipFormats.Png, Most), Dib = clip.Read(ClipFormats.Dib, Most), Files = clip.Read(ClipFormats.Files, Most);
            private const int Most = 1 << 20;

            private static string? Read(IClipboardHeld clip, string format, Encoding encoding)
                => clip.Read(format, 1000) is { } data ? encoding.GetString(data).TrimEnd('\0') : null;
        }

        public static void Run()
        {
            App.CrashLogPath = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "crash-" + Guid.NewGuid().ToString("N") + ".log");
            using var window = new HwndSource(new HwndSourceParameters("clipboard test") { ParentWindow = new IntPtr(-3), WindowStyle = 0 });
            void Put(params (string, byte[])[] parts) => Assert.True(WindowsClipboard.Put(window.Handle, parts));

            Put(Text("there before"));
            using var heard = new BlockingCollection<Heard>();
            using (new WindowsClipboard(clip => { var copy = new Heard(clip); return () => heard.Add(copy); }))
            {
                Assert.False(heard.TryTake(out _, 1000));   // what was there before isn't a copy

                Put(Text("one"), (ClipFormats.Html, Encoding.UTF8.GetBytes("<b>one</b>\0")), (ClipFormats.Own, [1, 2]));
                var one = Next(heard);
                Assert.Equal(("one", "<b>one</b>"), (one.Text, one.Html));
                Assert.Contains(ClipFormats.Own, one.Formats);

                // From another program, which has to stay open for a moment to be the owner.
                FromPowerShell("Set-Clipboard -Value 'two'", two => Assert.Equal(("two", "powershell"), (two.Text, two.Owner.ToLowerInvariant())), again => Assert.Equal("two", again.Text));

                // A picture as most programs copy one: Windows makes the plain bitmap out of theirs.
                FromPowerShell("Add-Type -AssemblyName System.Windows.Forms, System.Drawing; [Windows.Forms.Clipboard]::SetImage((New-Object Drawing.Bitmap 30, 20))",
                    copy => Assert.Equal((30, 20), SizeOf(ClipPicture.FromDib(copy.Dib ?? []))), _ => { });

                string file = Path.Combine(Environment.SystemDirectory, "notepad.exe");
                FromPowerShell("Set-Clipboard -Path '" + file + "'", copy => Assert.Equal([file], ClipDrop.Paths(copy.Files ?? [])), _ => { });

                // And what is pasted from the history. Windows can round the sizes up.
                byte[] png = Services.ClipPictureTests.Png(40, 25, (x, y) => 0xFF204060u + (uint)x);
                Put([.. ClipIntake.ToWrite("id", new ClipContent(file, Kind: ClipKind.Picture, Picture: png), plain: false)]);
                var pasted = Next(heard);
                Assert.Equal(png, ClipPicture.Whole(pasted.Png ?? []));
                Assert.Equal((40, 25), SizeOf(ClipPicture.FromDib(pasted.Dib ?? [])));
                Assert.Equal([file], ClipDrop.Paths(pasted.Files ?? []));
                Assert.Equal(file, pasted.Text);

                void FromPowerShell(string command, Action<Heard> first, Action<Heard> again)
                {
                    using var other = new Process { StartInfo = new("powershell.exe", "-NoProfile -STA -Command \"" + command + "; Start-Sleep 3\"") { UseShellExecute = false, CreateNoWindow = true } };
                    other.Start();
                    first(Next(heard));
                    other.WaitForExit(20000);
                    while (heard.TryTake(out var more, 1000)) again(more);   // it says so again when it ends
                }

                Put(Text("three"), (Private, [1]));
                Assert.Contains(Private, Next(heard).Formats);
                Put(Text(new string('x', 600)));   // more than was asked for
                Assert.Null(Next(heard).Text);
                Put();
                Assert.Empty(Next(heard).Formats);
                Assert.False(heard.TryTake(out _, 1000));   // each of them once
            }
            Put(Text("after"));
            Assert.False(heard.TryTake(out _, 1000));
        }

        private static (string, byte[]) Text(string text) => (ClipFormats.Text, Encoding.Unicode.GetBytes(text + "\0"));

        private static (int, int) SizeOf(byte[]? png) => png != null && ClipPicture.Open(png) is { } picture ? (picture.PixelWidth, picture.PixelHeight) : (0, 0);

        private static Heard Next(BlockingCollection<Heard> heard)
            => heard.TryTake(out var next, 15000) ? next : throw new TimeoutException("No copy was heard.");
    }
}
