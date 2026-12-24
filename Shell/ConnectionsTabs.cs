using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using KillerShell.Models;
using KillerShell.Services;
using KillerShell.Tools;

// The Remote connections tab, and where it lands. Partial of MainWindow.
//
// Same shape as StorageTabs.cs: a new tab in the focused pane, and one of them for the window. What a connection opens is in
// RemoteTabs.cs.
namespace KillerShell.Shell
{
    public partial class MainWindow
    {
        private static readonly string ConnectionsGlyph = ((char)0xE8AF).ToString();

        /// <summary>Opens the Remote connections tab, or goes to it when the window has one.</summary>
        internal void OpenConnections()
        {
            foreach (var pane in LivePanes())                 // Panes.cs
                foreach (var open in pane.Tabs)
                    if (open.IsConnections)
                    {
                        FocusPane(pane);                       // Panes.cs
                        SwitchToTab(open);                     // Tabs.cs
                        open.Connections?.Refresh();           // it may have been in front already
                        return;
                    }

            CaptureTab(_active);                               // Tabs.cs - the outgoing tab keeps its state
            var tab = CreateTab();                             // Tabs.cs - registers it in this pane
            tab.Connections = new ConnectionsControl(RemoteConnections.Shared) { Connect = id => OpenConnection(id) };   // RemoteTabs.cs
            tab.TabGlyph    = ConnectionsGlyph;
            tab.Title       = Loc("Str_TabTitle_Connections");
            tab.IsBrowsing  = false;
            ActivateTab(tab);
        }

        /// <summary>Swaps the pane between its listing and the connections. Called from ActivateTab for every tab, as
        /// ApplyStorageAnalyzerView is.</summary>
        private void ApplyConnectionsView(SearchTab t)
        {
            Pane.ConnectionsHost.Visibility = t.IsConnections ? Visibility.Visible : Visibility.Collapsed;
            // Moved, not built again: a card that is open keeps what was typed.
            Pane.ConnectionsSlot.Content = t.Connections;
            if (t.Connections == null) return;

            t.Connections.Refresh();
            Pane.ResultsList.Visibility = Visibility.Collapsed;
            ApplyPaneToolbarMode(true);       // TerminalTabs.cs - no sort, view or details here
        }

        /// <summary>Called from FinishCloseTab.</summary>
        private void CloseConnections(SearchTab t)
        {
            if (t.Connections == null) return;
            if (ReferenceEquals(Pane.ConnectionsSlot.Content, t.Connections)) Pane.ConnectionsSlot.Content = null;
            t.Connections.Shutdown();
            t.Connections = null;
        }

        /// <summary>True while the keyboard is in the Remote connections tab, whose boxes are typed in.</summary>
        internal static bool ConnectionsHasFocus
        {
            get
            {
                for (var part = Keyboard.FocusedElement as DependencyObject; part != null;
                     part = part is Visual ? VisualTreeHelper.GetParent(part) : LogicalTreeHelper.GetParent(part))
                    if (part is ConnectionsControl) return true;
                return false;
            }
        }
    }
}
