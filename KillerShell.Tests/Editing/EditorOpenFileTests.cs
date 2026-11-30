using System;
using System.IO;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Input;
using KillerShell.Shell;
using Xunit;

namespace KillerShell.Tests.Terminal;

// The editor opens files. Ctrl+O on an editor tab asks for a file and opens it in the editor, and a
// focused document lets Ctrl+O through to the window instead of swallowing it. On a file tab Ctrl+O
// stays the folder picker.
[Trait("Category", "Window")]
public sealed class EditorOpenFileTests
{
    [Fact]
    public Task CtrlOOnAnEditorTabOpensThePickedFileInTheEditor()
        => RuntimeComponentProcess.Run(nameof(EditorOpenFileScenario));
}

public static class EditorOpenFileScenario
{
    public static void Run()
    {
        string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests", "editor-open-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        string file = Path.Combine(root, "notes.txt");
        File.WriteAllText(file, "hello from disk");
        try
        {
            using var fixture = new ShellWindowFixture();
            var window = fixture.Window;

            // A focused document hands Ctrl+O to the window; a bare O stays the document's.
            var source = PresentationSource.FromVisual(window);
            KeyEventArgs Press(Key key) => new(Keyboard.PrimaryDevice, source, Environment.TickCount, key);
            Assert.True(MainWindow.IsEditorChord(Press(Key.O), true, false, false), "Ctrl+O");
            Assert.False(MainWindow.IsEditorChord(Press(Key.O), false, false, false), "O");

            window.NewDocument();
            ShellWindowFixture.PumpUntil(() => window.Pane.Active.Editor != null);
            string? askedIn = null;
            MainWindow.EditorFilePicker = (owner, folder) => { askedIn = folder; return new[] { file }; };
            try
            {
                window.CtrlO();
                ShellWindowFixture.PumpUntil(() => window.Pane.Active.Editor?.FilePath == file);
                Assert.Equal("hello from disk", window.Pane.Active.Editor!.Document.Text);
                Assert.NotNull(askedIn);

                // Asking again for the same file goes back to its tab instead of opening a second one.
                int tabs = window.Pane.Tabs.Count;
                window.NewDocument();
                ShellWindowFixture.PumpUntil(() => window.Pane.Active.Editor?.IsUntitled == true);
                window.CtrlO();
                ShellWindowFixture.PumpUntil(() => window.Pane.Active.Editor?.FilePath == file);
                Assert.Equal(tabs + 1, window.Pane.Tabs.Count);

                // Cancelling the picker opens nothing.
                MainWindow.EditorFilePicker = (_, _) => null;
                int before = window.Pane.Tabs.Count;
                window.CtrlO();
                Assert.Equal(before, window.Pane.Tabs.Count);
            }
            finally { MainWindow.EditorFilePicker = null; }
        }
        finally { Directory.Delete(root, true); }
    }
}
