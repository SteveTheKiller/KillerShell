using System.Collections.Generic;
using System.IO;
using System.Linq;
using KillerShell.Models;

// Ctrl+Shift+T brings back the tab closed last, then the one before it, as browsers do. A closed
// tab is kept as the line a session saves for it (Session.cs SerializeTabs), so it comes back the
// way it would when the app starts again: a folder, a search with its terms, a document from its
// file, a fresh shell in the same folder, or a tool.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private const int ClosedTabsKept = 25;

        // The tab closed last is at the end. In memory only: the session has its own record.
        private readonly List<(string Saved, string? Document)> _closedTabs = [];

        private void RememberClosedTab(SearchTab t)
        {
            // The window's search fields and a pane's root box belong to the tab on screen.
            if (ReferenceEquals(t, _active)) CaptureTab(t);   // Tabs.cs
            else if (PaneOf(t) is { } pane && ReferenceEquals(pane.Active, t)) t.RootPath = pane.RootPathBox.Text;

            // A document whose changes were just given up still opens again from its file.
            string? document = t.Editor is { IsUntitled: false } editor ? editor.FilePath : null;
            string saved = document != null ? "\x01--edit " + QuoteToken(TrimForArg(document)) : SerializeTabs([t]);
            bool blank = !t.IsBrowsing && saved.Length > 0 && saved[0] != '\x01'
                && t.Filters.Count == 0 && !t.Groups.Any(group => group.Terms.Any(term => !string.IsNullOrWhiteSpace(term.Pattern)));
            if (saved.Length == 0 || blank) return;

            _closedTabs.Add((saved, document));
            if (_closedTabs.Count > ClosedTabsKept) _closedTabs.RemoveAt(0);
        }

        internal void ReopenClosedTab()
        {
            while (_closedTabs.Count > 0)
            {
                var (saved, document) = _closedTabs[_closedTabs.Count - 1];
                _closedTabs.RemoveAt(_closedTabs.Count - 1);
                if (document != null && !File.Exists(document)) continue;   // that file is gone, so the tab before it

                CaptureTab(_active);
                if (RestoreTab(Pane, saved, restoringSession: false) is not { } tab) return;   // Session.cs
                ActivateTab(tab);
                // That lists only what is a folder right now. An archive has its files too, and a folder that is gone says so.
                if (tab.IsBrowsing && tab.CurrentFolder is { Length: > 0 } folder && !IsListingOnly(folder) && !Directory.Exists(folder))
                    _ = NavigateTo(folder, record: false);   // Browse.cs
                return;
            }
        }
    }
}
