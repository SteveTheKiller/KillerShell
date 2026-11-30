using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using KillerShell.Editing;
using KillerShell.Tests.Terminal;
using Xunit;

namespace KillerShell.Tests.Editing;

public sealed class EditorCardTests
{
    [Fact]
    public void TheDocumentCardNamesTheFileAndDimsWhatItCannotDo()
    {
        Exception? failure = null;
        var thread = new System.Threading.Thread(() =>
        {
            try
            {
                var editor = new EditorControl(string.Empty);
                editor.LoadEmpty();
                EditorMenuCommand? raised = null;
                editor.MenuCommand += command => raised = command;
                var menu = editor.ContextMenu!;

                var head = Assert.Single(menu.Items.OfType<MenuItem>(), item => (string?)item.Tag == "cardhead");
                Button Tile(string id) => KillerShell.Controls.CardMenus.TileButton(menu, id)!;
                // The customize pencil is a button with no command name, so only named tiles count.
                var ids = KillerShell.Controls.CardMenus.Buttons(menu).Select(b => b.CommandParameter as string).Where(id => id != null).ToArray();
                // Select all starts in the Hidden drawer, so the default card is four full rows of three.
                Assert.Equal(new[] { "open", "undo", "redo", "save", "cut", "copy", "paste", "find", "goto", "wrap", "settings", "closetab" }, ids);
                Assert.Equal(0, ids.Length % 3);

                // With no source the card opens without a header; with one it names the file.
                menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                Assert.Equal(Visibility.Collapsed, head.Visibility);
                editor.CardHeaderSource = () => (null, "notes.txt", @"C:\Work");
                menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                Assert.Equal(Visibility.Visible, head.Visibility);
                Assert.Equal("notes.txt", AutomationProperties.GetName(head));

                // A fresh document has nothing to undo, redo, cut or copy; Paste and Save stay lit.
                Assert.Equal(new[] { false, false, false, false, true, true },
                    new[] { "undo", "redo", "cut", "copy", "paste", "save" }.Select(id => Tile(id).IsEnabled).ToArray());

                // With a selection and an edit behind it, the four come back.
                editor.Document.Text = "hello world";
                editor.Select(0, 5);
                menu.RaiseEvent(new RoutedEventArgs(ContextMenu.OpenedEvent));
                Assert.True(Tile("undo").IsEnabled, "Undo");
                Assert.True(Tile("cut").IsEnabled, "Cut");
                Assert.True(Tile("copy").IsEnabled, "Copy");

                // Save is the window's to carry out, so the button raises it.
                Tile("save").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(EditorMenuCommand.Save, raised);

                // Open is the window's too: it owns the file picker and the tabs.
                Tile("open").RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
                Assert.Equal(EditorMenuCommand.Open, raised);
                Assert.True(Tile("open").IsEnabled, "Open");

                // Every tile with a shortcut shows it.
                foreach (var (id, gesture) in new[] { ("open", "Ctrl+O"),("find", "Ctrl+F"), ("goto", "Ctrl+G"), ("wrap", "Alt+Z"), ("closetab", "Ctrl+W") })
                    Assert.Equal(gesture, AutomationProperties.GetAcceleratorKey(Tile(id)));
            }
            catch (Exception ex) { failure = ex; }
        });
        thread.SetApartmentState(System.Threading.ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromSeconds(30)), "The editor card fixture timed out.");
        if (failure != null) System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
    }
}
