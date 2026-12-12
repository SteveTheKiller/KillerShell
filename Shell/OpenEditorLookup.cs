using System;
using System.Collections.Generic;

namespace KillerShell.Shell
{
    /// <summary>Finds the editor tab that already has a file open, in any pane.</summary>
    internal static class OpenEditorLookup
    {
        internal static (TPane Pane, TTab Tab)? Find<TPane, TTab>(IEnumerable<TPane> panes,
            Func<TPane, IEnumerable<TTab>> tabs, Func<TTab, string?> pathOf, string path)
        {
            foreach (var pane in panes)
                foreach (var tab in tabs(pane))
                    if (string.Equals(pathOf(tab), path, StringComparison.OrdinalIgnoreCase))
                        return (pane, tab);
            return null;
        }
    }
}
