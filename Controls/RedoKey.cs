using System.Windows.Controls.Primitives;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.Editing;

namespace KillerShell.Controls
{
    /// <summary>Ctrl+Shift+Z is redo beside Ctrl+Y, in every text box and in the editor.</summary>
    internal static class RedoKey
    {
        internal static void Register()
        {
            foreach (var type in new[] { typeof(TextBoxBase), typeof(TextArea) })
                CommandManager.RegisterClassInputBinding(type,
                    new KeyBinding(ApplicationCommands.Redo, Key.Z, ModifierKeys.Control | ModifierKeys.Shift));
        }
    }
}
